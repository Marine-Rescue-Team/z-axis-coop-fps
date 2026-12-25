using System.Collections.Generic;
using System.Linq;
using Game.Net;
using NUnit.Framework;

namespace Game.Connect.Tests
{
    public class RoomMemberOrderTests
    {
        [Test]
        public void HostFirst_ThenJoinOrder_NumberedInThatOrder()
        {
            var ids = new List<uint> { 9, 4, 7 };
            MirrorRoomSession.SortMembers(ids, 7);
            var members = MirrorRoomSession.Describe(ids, 7, 9);

            Assert.That(ids, Is.EqualTo(new uint[] { 7, 4, 9 }));
            Assert.That(members.Select(m => m.Name), Is.EqualTo(new[] { "플레이어 1", "플레이어 2", "플레이어 3" }));
            Assert.That(members.Select(m => m.IsHost), Is.EqualTo(new[] { true, false, false }));
            Assert.That(members.Select(m => m.IsMe), Is.EqualTo(new[] { false, false, true }));
        }

        [Test]
        public void WithoutHost_JoinOrder()
        {
            var ids = new List<uint> { 9, 4 };
            MirrorRoomSession.SortMembers(ids, 0);

            Assert.That(ids, Is.EqualTo(new uint[] { 4, 9 }));
            Assert.That(MirrorRoomSession.Describe(ids, 0, 4).Any(m => m.IsHost), Is.False);
        }
    }
}
