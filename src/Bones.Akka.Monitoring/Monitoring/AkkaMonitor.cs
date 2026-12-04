using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Linq;
using Akka.Actor;

using static Bones.Akka.Monitoring.Consts;

namespace Bones.Akka.Monitoring {
    /// <summary>
    /// Creates the Akka instruments once, and keeps the counters of each living actor: an actor's counters are released
    /// when it stops, so the mailbox gauge only reports living actors.
    /// </summary>
    public class AkkaMonitor : IDisposable
    {
        private readonly Meter _akkaMeter;
        private readonly ConcurrentDictionary<string, ActorCounters> _counters = new ConcurrentDictionary<string, ActorCounters>();

        internal Counter<int> ReceivedMessagesCounter { get; }
        internal Counter<int> CreatedActorCounter { get; }
        internal Counter<int> RestartedActorCounter { get; }
        internal Counter<int> StoppedActorCounter { get; }
        internal Counter<int> UnhandledMessagesCounter { get; }
        internal Histogram<long> MessagesLatencyHistogram { get; }

        public AkkaMonitor()
        {
            _akkaMeter = new Meter(BONES_AKKA_MONITORING_METER, "1.0.0");

            ReceivedMessagesCounter = _akkaMeter.CreateCounter<int>(AkkaMetricsNames.RECEIVED_MESSAGE_COUNTER, description: "count the number of messages received by each message type / actor type pair.");
            CreatedActorCounter = _akkaMeter.CreateCounter<int>(AkkaMetricsNames.CREATED_ACTOR_COUNTER, description: "counts the number of actors started.");
            RestartedActorCounter = _akkaMeter.CreateCounter<int>(AkkaMetricsNames.RESTARTED_ACTOR_COUNTER, description: "counts the number of actor restarts over time.");
            StoppedActorCounter = _akkaMeter.CreateCounter<int>(AkkaMetricsNames.STOPPED_ACTOR_COUNTER, description: "counts the number of actors stopped.");
            UnhandledMessagesCounter = _akkaMeter.CreateCounter<int>(AkkaMetricsNames.UNHANDLED_MESSAGE_COUNTER, description: "counts the number of Unhandled messages by message type.");
            MessagesLatencyHistogram = _akkaMeter.CreateHistogram<long>(AkkaMetricsNames.MESSAGE_LATENCY_HISTOGRAM, unit: "ms", description: "a timer that messages the latency for each message / actor type pair; uses the same end to end measurement that tracing does.");

            // One gauge for all actors: each living actor reports its own measurement
            _akkaMeter.CreateObservableGauge<int>(AkkaMetricsNames.MAILBOX_GAUGE,
                () => _counters.Values.Select(c => c.MailboxMeasurement).ToList(),
                description: "a gauge that measures the queue length of the actor. Should be enabled");
        }

        public ActorCounters GetCounters(IActorContext context)
        {
            return _counters.GetOrAdd(context.Self.Path.ToString(), _ => new ActorCounters(context, this));
        }

        /// <summary>
        /// Forgets the counters of a stopped actor. A restart calls it too (through PostStop): the new instance
        /// gets its counters back from <see cref="GetCounters"/>.
        /// </summary>
        public void ReleaseCounters(IActorContext context, ActorCounters counters)
        {
            _counters.TryRemove(new KeyValuePair<string, ActorCounters>(context.Self.Path.ToString(), counters));
        }

        public void Dispose()
        {
            _akkaMeter.Dispose();
        }
    }
}
