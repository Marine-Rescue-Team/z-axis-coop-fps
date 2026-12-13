using Game.Runtime.Feedback;
using NUnit.Framework;

namespace Game.Runtime.Tests
{
    /// <summary>체력바 지연 막대의 값(#156). 머무는 시간 0.5초, 줄어드는 빠르기 1/초로 본다.</summary>
    public class DamageTrailTests
    {
        private const float Hold = 0.5f;
        private const float Speed = 1f;

        [Test]
        public void Reset_MatchesCurrent()
        {
            var trail = new DamageTrail();
            trail.Reset(0.8f);
            Assert.That(trail.Value, Is.EqualTo(0.8f));
            Assert.That(trail.Tick(0.8f, 1f, Hold, Speed), Is.EqualTo(0.8f), "피해가 없으면 그대로");
        }

        [Test]
        public void Damage_StaysAtOldValueDuringHold_ThenShrinksToCurrent()
        {
            var trail = new DamageTrail();
            trail.Reset(1f);

            Assert.That(trail.Tick(0.7f, 0.1f, Hold, Speed), Is.EqualTo(1f), "깎인 프레임에는 깎이기 전 자리");
            Assert.That(trail.Tick(0.7f, 0.4f, Hold, Speed), Is.EqualTo(1f), "머무는 동안 그대로");
            Assert.That(trail.Tick(0.7f, 0.2f, Hold, Speed), Is.EqualTo(0.9f).Within(1e-4f), "머문 뒤 줄어든다");
            Assert.That(trail.Tick(0.7f, 10f, Hold, Speed), Is.EqualTo(0.7f), "체력 아래로는 내려가지 않는다");
        }

        [Test]
        public void HoldOverflow_IsSpentOnShrinking()
        {
            var trail = new DamageTrail();
            trail.Reset(1f);
            trail.Tick(0.5f, 0f, Hold, Speed);

            Assert.That(trail.Tick(0.5f, 0.6f, Hold, Speed), Is.EqualTo(0.9f).Within(1e-5f));
        }

        [Test]
        public void SecondDamageDuringHold_KeepsFirstValue_AndRestartsHold()
        {
            var trail = new DamageTrail();
            trail.Reset(1f);
            trail.Tick(0.7f, 0f, Hold, Speed);
            trail.Tick(0.7f, 0.4f, Hold, Speed);

            Assert.That(trail.Tick(0.6f, 0.05f, Hold, Speed), Is.EqualTo(1f), "두 번의 피해가 한 띠로 이어진다");
            Assert.That(trail.Tick(0.6f, 0.4f, Hold, Speed), Is.EqualTo(1f), "머무는 시간을 다시 센다");
            Assert.That(trail.Tick(0.6f, 0.2f, Hold, Speed), Is.EqualTo(0.9f).Within(1e-5f));
        }

        [Test]
        public void DamageWhileShrinking_HoldsAtCurrentTrail()
        {
            var trail = new DamageTrail();
            trail.Reset(1f);
            trail.Tick(0.5f, 0f, Hold, Speed);
            trail.Tick(0.5f, 0.7f, Hold, Speed);
            Assert.That(trail.Value, Is.EqualTo(0.8f).Within(1e-5f));

            Assert.That(trail.Tick(0.4f, 0.1f, Hold, Speed), Is.EqualTo(0.8f).Within(1e-5f), "줄어들다 맞으면 그 자리에서 다시 머문다");
            Assert.That(trail.Tick(0.4f, 0.5f, Hold, Speed), Is.EqualTo(0.8f).Within(1e-5f));
        }

        [Test]
        public void Heal_AboveTrail_SnapsUp_AndBelowTrail_KeepsTrail()
        {
            var trail = new DamageTrail();
            trail.Reset(1f);
            trail.Tick(0.5f, 0f, Hold, Speed);

            Assert.That(trail.Tick(0.6f, 0.1f, Hold, Speed), Is.EqualTo(1f), "지연 막대보다 낮은 회복은 띠만 좁힌다");

            trail.Tick(0.2f, 10f, Hold, Speed);
            trail.Tick(0.2f, 10f, Hold, Speed);
            Assert.That(trail.Value, Is.EqualTo(0.2f));
            Assert.That(trail.Tick(1f, 0f, Hold, Speed), Is.EqualTo(1f), "부활·회복으로 오르면 바로 따라간다");
        }
    }
}
