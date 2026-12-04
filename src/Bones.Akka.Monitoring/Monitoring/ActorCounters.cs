using System.Collections.Generic;
using System.Diagnostics.Metrics;
using Akka.Actor;

namespace Bones.Akka.Monitoring
{
    /// <summary>
    /// The tags of one actor, applied to the instruments shared by all actors (see <see cref="AkkaMonitor"/>).
    /// </summary>
    public class ActorCounters
    {
        private readonly KeyValuePair<string, object> _actorPathTag;
        private readonly KeyValuePair<string, object> _actorTypeTag;
        private readonly AkkaMonitor _monitor;

        private int _currentNumberOfMessages;

        internal ActorCounters(IActorContext context, AkkaMonitor monitor)
        {
            _monitor = monitor;
            _actorTypeTag = new KeyValuePair<string, object>(AkkaMetricsNames.ACTOR_TYPE_LABEL, context.Props.Type.ToString());
            _actorPathTag = new KeyValuePair<string, object>(AkkaMetricsNames.ACTOR_PATH_LABEL, context.Self.Path.ToString());
        }

        internal Measurement<int> MailboxMeasurement => new Measurement<int>(_currentNumberOfMessages, _actorTypeTag, _actorPathTag);

        public void UpdateMessageQueueCounter(int numberOfMessages)
        {
            _currentNumberOfMessages = numberOfMessages;
        }

        public void IncrementCreatedActorsCounter()
        {
            _monitor.CreatedActorCounter.Add(1, _actorTypeTag, _actorPathTag);
        }

        public void IncrementMessagesCounter(KeyValuePair<string, object> messageTag)
        {
            _monitor.ReceivedMessagesCounter.Add(1, _actorTypeTag, _actorPathTag, messageTag);
        }

        public void RecordMessageLatency(long latency, KeyValuePair<string, object> messageType)
        {
            _monitor.MessagesLatencyHistogram.Record(latency, _actorTypeTag, _actorPathTag, messageType);
        }

        public void IncrementRestartedActorsCounter(KeyValuePair<string, object> exceptionTypeTag)
        {
            _monitor.RestartedActorCounter.Add(1, _actorTypeTag, _actorPathTag, exceptionTypeTag);
        }

        public void IncrementStoppedActorsCounter()
        {
            _monitor.StoppedActorCounter.Add(1, _actorTypeTag, _actorPathTag);
        }

        public void IncrementUnhandledMessagesCounter(KeyValuePair<string, object> messageTag)
        {
            _monitor.UnhandledMessagesCounter.Add(1, _actorTypeTag, _actorPathTag, messageTag);
        }
    }
}
