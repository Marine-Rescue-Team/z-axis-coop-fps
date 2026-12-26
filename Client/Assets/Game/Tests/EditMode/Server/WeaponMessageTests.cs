using System.Numerics;
using Game.Core;
using Game.Net;
using Mirror;
using NUnit.Framework;

namespace Game.Server.Tests
{
    /// <summary>사격 보고와 결과(#193)가 Mirror로 보내도 값이 그대로인지. 쓰는 순서와 읽는 순서가 어긋나지 않는지 본다.</summary>
    public sealed class WeaponMessageTests
    {
        [Test]
        public void HitVerdict_KeepsEveryValue()
        {
            var report = new WeaponReport(7, WeaponAction.Shot, new Vector3(1f, -2f, 3f), new Vector3(0f, 0.6f, 0.8f),
                true, new Vector3(4f, 5f, -6f), HitZone.Head);

            var read = Send(new WeaponVerdict(report, WeaponOutcome.Damaged, 42, true, new WeaponState(6, 12, true, 0.25f)));

            Assert.That(read.Report, Is.EqualTo(report));
            Assert.That(read.Outcome, Is.EqualTo(WeaponOutcome.Damaged));
            Assert.That(read.Damage, Is.EqualTo(42));
            Assert.That(read.Killed, Is.True);
            Assert.That(read.State, Is.EqualTo(new WeaponState(6, 12, true, 0.25f)));
        }

        [Test]
        public void MissedShot_KeepsOriginAndDirection()
        {
            var report = new WeaponReport(8, WeaponAction.Shot, new Vector3(1f, 2f, 3f), Vector3.UnitZ);

            var read = Send(new WeaponVerdict(report, WeaponOutcome.Accepted, 0, false, new WeaponState(8, 11)));

            Assert.That(read.Report, Is.EqualTo(report));
            Assert.That(read.State, Is.EqualTo(new WeaponState(8, 11)));
        }

        // 없는 동작도 뒤의 값이 밀리지 않고 그대로 와야 권한 쪽이 Invalid로 거절한다.
        [TestCase(WeaponAction.Reload)]
        [TestCase((WeaponAction)200)]
        public void ActionWithoutShot_SendsOnlyNumberAndAction(WeaponAction action)
        {
            var writer = new NetworkWriter();
            writer.WriteWeaponReport(new WeaponReport(9, action));
            Assert.That(writer.Position, Is.EqualTo(5));

            var read = new NetworkReader(writer.ToArraySegment()).ReadWeaponReport();

            Assert.That(read, Is.EqualTo(new WeaponReport(9, action)));
        }

        private static WeaponVerdict Send(WeaponVerdict verdict)
        {
            var writer = new NetworkWriter();
            writer.WriteWeaponVerdict(verdict);
            var reader = new NetworkReader(writer.ToArraySegment());
            var read = reader.ReadWeaponVerdict();
            Assert.That(reader.Remaining, Is.Zero);
            return read;
        }
    }
}
