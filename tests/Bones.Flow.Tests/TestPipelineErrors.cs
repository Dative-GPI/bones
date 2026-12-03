using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Xunit;

namespace Bones.Flow.Tests
{
    public class TestPipelineErrors : IDisposable
    {
        private class FailingMiddleware : IMiddleware<HelloWorldCommand>
        {
            private readonly string _message;

            public FailingMiddleware(string message) => _message = message;

            public Task HandleAsync(HelloWorldCommand request, Func<Task> next, CancellationToken cancellationToken) =>
                throw new InvalidOperationException(_message);
        }

        private class CapturingLoggerProvider : ILoggerProvider, ILogger
        {
            public ConcurrentQueue<(LogLevel Level, string Message, Exception Exception)> Entries { get; } = new();

            public ILogger CreateLogger(string categoryName) => this;
            public IDisposable BeginScope<TState>(TState state) => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter) =>
                Entries.Enqueue((logLevel, formatter(state, exception), exception));
            public void Dispose() { }
        }

        private readonly CapturingLoggerProvider _logs = new CapturingLoggerProvider();
        private readonly ConcurrentQueue<Activity> _stopped = new ConcurrentQueue<Activity>();
        private readonly ActivityListener _listener;
        private readonly ServiceProvider _provider;

        public TestPipelineErrors()
        {
            _listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name.StartsWith("Bones.Flow", StringComparison.Ordinal),
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = activity => _stopped.Enqueue(activity)
            };
            ActivitySource.AddActivityListener(_listener);

            _provider = new ServiceCollection()
                .AddFlow()
                .AddLogging(builder => builder.AddProvider(_logs))
                .BuildServiceProvider();
        }

        public void Dispose()
        {
            _listener.Dispose();
            _provider.Dispose();
        }

        [Fact]
        public async Task MiddlewareErrorIsLoggedOnceAndMarksThePipelineTrace()
        {
            // Unique, to find this test's traces among those of the tests running in parallel
            var message = "middleware failed " + Guid.NewGuid();
            using var scope = _provider.CreateScope();
            var pipeline = scope.ServiceProvider.GetPipelineFactory<HelloWorldCommand>()
                .Add(new FailingMiddleware(message))
                .Build();

            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => pipeline.HandleAsync(new HelloWorldCommand()));

            var errors = _logs.Entries.Where(e => e.Level == LogLevel.Error && e.Exception == thrown).ToList();
            var error = Assert.Single(errors);
            Assert.Contains("FailingMiddleware", error.Message);

            var pipelineTrace = Assert.Single(_stopped, a => a.DisplayName == "pipeline"
                && a.Events.Any(e => e.Tags.Any(t => t.Key == "Message" && (string)t.Value == message)));
            Assert.Equal(ActivityStatusCode.Error, pipelineTrace.Status);
        }
    }
}
