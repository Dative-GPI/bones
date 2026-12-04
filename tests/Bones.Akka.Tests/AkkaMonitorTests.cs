using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Threading.Tasks;

using Akka.Actor;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

using Bones.Akka.Monitoring;
using Bones.Akka.Monitoring.DI;

namespace Bones.Akka.Tests
{
    public class AkkaMonitorTests
    {
        private class PingActor : MonitoredReceiveActor
        {
            public PingActor(IServiceProvider sp) : base(sp)
            {
                MonitoredReceive<string>(message =>
                {
                    if (message == "fail") throw new InvalidOperationException("restart me");
                    Sender.Tell("pong");
                });
            }
        }

        [Fact]
        public async Task MailboxGaugeOnlyReportsLivingActors()
        {
            using var provider = new ServiceCollection()
                .AddLogging()
                .AddAkkaMonitoring()
                .BuildServiceProvider();
            var monitor = provider.GetRequiredService<AkkaMonitor>();

            var gauges = 0;
            var measuredPaths = new List<string>();
            using var listener = new MeterListener();
            listener.InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == Consts.BONES_AKKA_MONITORING_METER && instrument.Name == AkkaMetricsNames.MAILBOX_GAUGE)
                {
                    gauges++;
                    l.EnableMeasurementEvents(instrument);
                }
            };
            listener.SetMeasurementEventCallback<int>((instrument, value, tags, state) =>
            {
                foreach (var tag in tags)
                {
                    if (tag.Key == AkkaMetricsNames.ACTOR_PATH_LABEL) measuredPaths.Add((string)tag.Value);
                }
            });
            listener.Start();

            using var system = ActorSystem.Create("monitor-" + Guid.NewGuid().ToString("N"));

            // Actors that come and go, as one actor per device does
            for (var i = 0; i < 20; i++)
            {
                var actor = system.ActorOf(Props.Create(() => new PingActor(provider)), $"device-{i}");
                Assert.Equal("pong", await actor.Ask<string>("ping", TimeSpan.FromSeconds(5)));
                Assert.True(await actor.GracefulStop(TimeSpan.FromSeconds(5)));
            }

            // One living actor, restarted once
            var living = system.ActorOf(Props.Create(() => new PingActor(provider)), "living");
            living.Tell("fail");
            Assert.Equal("pong", await living.Ask<string>("ping", TimeSpan.FromSeconds(5)));

            listener.RecordObservableInstruments();

            Assert.Equal(1, gauges);
            Assert.Single(measuredPaths);
            Assert.EndsWith("/user/living", measuredPaths.Single());
        }
    }
}
