using System;
using System.Threading.Tasks;

using Microsoft.Extensions.DependencyInjection;

using Xunit;
using Xunit.Abstractions;

using Bones.Tests.DI;

namespace Bones.Flow.Tests
{
    public class TestPipelineConfiguration
    {
        private readonly ServiceProvider _provider;

        public TestPipelineConfiguration(ITestOutputHelper output)
        {
            IServiceCollection services = new ServiceCollection();
            services.AddFlow();
            services.AddDebug(output);
            _provider = services.BuildServiceProvider();
        }

        [Fact]
        public void EmptyPipelineIsRefused()
        {
            using var scope = _provider.CreateScope();

            var ex = Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetPipelineFactory<HelloWorldCommand>().Build());
            Assert.Contains("empty", ex.Message);
        }

        [Fact]
        public async Task PipelineNotConfiguredIsRefused()
        {
            using var scope = _provider.CreateScope();

            ICommandHandler<HelloWorldCommand> pipeline = scope.ServiceProvider.GetRequiredService<IPipeline<HelloWorldCommand>>();
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => pipeline.HandleAsync(new HelloWorldCommand()));
            Assert.Contains("not configured", ex.Message);

            IQueryHandler<ConcatCommand, string> query = scope.ServiceProvider.GetRequiredService<IPipeline<ConcatCommand, string>>();
            await Assert.ThrowsAsync<InvalidOperationException>(() => query.HandleAsync(new ConcatCommand()));
        }
    }
}
