using System;
using System.Collections.Generic;
using Game.Net;
using NUnit.Framework;

namespace Game.Connect.Tests
{
    public class ConnectReadoutTests
    {
        private static readonly RoomMember HostMe = new RoomMember("가", true, true);
        private static readonly RoomMember HostOther = new RoomMember("가", true, false);
        private static readonly RoomMember GuestMe = new RoomMember("나", false, true);
        private static readonly RoomMember Guest = new RoomMember("다", false, false);

        [TestCase(RoomSessionEnd.None, "")]
        [TestCase(RoomSessionEnd.CouldNotConnect, ConnectReadout.CouldNotConnectText)]
        [TestCase(RoomSessionEnd.ConnectionLost, ConnectReadout.ConnectionLostText)]
        [TestCase(RoomSessionEnd.VersionMismatch, ConnectReadout.VersionMismatchText)]
        [TestCase(RoomSessionEnd.RoomFull, ConnectReadout.RoomFullText)]
        [TestCase(RoomSessionEnd.AlreadyStarted, ConnectReadout.AlreadyStartedText)]
        [TestCase(RoomSessionEnd.NotReady, ConnectReadout.NotReadyText)]
        [TestCase(RoomSessionEnd.HostLeft, ConnectReadout.HostLeftText)]
        public void Describe_TellsWhyItEnded(RoomSessionEnd end, string text)
        {
            Assert.That(ConnectReadout.Describe(end), Is.EqualTo(text));
        }

        [Test]
        public void Offline_ShowsTheOpenPageAndNotice_BackOnlyOutsideHome()
        {
            foreach (ConnectPage page in Enum.GetValues(typeof(ConnectPage)))
            {
                var readout = Read(new StubSession(), page, notice: "안내");

                Assert.That(readout.Page, Is.EqualTo(page));
                Assert.That(readout.ShowLeave, Is.EqualTo(page != ConnectPage.Home), page.ToString());
                Assert.That(readout.ShowStart, Is.False);
                Assert.That(readout.Status, Is.EqualTo("안내"));
            }
        }

        [Test]
        public void FindingRoom_HidesPages_CanCancel()
        {
            var readout = Read(new StubSession(), ConnectPage.Multi, true);

            Assert.That(readout.Page, Is.Null);
            Assert.That(readout.ShowLeave, Is.True);
            Assert.That(readout.LeaveText, Is.EqualTo("취소"));
            Assert.That(readout.Status, Is.EqualTo(ConnectReadout.FindingText));
        }

        [TestCase(3, "ABCDE")]
        [TestCase(1, "")]
        public void RoomCode_IsShownOnlyWhenOthersCanJoin(int capacity, string shown)
        {
            var session = InRoom(new[] { HostMe }, capacity);
            session.RoomCode = "ABCDE";

            Assert.That(Read(session).RoomCode, Is.EqualTo(shown));
        }

        [Test]
        public void HeroTakenByOther_CannotBePicked_MineCan()
        {
            var readout = Read(Picking(Pick(HostMe, RoomHero.Ember), Pick(Guest, RoomHero.Twig)));

            Assert.That(readout.Heroes.Count, Is.EqualTo(3));
            Assert.That(readout.Heroes[0].Mine, Is.True);
            Assert.That(readout.Heroes[0].CanPick, Is.True);
            Assert.That(readout.Heroes[1].Mine, Is.False);
            Assert.That(readout.Heroes[1].CanPick, Is.False);
            Assert.That(readout.Heroes[1].Owner, Is.EqualTo("다"));
            Assert.That(readout.Heroes[2].CanPick, Is.True);
            Assert.That(readout.Seats[1], Is.EqualTo("다  트위그"));
        }

        [Test]
        public void Host_CannotStart_UntilEveryonePicked()
        {
            var waiting = Read(Picking(Pick(HostMe, RoomHero.Ember), Pick(Guest, RoomHero.Twig), Guest));
            Assert.That(waiting.CanStart, Is.False);
            Assert.That(waiting.Status, Is.EqualTo(ConnectReadout.WaitingForPicksText));

            var mine = Read(Picking(HostMe, Pick(Guest, RoomHero.Twig), Pick(Guest, RoomHero.Bobbin)));
            Assert.That(mine.CanStart, Is.False);
            Assert.That(mine.Status, Is.EqualTo(ConnectReadout.PickHeroText));

            var ready = Read(Picking(Pick(HostMe, RoomHero.Ember), Pick(Guest, RoomHero.Twig), Pick(Guest, RoomHero.Bobbin)));
            Assert.That(ready.CanStart, Is.True);
        }

