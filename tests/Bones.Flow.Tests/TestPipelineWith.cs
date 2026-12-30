using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Extensions.DependencyInjection;

using Xunit;
using Xunit.Abstractions;

using Bones.Tests.DI;

namespace Bones.Flow.Tests
{
    public class TestPipelineWith
    {
        private class StepMiddleware : IMiddleware<IRequest>
        {
            private readonly string _name;
            private readonly List<string> _steps;

            public StepMiddleware(string name, List<string> steps)
            {
                _name = name;
                _steps = steps;
            }

            public async Task HandleAsync(IRequest request, Func<Task> next, CancellationToken cancellationToken)
            {
                _steps.Add(_name);
                await next();
            }
        }

        private class StepHandler : IMiddleware<HelloWorldCommand>, IMiddleware<ConcatCommand, string>
        {
            private readonly List<string> _steps;

            public StepHandler(List<string> steps) => _steps = steps;

            public Task HandleAsync(HelloWorldCommand request, Func<Task> next, CancellationToken cancellationToken)
            {
                _steps.Add("handler");
                return Task.CompletedTask;
            }

            public Task<string> HandleAsync(ConcatCommand request, Func<Task<string>> next, CancellationToken cancellationToken)
            {
                _steps.Add("handler");
                return Task.FromResult(request.Left + request.Right);
            }
        }

        private readonly ServiceProvider _provider;

        public TestPipelineWith(ITestOutputHelper output)
        {
            IServiceCollection services = new ServiceCollection();
            services.AddFlow();
            services.AddDebug(output);

            services
                .AddScoped<ActorLicitMiddleware>()
                .AddScoped<HelloWorldCommandHandler>();

            _provider = services.BuildServiceProvider();
        }

        [Fact]
        public async Task MiddlewaresThenHandlerRunInTheSameOrderInBothPipelines()
        {
            var steps = new List<string>();
            var resultSteps = new List<string>();
            using var scope = _provider.CreateScope();

            ICommandHandler<HelloWorldCommand> pipeline = scope.ServiceProvider.GetPipelineFactory<HelloWorldCommand>()
                .With(new StepMiddleware("first", steps))
                .With(new StepMiddleware("second", steps))
                .Add(new StepHandler(steps))
                .Build();

            ICommandHandler<ConcatCommand, string> resultPipeline = scope.ServiceProvider.GetPipelineFactory<ConcatCommand, string>()
                .With(new StepMiddleware("first", resultSteps))
                .With(new StepMiddleware("second", resultSteps))
                .Add(new StepHandler(resultSteps))
                .Build();

            await pipeline.HandleAsync(new HelloWorldCommand());
            await resultPipeline.HandleAsync(new ConcatCommand());

            Assert.Equal(new[] { "first", "second", "handler" }, steps);
            Assert.Equal(steps, resultSteps);
        }

        [Fact]
        public void MiddlewaresAddedWithAddStillBuildTheSamePipeline()
        {
            var expected = new[] { typeof(ActorLicitMiddleware), typeof(HelloWorldCommandHandler) };

            Assert.Equal(expected, Describe(factory => factory.With<ActorLicitMiddleware>().Add<HelloWorldCommandHandler>().Build()));
            Assert.Equal(expected, Describe(factory => factory.Add<ActorLicitMiddleware>().Add<HelloWorldCommandHandler>().Build()));
        }

        [Fact]
        public void PipelineIsNotBuildableBeforeItsHandler()
        {
            Assert.Equal(typeof(IPendingPipelineFactory<>), Assert.Single(ReturnTypes(typeof(IPipelineFactory<>), "With")));
            Assert.Empty(ReturnTypes(typeof(IPendingPipelineFactory<>), "Build"));
        }

        [Fact]
        public void AddKeepsTheSignatureUsedByCompiledPackages()
        {
            // Un paquet déjà compilé cherche Add sur IPipelineFactory lui-même, avec ce type de retour.
            // Le modifier ou le déplacer dans une interface mère compile, mais lève une MissingMethodException à l'exécution.
            Assert.Equal(typeof(IPipelineFactory<>), Assert.Single(ReturnTypes(typeof(IPipelineFactory<>), "Add")));
        }

        private IReadOnlyList<Type> Describe(Func<IPipelineFactory<HelloWorldCommand>, IPipeline<HelloWorldCommand>> build)
        {
            // Un scope par pipeline : la fabrique est partagée dans un même scope
            using var scope = _provider.CreateScope();

            return ((IPipelineDescription)build(scope.ServiceProvider.GetPipelineFactory<HelloWorldCommand>())).MiddlewareTypes;
        }

        private static IEnumerable<Type> ReturnTypes(Type factory, string method)
        {
            return factory.GetMethods()
                .Where(m => m.Name == method)
                .Select(m => m.ReturnType.GetGenericTypeDefinition())
                .Distinct();
        }
    }
}
