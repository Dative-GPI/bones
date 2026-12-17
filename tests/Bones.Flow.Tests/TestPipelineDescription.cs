using System;
using System.Collections.Generic;

using Microsoft.Extensions.DependencyInjection;

using Xunit;
using Xunit.Abstractions;

using Bones.Tests.DI;

namespace Bones.Flow.Tests
{
    public class TestPipelineDescription
    {
        private readonly ServiceProvider _provider;

        public TestPipelineDescription(ITestOutputHelper output)
        {
            IServiceCollection services = new ServiceCollection();
            services.AddFlow();
            services.AddDebug(output);

            services
                .AddScoped<ActorLicitMiddleware>()
                .AddScoped<HelloWorldCommandHandler>()
                .AddScoped(typeof(LogRequestHandler<>))
                .AddScoped(typeof(LogExceptionHandler<>))
                .AddScoped(typeof(NotDefaultMiddleware<>))
                .AddScoped(typeof(NotEmptyMiddleware<>))
                .AddScoped(typeof(DateBoundLicitMiddleware<>))
                .AddScoped(typeof(LogRequestHandler<,>))
                .AddScoped(typeof(LogResultHandler<>))
                .AddScoped<DataQueryHandler>();

            _provider = services.BuildServiceProvider();
        }

        [Fact]
        public void RequestResultPipelineDescribesMiddlewaresInExecutionOrder()
        {
            using var scope = _provider.CreateScope();

            IQueryHandler<DataQuery, IEnumerable<string>> pipeline = scope.ServiceProvider
                .GetPipelineFactory<DataQuery, IEnumerable<string>>()
                .Add<NotDefaultMiddleware<IEnumerable<string>>>()
                .With<ActorLicitMiddleware>()
                .Add<DateBoundLicitMiddleware<string>>()
                .Add<DataQueryHandler>()
                .OnSuccess<LogRequestHandler<DataQuery>>()
                .OnResult<LogResultHandler<IEnumerable<string>>>()
                .OnFailure<LogExceptionHandler<DataQuery>>()
                .Build();

            var description = Assert.IsAssignableFrom<IPipelineDescription>(pipeline);

            Assert.Equal(new[]
            {
                typeof(NotDefaultMiddleware<IEnumerable<string>>),
                typeof(ActorLicitMiddleware),
                typeof(DateBoundLicitMiddleware<string>),
                typeof(DataQueryHandler)
            }, description.MiddlewareTypes);

            Assert.Equal(new[]
            {
                typeof(LogRequestHandler<DataQuery>),
                typeof(LogResultHandler<IEnumerable<string>>),
                typeof(LogExceptionHandler<DataQuery>)
            }, description.HookTypes);
        }

        [Fact]
        public void RequestPipelineDescribesMiddlewaresAndHooks()
        {
            using var scope = _provider.CreateScope();

            ICommandHandler<HelloWorldCommand> pipeline = scope.ServiceProvider
                .GetPipelineFactory<HelloWorldCommand>()
                .Add<ActorLicitMiddleware>()
                .Add<HelloWorldCommandHandler>()
                .OnSuccess<LogRequestHandler<HelloWorldCommand>>()
                .OnFailure<LogExceptionHandler<HelloWorldCommand>>()
                .Build();

            var description = Assert.IsAssignableFrom<IPipelineDescription>(pipeline);

            Assert.Equal(new[] { typeof(ActorLicitMiddleware), typeof(HelloWorldCommandHandler) }, description.MiddlewareTypes);
            Assert.Equal(new[] { typeof(LogRequestHandler<HelloWorldCommand>), typeof(LogExceptionHandler<HelloWorldCommand>) }, description.HookTypes);
        }

        [Fact]
        public void DescriptionOfUnconfiguredPipelineIsRefused()
        {
            using var scope = _provider.CreateScope();

            var pipeline = (IPipelineDescription)scope.ServiceProvider.GetRequiredService<IPipeline<ConcatCommand, string>>();

            var ex = Assert.Throws<InvalidOperationException>(() => pipeline.MiddlewareTypes);
            Assert.Contains("not configured", ex.Message);
        }
    }
}
