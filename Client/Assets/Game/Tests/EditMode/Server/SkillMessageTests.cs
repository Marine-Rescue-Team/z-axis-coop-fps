using System.Numerics;
using Game.Core;
using Game.Net;
using Mirror;
using NUnit.Framework;

namespace Game.Server.Tests
{
    /// <summary>스킬 상태, 보고, 표시(#195)가 Mirror로 보내도 값이 그대로인지. 쓰는 순서와 읽는 순서가 어긋나지 않는지 본다.</summary>
    public sealed class SkillMessageTests
    {
        // 값을 모두 다르게 두고, 참·거짓은 이웃끼리 섞어 순서가 바뀌면 드러나게 한다.
        [Test]
        public void EmberKitSnapshot_KeepsEveryValue()
        {
            var state = new EmberKitSnapshot(4, new AbilitySnapshot(true, 0.3f, 8f), new AbilitySnapshot(false, 0f, 12f),
                new AbilitySnapshot(true, 7f, 1f), 0.5f, 9, true, new Vector3(0.6f, 0f, -0.8f), false, true, false, 11,
                1.2f, 1.3f, 1.5f, 1.4f, true, 21);
            var writer = new NetworkWriter();
            writer.WriteEmberKitSnapshot(state);
            var reader = new NetworkReader(writer.ToArraySegment());

            Assert.That(reader.ReadEmberKitSnapshot(), Is.EqualTo(state));
            Assert.That(reader.Remaining, Is.Zero);
        }

        [Test]
        public void SkillReport_KeepsEveryValue()
        {
            var report = new SkillReport(SkillAction.ChargeHitWall, new Vector3(1f, 2f, 3f), new Vector3(-4f, 5f, -6f), 7, 8);
            var writer = new NetworkWriter();
            writer.WriteSkillReport(report);

            Assert.That(new NetworkReader(writer.ToArraySegment()).ReadSkillReport(), Is.EqualTo(report));
        }

        [Test]
        public void SkillEvent_KeepsEveryValue()
        {
            var skillEvent = new SkillEvent(SkillEffect.EmberHitWall, new Vector3(1f, 2f, 3f), new Vector3(-4f, 5f, -6f));
            var writer = new NetworkWriter();
            writer.WriteSkillEvent(skillEvent);

            Assert.That(new NetworkReader(writer.ToArraySegment()).ReadSkillEvent(), Is.EqualTo(skillEvent));
        }
    }
}
