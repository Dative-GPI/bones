using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

using Akka.Actor;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

using Bones.Akka.Monitoring;
using Bones.Akka.Monitoring.DI;
using Bones.Monitoring;
using Bones.Monitoring.Core;

namespace Bones.Monitoring.Tests
{
    public class ErrorTraceTests : IDisposable
    {
        private readonly ConcurrentBag<Activity> _stopped = new ConcurrentBag<Activity>();
        private readonly ActivityListener _listener;
        private readonly string _sourceName = "bones-tests-" + Guid.NewGuid().ToString("N");

        public ErrorTraceTests()
        {
            _listener = new ActivityListener
            {
                ShouldListenTo = _ => true,
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = activity => _stopped.Add(activity)
            };
            ActivitySource.AddActivityListener(_listener);
        }

        public void Dispose() => _listener.Dispose();

        private class FailingBeforeNextMiddleware : MonitoredMiddleware
        {
            public FailingBeforeNextMiddleware(RequestDelegate next, IServiceProvider sp) : base(next, sp) { }

            protected override Task HandleAsync(HttpContext context, RequestDelegate next) =>
                throw new InvalidOperationException("refused before next");
        }

        private class PassingMiddleware : MonitoredMiddleware
        {
            public PassingMiddleware(RequestDelegate next, IServiceProvider sp) : base(next, sp) { }

            protected override Task HandleAsync(HttpContext context, RequestDelegate next) => next(context);
        }

        private ServiceProvider CreateProvider() => new ServiceCollection()
            .AddLogging()
            .AddMonitoring()
            .AddSingleton(new ActivitySource(_sourceName))
            .BuildServiceProvider();

        [Fact]
        public async Task MiddlewareFailingBeforeNextClosesItsTraceInError()
        {
            using var provider = CreateProvider();
            var middleware = new FailingBeforeNextMiddleware(_ => Task.CompletedTask, provider);

            await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(new DefaultHttpContext()));

            var before = Assert.Single(_stopped, a => a.Source.Name == _sourceName);
            Assert.Equal("FailingBeforeNextMiddleware_before", before.DisplayName);
            Assert.Equal(ActivityStatusCode.Error, before.Status);
        }

        [Fact]
        public async Task MiddlewareCallingNextClosesBothTraces()
        {
            using var provider = CreateProvider();
            var middleware = new PassingMiddleware(_ => Task.CompletedTask, provider);

            await middleware.InvokeAsync(new DefaultHttpContext());

            var traces = _stopped.Where(a => a.Source.Name == _sourceName).Select(a => a.DisplayName).OrderBy(n => n).ToList();
            Assert.Equal(new[] { "PassingMiddleware_after", "PassingMiddleware_before" }, traces);
            Assert.All(_stopped.Where(a => a.Source.Name == _sourceName), a => Assert.NotEqual(ActivityStatusCode.Error, a.Status));
        }

        private class FailingActor : MonitoredReceiveActor
        {
            public FailingActor(IServiceProvider sp) : base(sp)
            {
                MonitoredReceive<string>(message =>
                {
                    if (message == "fail") throw new InvalidOperationException("handler failed");
                    Sender.Tell("pong");
                });
                MonitoredReceiveAsync<int>(async number =>
                {
                    await Task.Yield();
                    if (number < 0) throw new InvalidOperationException("async handler failed");
                    Sender.Tell(number);
                });
            }
        }

        [Fact]
        public async Task ActorMessageTraceIsInErrorWhenTheHandlerThrows()
        {
            using var provider = new ServiceCollection()
                .AddLogging()
                .AddAkkaMonitoring()
                .BuildServiceProvider();
            using var system = ActorSystem.Create("traces-" + Guid.NewGuid().ToString("N"));
            var actor = system.ActorOf(Props.Create(() => new FailingActor(provider)), "failing");

            actor.Tell("fail");
            actor.Tell(-1);
            // Processed after the failures (and the restarts they cause)
            Assert.Equal("pong", await actor.Ask<string>("ping", TimeSpan.FromSeconds(5)));
            Assert.Equal(1, await actor.Ask<int>(1, TimeSpan.FromSeconds(5)));

            var messageTraces = _stopped.Where(a => a.Source.Name.StartsWith("Bones.Akka", StringComparison.Ordinal)).ToList();
            Assert.Single(messageTraces, a => a.DisplayName == "String" && a.Status == ActivityStatusCode.Error);
            Assert.Single(messageTraces, a => a.DisplayName == "Int32" && a.Status == ActivityStatusCode.Error);
            Assert.Single(messageTraces, a => a.DisplayName == "String" && a.Status != ActivityStatusCode.Error);
            Assert.Single(messageTraces, a => a.DisplayName == "Int32" && a.Status != ActivityStatusCode.Error);
        }
    }
}
