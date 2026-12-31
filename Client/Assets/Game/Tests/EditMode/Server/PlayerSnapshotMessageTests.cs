using System.Numerics;
using Game.Core;
using Game.Net;
using Mirror;
using NUnit.Framework;

namespace Game.Server.Tests
{
    /// <summary>플레이어 상태(PlayerSnapshot)가 Mirror로 보내도 값이 그대로인지. 쓰는 순서와 읽는 순서가 어긋나지 않는지 본다.</summary>
    public sealed class PlayerSnapshotMessageTests
    {
        [Test]
        public void WriteThenRead_KeepsEveryValue()
        {
            var unit = new UnitSnapshot(37, 120, UnitLifeState.Downed, 1.5f, new Vector3(1f, -2f, 3f), removed: true,
                stunRemaining: 0.75f, stunCount: 3);
            var writer = new NetworkWriter();
            writer.WritePlayerSnapshot(new PlayerSnapshot(4, unit, 55, 100));

            var read = new NetworkReader(writer.ToArraySegment()).ReadPlayerSnapshot();

            Assert.That(read.UnitSerial, Is.EqualTo(4));
            Assert.That(read.GaugeCurrent, Is.EqualTo(55));
            Assert.That(read.GaugeMax, Is.EqualTo(100));
            Assert.That(read.Unit.Health, Is.EqualTo(37));
            Assert.That(read.Unit.MaxHealth, Is.EqualTo(120));
            Assert.That(read.Unit.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(read.Unit.InvincibleRemaining, Is.EqualTo(1.5f));
            Assert.That(read.Unit.DownedDirection, Is.EqualTo(new Vector3(1f, -2f, 3f)));
            Assert.That(read.Unit.Removed, Is.True);
            Assert.That(read.Unit.StunRemaining, Is.EqualTo(0.75f));
            Assert.That(read.Unit.StunCount, Is.EqualTo(3));
        }
    }
}
