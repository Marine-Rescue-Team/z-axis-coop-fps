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
        public void Offline_ShowsFormAndWhyItEnded(RoomSessionEnd end, string status)
        {
            var readout = ConnectReadout.From(new StubSession { LastEnd = end });

            Assert.That(readout.ShowForm, Is.True);
            Assert.That(readout.ShowLeave, Is.False);
            Assert.That(readout.ShowStart, Is.False);
            Assert.That(readout.Status, Is.EqualTo(status));
        }

        [Test]
        public void OnlyInMatch_IsHidden()
        {
            foreach (RoomSessionState state in Enum.GetValues(typeof(RoomSessionState)))
            {
                var readout = ConnectReadout.From(new StubSession { State = state });
                Assert.That(readout.Visible, Is.EqualTo(state != RoomSessionState.InMatch), state.ToString());
            }
        }

        [Test]
        public void Connecting_HidesForm_CanCancel()
        {
            var readout = ConnectReadout.From(new StubSession { State = RoomSessionState.Connecting });

            Assert.That(readout.ShowForm, Is.False);
            Assert.That(readout.ShowLeave, Is.True);
            Assert.That(readout.LeaveText, Is.EqualTo("취소"));
            Assert.That(readout.Status, Is.EqualTo(ConnectReadout.ConnectingText));
        }

        [Test]
        public void InRoom_WithoutMemberList_ShowsOnlyLeave()
        {
            var readout = ConnectReadout.From(InRoom(null));

            Assert.That(readout.Seats, Is.Empty);
            Assert.That(readout.ShowStart, Is.False);
            Assert.That(readout.ShowLeave, Is.True);
            Assert.That(readout.Status, Is.EqualTo(ConnectReadout.NoMemberListText));
        }

        [Test]
        public void Host_NotFull_SeesDisabledStart_AndEmptySeats()
        {
            var readout = ConnectReadout.From(InRoom(new[] { HostMe, Guest }));

            Assert.That(readout.ShowStart, Is.True);
            Assert.That(readout.CanStart, Is.False);
            Assert.That(readout.Seats, Is.EqualTo(new[] { "가  [방장]  (나)", "다", ConnectReadout.EmptySeatText }));
            Assert.That(readout.Status, Does.StartWith("2/3명"));
        }

        [Test]
        public void Host_Full_CanStart()
        {
            var readout = ConnectReadout.From(InRoom(new[] { HostMe, Guest, Guest }));

            Assert.That(readout.CanStart, Is.True);
            Assert.That(readout.Status, Is.EqualTo(ConnectReadout.ReadyText));
        }

        [Test]
        public void Guest_Full_WaitsForHost_WithoutStart()
        {
            var readout = ConnectReadout.From(InRoom(new[] { HostOther, GuestMe, Guest }));

            Assert.That(readout.ShowStart, Is.False);
            Assert.That(readout.CanStart, Is.False);
            Assert.That(readout.Status, Is.EqualTo(ConnectReadout.WaitingForHostText));
        }

        [Test]
        public void Solo_CapacityOne_CanStartAlone()
        {
            Assert.That(ConnectReadout.From(InRoom(new[] { HostMe }, 1)).CanStart, Is.True);
        }

        [Test]
        public void EmptyMemberList_CannotStart()
        {
            var readout = ConnectReadout.From(InRoom(Array.Empty<RoomMember>()));

            Assert.That(readout.CanStart, Is.False);
            Assert.That(readout.Seats.Count, Is.EqualTo(3));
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

            public event Action Changed
            {
                add { }
                remove { }
            }

            public void Connect(string host, ushort port)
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
