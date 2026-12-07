using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>연사하면 벌어지는 탄 퍼짐(#99). 크기와 회복은 Attack이 정하고, 방향은 PlayerWeapon이 고른다.</summary>
    public class AttackSpreadTests
    {
        private const float Tolerance = 1e-4f;
        private const float Frame = 1f / 60f;

        private UnitRegistry registry;
        private Unit ember;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            ember = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
        }

        private Attack SpreadRifle()
        {
            return new Attack(ember, TestDefinitions.RifleWithModifiers());
        }

        /// <summary>누르고 있는 동안 프레임마다 Tick 후 TryFire. 성공한 발마다 LastShotSpread를 모은다.</summary>
        private static List<float> HoldFire(Attack attack, int shots, float frameTime = Frame)
        {
            var spreads = new List<float>();
            var guard = 0;
            while (spreads.Count < shots && guard++ < 100000)
            {
                attack.Tick(frameTime);
                if (attack.TryFire())
                {
                    spreads.Add(attack.LastShotSpread);
                }
            }

            return spreads;
        }

        private static void Rest(Attack attack, float seconds, float frameTime = Frame)
        {
            var frames = (int)Math.Round(seconds / frameTime);
            for (var i = 0; i < frames; i++)
            {
                attack.Tick(frameTime);
            }
        }

        [Test]
        public void Constructor_RejectsOutOfRangeValues()
        {
            Assert.DoesNotThrow(() => new AttackSpread(0.15f, 1.5f, 0f, 3f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AttackSpread(0f, 1.5f, 0.3f, 3f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AttackSpread(float.NaN, 1.5f, 0.3f, 3f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AttackSpread(0.15f, 0f, 0.3f, 3f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AttackSpread(0.15f, 90f, 0.3f, 3f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AttackSpread(0.15f, float.NaN, 0.3f, 3f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AttackSpread(0.15f, 1.5f, -0.1f, 3f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AttackSpread(0.15f, 1.5f, float.NaN, 3f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AttackSpread(0.15f, 1.5f, 0.3f, 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new AttackSpread(0.15f, 1.5f, 0.3f, float.PositiveInfinity));
        }

        [Test]
        public void WithoutSpread_AlwaysZero_LikeBefore()
        {
            var attack = new Attack(ember, TestDefinitions.Rifle());

            var spreads = HoldFire(attack, 20);

            Assert.AreEqual(20, spreads.Count);
            CollectionAssert.AreEqual(new float[20], spreads);
            Assert.AreEqual(0f, attack.CurrentSpread);
        }

        [Test]
        public void NewAttack_HasZeroSpread()
        {
            var attack = SpreadRifle();

            Assert.AreEqual(0f, attack.CurrentSpread);
            Assert.AreEqual(0f, attack.LastShotSpread);
        }

        [Test]
        public void HoldingFire_FirstShotExactlyZero_ThenGrowsPerShot_UpToMax()
        {
            var attack = SpreadRifle();

            var spreads = HoldFire(attack, 14);

            // 쏜 발은 쏘기 전의 퍼짐을 쓴다: 0, 0.15, 0.3, … 1.35, 1.5(11발째), 그 뒤 1.5.
            Assert.AreEqual(0f, spreads[0]);
            for (var i = 0; i < spreads.Count; i++)
            {
                var expected = Math.Min(TestDefinitions.RifleMaxSpread, i * TestDefinitions.RifleSpreadPerShot);
                Assert.That(spreads[i], Is.EqualTo(expected).Within(Tolerance), "shot " + (i + 1));
            }

            Assert.That(attack.CurrentSpread, Is.EqualTo(TestDefinitions.RifleMaxSpread).Within(Tolerance));
        }

        [Test]
        public void HoldingFire_AtFireInterval_NeverRecovers()
        {
            // 발사 간격 0.125초가 회복 대기 0.3초보다 짧아 누르고 있는 동안 줄지 않는다.
            var attack = SpreadRifle();
            HoldFire(attack, 11);
            var spreads = HoldFire(attack, 10);

            foreach (var spread in spreads)
            {
                Assert.That(spread, Is.EqualTo(TestDefinitions.RifleMaxSpread).Within(Tolerance));
            }
        }

        [Test]
        public void Recovery_StartsAfterDelay_ThenThreeDegreesPerSecond_BackToZero()
        {
            var attack = SpreadRifle();
            HoldFire(attack, 11);
            Assert.That(attack.CurrentSpread, Is.EqualTo(1.5f).Within(Tolerance));

            attack.Tick(0.3f);
            Assert.That(attack.CurrentSpread, Is.EqualTo(1.5f).Within(Tolerance), "대기 중에는 그대로");

            attack.Tick(0.1f);
            Assert.That(attack.CurrentSpread, Is.EqualTo(1.2f).Within(Tolerance));

            attack.Tick(0.3f);
            Assert.That(attack.CurrentSpread, Is.EqualTo(0.3f).Within(Tolerance));

            attack.Tick(0.2f);
            Assert.AreEqual(0f, attack.CurrentSpread, "0 아래로 내려가지 않는다");

            attack.Tick(1f);
            Assert.AreEqual(0f, attack.CurrentSpread);
        }

        [Test]
        public void Recovery_TickAcrossDelayBoundary_CountsOnlyTimePastDelay()
        {
            var attack = SpreadRifle();
            HoldFire(attack, 3); // 다음 발 0.45도
            attack.Tick(0.25f);
            Assert.That(attack.CurrentSpread, Is.EqualTo(0.45f).Within(Tolerance));

            // 0.25 → 0.35초: 대기(0.3)를 넘은 0.05초만 회복한다. 3 × 0.05 = 0.15.
            attack.Tick(0.1f);

            Assert.That(attack.CurrentSpread, Is.EqualTo(0.3f).Within(Tolerance));
        }

        [TestCase(1f / 30f)]
        [TestCase(1f / 60f)]
        [TestCase(1f / 144f)]
        public void Recovery_SameAtAnyFrameRate(float frameTime)
        {
            var attack = SpreadRifle();
            HoldFire(attack, 11, frameTime);

            Rest(attack, 0.6f, frameTime);

            // 대기 0.3초 뒤 0.3초 회복: 1.5 - 0.9 = 0.6. 마지막 발이 프레임 안 어디서 났는지에 따라 한 프레임 이내로 다를 수 있다.
            Assert.That(attack.CurrentSpread, Is.EqualTo(0.6f).Within(3f * frameTime + Tolerance));
        }

        [Test]
        public void ShotAfterPartialRecovery_UsesRecoveredSpread_AndGrowsFromThere()
        {
            var attack = SpreadRifle();
            HoldFire(attack, 11);
            attack.Tick(0.4f); // 1.5 - 0.3 = 1.2

            Assert.IsTrue(attack.TryFire());

            Assert.That(attack.LastShotSpread, Is.EqualTo(1.2f).Within(Tolerance));
            Assert.That(attack.CurrentSpread, Is.EqualTo(1.35f).Within(Tolerance));
        }

        [Test]
        public void FailedTryFire_DoesNotChangeSpread()
        {
            var attack = SpreadRifle();
            Assert.IsTrue(attack.TryFire());
            var current = attack.CurrentSpread;

            Assert.IsFalse(attack.TryFire()); // 발사 간격 중

            Assert.AreEqual(current, attack.CurrentSpread);
            Assert.AreEqual(0f, attack.LastShotSpread);
        }

        [Test]
        public void FullyRecovered_NextShotIsExactlyZeroAgain()
        {
            var attack = SpreadRifle();
            HoldFire(attack, 11);
            Rest(attack, 1f);

            var spreads = HoldFire(attack, 1);

            Assert.AreEqual(0f, spreads[0]);
        }
    }
}