        [Test]
        public void ServerWithoutHeroPicks_ShowsNoHeroes()
        {
            Assert.That(Read(InRoom(new[] { HostMe })).Heroes, Is.Empty);
        }

        [Test]
        public void OnlyInMatch_IsHidden()
        {
            foreach (RoomSessionState state in Enum.GetValues(typeof(RoomSessionState)))
            {
                var readout = Read(new StubSession { State = state });
                Assert.That(readout.Visible, Is.EqualTo(state != RoomSessionState.InMatch), state.ToString());
            }
        }

        [Test]
        public void Connecting_HidesForm_CanCancel()
        {
            var readout = Read(new StubSession { State = RoomSessionState.Connecting });

            Assert.That(readout.Page, Is.Null);
            Assert.That(readout.ShowLeave, Is.True);
            Assert.That(readout.LeaveText, Is.EqualTo("취소"));
            Assert.That(readout.Status, Is.EqualTo(ConnectReadout.ConnectingText));
        }

        [Test]
        public void InRoom_WithoutMemberList_ShowsOnlyLeave()
        {
            var readout = Read(InRoom(null));

            Assert.That(readout.Seats, Is.Empty);
            Assert.That(readout.ShowStart, Is.False);
            Assert.That(readout.ShowLeave, Is.True);
            Assert.That(readout.Status, Is.EqualTo(ConnectReadout.NoMemberListText));
        }

        [Test]
        public void Host_NotFull_SeesDisabledStart_AndEmptySeats()
        {
            var readout = Read(InRoom(new[] { HostMe, Guest }));

            Assert.That(readout.ShowStart, Is.True);
            Assert.That(readout.CanStart, Is.False);
            Assert.That(readout.Seats, Is.EqualTo(new[] { "가  [방장]  (나)", "다", ConnectReadout.EmptySeatText }));
            Assert.That(readout.Status, Does.StartWith("2/3명"));
        }

        [Test]
        public void Host_Full_CanStart()
        {
            var readout = Read(InRoom(new[] { HostMe, Guest, Guest }));

            Assert.That(readout.CanStart, Is.True);
            Assert.That(readout.Status, Is.EqualTo(ConnectReadout.ReadyText));
        }

        [Test]
        public void Guest_Full_WaitsForHost_WithoutStart()
        {
            var readout = Read(InRoom(new[] { HostOther, GuestMe, Guest }));

            Assert.That(readout.ShowStart, Is.False);
            Assert.That(readout.CanStart, Is.False);
            Assert.That(readout.Status, Is.EqualTo(ConnectReadout.WaitingForHostText));
        }

        [Test]
        public void Solo_CapacityOne_CanStartAlone()
        {
            Assert.That(Read(InRoom(new[] { HostMe }, 1)).CanStart, Is.True);
        }

        [Test]
        public void EmptyMemberList_CannotStart()
        {
            var readout = Read(InRoom(Array.Empty<RoomMember>()));

            Assert.That(readout.CanStart, Is.False);
            Assert.That(readout.Seats.Count, Is.EqualTo(3));
        }

        private static ConnectReadout Read(IRoomSession session, ConnectPage page = ConnectPage.Home, bool finding = false,
            string notice = "")
        {
            return ConnectReadout.From(session, page, finding, notice);
        }

        private static RoomMember Pick(RoomMember member, RoomHero hero)
        {
            return new RoomMember(member.Name, member.IsHost, member.IsMe, hero);
        }

        private static StubSession Picking(params RoomMember[] members)
        {
            var session = InRoom(members);
            session.CanPickHero = true;
            return session;
        }

        private static StubSession InRoom(IReadOnlyList<RoomMember> members, int capacity = 3)
        {
            return new StubSession { State = RoomSessionState.InRoom, Members = members, Capacity = capacity };
        }

        private sealed class StubSession : IRoomSession
        {
            public RoomSessionState State { get; set; }

            public RoomSessionEnd LastEnd { get; set; }

            public IReadOnlyList<RoomMember> Members { get; set; }

            public int Capacity { get; set; } = 3;

            public string RoomCode { get; set; } = string.Empty;

            public bool CanPickHero { get; set; }

            public event Action Changed
            {
                add { }
                remove { }
            }

            public void Connect(string host, ushort port, string roomCode = "", bool single = false)
            {
            }

            public void PickHero(RoomHero hero)
            {
            }

            public void Leave()
            {
            }

            public void RequestStart()
            {
            }
        }
    }
}
