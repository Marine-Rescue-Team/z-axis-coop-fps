using Game.Net;
using Game.Shared;
using NUnit.Framework;

namespace Game.Server.Tests
{
    /// <summary>방의 입장, 방장, 끝나는 때(#189).</summary>
    public class RoomRosterTests
    {
        private RoomRoster roster;

        [SetUp]
        public void SetUp()
        {
            roster = new RoomRoster();
        }

        private RoomNotice Join(int id)
        {
            return roster.Admit(id, ProtocolVersion.Current, waiting: true, started: false);
        }

        [Test]
        public void FirstPlayer_IsHost_AndStaysHost()
        {
            Join(5);
            Join(2);

            Assert.That(roster.IsHost(5), Is.True);
            Assert.That(roster.IsHost(2), Is.False);
            Assert.That(roster.Count, Is.EqualTo(2));
        }

        [Test]
        public void FourthPlayer_IsRefused_UntilSomeoneLeaves()
        {
            Join(1);
            Join(2);
            Join(3);

            Assert.That(Join(4), Is.EqualTo(RoomNotice.RoomFull));
            Assert.That(roster.Count, Is.EqualTo(3));

            roster.Leave(3, started: false, intentional: false, now: 0);
            Assert.That(Join(4), Is.EqualTo(RoomNotice.None));
        }

        [Test]
        public void Admit_RefusesWrongVersion_StartedMatch_AndUnopenedRoom()
        {
            Assert.That(roster.Admit(1, ProtocolVersion.Current + 1, true, false), Is.EqualTo(RoomNotice.VersionMismatch));
            Assert.That(roster.Admit(1, ProtocolVersion.Current, false, true), Is.EqualTo(RoomNotice.AlreadyStarted));
            Assert.That(roster.Admit(1, ProtocolVersion.Current, false, false), Is.EqualTo(RoomNotice.NotReady));
            Assert.That(roster.Count, Is.Zero);
            Assert.That(roster.IsHost(1), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void GuestLeaving_NeverEndsRoom(bool started)
        {
            Join(1);
            Join(2);

            Assert.That(roster.Leave(2, started, intentional: true, now: 0), Is.False);
            Assert.That(roster.IsHostGraceOver(1000), Is.False);
        }

        [TestCase(false, false, true)]
        [TestCase(false, true, true)]
        [TestCase(true, true, true)]
        [TestCase(true, false, false)]
        public void HostLeaving_EndsRoomAtOnce_ExceptWhenDroppedDuringMatch(bool started, bool intentional, bool endsNow)
        {
            Join(1);
            Join(2);

            Assert.That(roster.Leave(1, started, intentional, now: 10), Is.EqualTo(endsNow));
        }

        [Test]
        public void DroppedHost_EndsRoomAfterGrace()
        {
            Join(1);
            Join(2);
            roster.Leave(1, started: true, intentional: false, now: 10);

            Assert.That(roster.IsHostGraceOver(10 + RoomRoster.HostGraceSeconds - 0.1), Is.False);
            Assert.That(roster.IsHostGraceOver(10 + RoomRoster.HostGraceSeconds), Is.True);
        }

        [Test]
        public void Clear_StartsNewRoomWithNewHost()
        {
            Join(1);
            roster.Leave(1, started: true, intentional: false, now: 0);
            roster.Clear();

            Assert.That(roster.IsHostGraceOver(1000), Is.False);
            Join(2);
            Assert.That(roster.IsHost(2), Is.True);
        }
    }
}
