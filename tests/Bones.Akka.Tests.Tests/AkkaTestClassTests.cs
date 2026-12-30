using System;
using System.Threading.Tasks;

using Akka.Actor;
using Microsoft.Extensions.Logging;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

using Bones.Tests;

namespace Bones.Akka.Tests.Tests
{
    /// <summary>
    /// Non-régression : Bones.Akka.Tests 1.5.0 dépendait d'Akka.TestKit.Xunit 1.5.14. Avec Akka.TestKit 1.5.76,
    /// le constructeur de toute classe dérivée d'<see cref="AkkaTestClass"/> levait une TypeLoadException
    /// (XunitAssertions). Ces tests tournent en xunit 2.9.3, comme les applications, et passent par toute l'API
    /// publique d'AkkaTestClass, d'AkkaActorWrapper et de ProxyNodeActor.
    /// </summary>
    public class AkkaTestClassTests : AkkaTestClass
    {
        private static readonly TimeSpan RESOLVE_TIMEOUT = TimeSpan.FromSeconds(3);

        public AkkaTestClassTests(ITestOutputHelper output) : base(output)
        {
        }

        [Fact]
        public void FailedExpectationIsAnXunitFailure()
        {
            var probe = CreateTestProbe();

            Assert.ThrowsAny<XunitException>(() => probe.ExpectMsg<string>(STANDARD_TIMEOUT));
        }

        [Fact]
        public void SchedulerOnlyMovesWhenAdvanced()
        {
            var probe = CreateTestProbe();
            Sys.Scheduler.ScheduleTellOnce(TimeSpan.FromHours(1), probe.Ref, "tick", ActorRefs.NoSender);

            probe.ExpectNoMsg(STANDARD_TIMEOUT);

            Scheduler.Advance(TimeSpan.FromHours(1));
            probe.ExpectMsg("tick");
        }

        [Fact]
        public void LoggerWritesToTheTestOutput()
        {
            var logger = CreateLogger<AkkaTestClassTests>();

            Assert.IsType<XunitLogger<AkkaTestClassTests>>(logger);
            logger.LogInformation("Bones.Akka.Tests");
        }

        [Fact]
        public async Task WrappedActorFindsItsChildren()
        {
            Creator<EchoActor> echoCreator = context => Props.Create(() => new EchoActor());
            var parent = CreateWrappedActor(() => new ParentActor(echoCreator), "parent");

            Assert.True(await parent.Exists(RESOLVE_TIMEOUT));
            Assert.True(await parent.HasChild("child", RESOLVE_TIMEOUT));
            Assert.False(await parent.HasChild("missing", STANDARD_TIMEOUT));
            Assert.Equal(parent.ActorRef.Path / "child", (await parent.GetChildOrDefault("child", RESOLVE_TIMEOUT)).Path);
            Assert.Null(await parent.GetChildOrDefault("missing", STANDARD_TIMEOUT));
        }

        [Fact]
        public async Task StoppedActorNoLongerExists()
        {
            var actor = CreateWrappedActor(() => new EchoActor(), "echo");
            Watch(actor.ActorRef);

            Sys.Stop(actor.ActorRef);
            ExpectTerminated(actor.ActorRef);

            Assert.False(await actor.Exists(STANDARD_TIMEOUT));
        }

        [Fact]
        public void WrappedActorCanBeCreatedUnderAProbe()
        {
            var parent = CreateTestProbe();
            var child = CreateWrappedActor(() => new EchoActor(), "child", parent);

            Assert.Equal(parent.Ref.Path / "child", child.ActorRef.Path);

            child.Tell("ping", TestActor);
            ExpectMsg("ping");
        }

        [Fact]
        public void WrappedActorCanBeCreatedFromAnActorContext()
        {
            Func<IUntypedActorContext, AkkaActorWrapper> createChild = context => CreateWrappedActor(() => new EchoActor(), "child", context);
            var host = Sys.ActorOf(Props.Create(() => new HostActor(createChild)), "host");

            host.Tell("create");
            var child = ExpectMsg<AkkaActorWrapper>();

            Assert.Equal(host.Path / "child", child.ActorRef.Path);
        }

        [Fact]
        public void ProxyCreatorForwardsEverythingToTheProbe()
        {
            var probe = CreateTestProbe();
            var proxyCreator = CreateProxyCreator<EchoActor>(probe);
            var parent = CreateWrappedActor(() => new ParentActor(proxyCreator), "parent");

            parent.Tell("hello", TestActor);

            probe.ExpectMsg("hello");
            ExpectNoMsg(STANDARD_TIMEOUT);
        }

        private class EchoActor : ReceiveActor
        {
            public EchoActor()
            {
                ReceiveAny(message => Sender.Tell(message));
            }
        }

        /// <summary>Crée son enfant avec le creator reçu, comme les acteurs des applications.</summary>
        private class ParentActor : ReceiveActor
        {
            public ParentActor(Creator<EchoActor> childCreator)
            {
                var child = Context.ActorOf(childCreator(Context), "child");
                ReceiveAny(message => child.Forward(message));
            }
        }

        private class HostActor : ReceiveActor
        {
            public HostActor(Func<IUntypedActorContext, AkkaActorWrapper> createChild)
            {
                Receive<string>(_ => Sender.Tell(createChild(Context)));
            }
        }
    }
}
