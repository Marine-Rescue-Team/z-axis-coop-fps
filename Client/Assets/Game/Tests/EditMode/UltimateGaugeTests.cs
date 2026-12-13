using System;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class UltimateGaugeTests
    {
        private const int Max = 100;

        private UnitRegistry registry;
        private Unit ember;
        private Unit ally;
        private Unit enemy;
        private UltimateGauge gauge;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            ember = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            ally = registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(2, 0, 0));
            enemy = registry.Create(TestDefinitions.Boss(), Team.Enemy, new Vector3(0, 0, 10));
            gauge = new UltimateGauge(registry, ember, Max);
        }

        // ---- 생성과 인자 검사 ----

        [Test]
        public void Constructor_StartsEmpty()
        {
            Assert.AreEqual(ember, gauge.Owner);
            Assert.AreEqual(Max, gauge.Max);
            Assert.AreEqual(0, gauge.Current);
            Assert.IsFalse(gauge.IsFull);
            Assert.IsFalse(gauge.ChargeBlocked);
        }

        [Test]
        public void Constructor_InvalidArguments_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => new UltimateGauge(null, ember, Max));
            Assert.Throws<ArgumentNullException>(() => new UltimateGauge(registry, null, Max));
            Assert.Throws<ArgumentOutOfRangeException>(() => new UltimateGauge(registry, ember, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new UltimateGauge(registry, ember, -1));
        }

        // ---- 무엇으로 차는지 ----

        [Test]
        public void OwnersNormalAttackDamage_ChargesByAmount()
        {
            enemy.TakeDamage(new DamageInfo(7, DamageKind.NormalAttack, ember));

            Assert.AreEqual(7, gauge.Current);
        }

        [Test]
        public void SkillTerrainOtherAttackerOrNoAttacker_DoNotCharge()
        {
            enemy.TakeDamage(new DamageInfo(5, DamageKind.Skill, ember));
            enemy.TakeDamage(new DamageInfo(5, DamageKind.TerrainDevice, ember));
            enemy.TakeDamage(new DamageInfo(5, DamageKind.NormalAttack, ally));
            enemy.TakeDamage(new DamageInfo(5, DamageKind.NormalAttack));

            Assert.AreEqual(0, gauge.Current);
            Assert.AreEqual(TestDefinitions.MaxHealth - 20, enemy.CurrentHealth);
        }

        [Test]
        public void ZeroOrNegativeAmount_IsIgnored()
        {
            gauge.Charge(new DamageInfo(0, DamageKind.NormalAttack, ember));
            gauge.Charge(new DamageInfo(-5, DamageKind.NormalAttack, ember));

            Assert.AreEqual(0, gauge.Current);
        }

        [Test]
        public void AttackApplyHit_ChargesThroughRegistry()
        {
            var attack = new Attack(ember, TestDefinitions.Rifle());

            Assert.IsTrue(attack.TryFire());
            Assert.AreEqual(AttackHitResult.Applied, attack.ApplyHit(enemy, 10f));

            Assert.AreEqual(TestDefinitions.RifleDamage, gauge.Current);
        }

        [Test]
        public void HitOnUnitThatCannotBeDamaged_DoesNotCharge()
        {
            enemy.TakeDamage(new DamageInfo(enemy.CurrentHealth, DamageKind.NormalAttack));
            Assert.AreEqual(UnitLifeState.Downed, enemy.State);

            enemy.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack, ember));

            Assert.AreEqual(0, gauge.Current);
        }

        [Test]
        public void Charge_StopsAtMax()
        {
            gauge.Charge(new DamageInfo(Max - 1, DamageKind.NormalAttack, ember));
            gauge.Charge(new DamageInfo(50, DamageKind.NormalAttack, ember));

            Assert.AreEqual(Max, gauge.Current);
            Assert.IsTrue(gauge.IsFull);

            gauge.Charge(new DamageInfo(int.MaxValue, DamageKind.NormalAttack, ember));
            Assert.AreEqual(Max, gauge.Current);
        }

        [Test]
        public void ChargeBlocked_DoesNotCharge()
        {
            gauge.ChargeBlocked = true;
            gauge.Charge(new DamageInfo(10, DamageKind.NormalAttack, ember));
            Assert.AreEqual(0, gauge.Current);

            gauge.ChargeBlocked = false;
            gauge.Charge(new DamageInfo(10, DamageKind.NormalAttack, ember));
            Assert.AreEqual(10, gauge.Current);
        }

        [Test]
        public void OwnerDownedAndRevived_KeepsGauge()
        {
            gauge.Charge(new DamageInfo(40, DamageKind.NormalAttack, ember));

            ember.TakeDamage(new DamageInfo(ember.CurrentHealth, DamageKind.NormalAttack, enemy));
            Assert.AreEqual(UnitLifeState.Downed, ember.State);
            Assert.AreEqual(40, gauge.Current);

            registry.Tick(TestDefinitions.PlayerReviveDelay);
            Assert.AreEqual(UnitLifeState.Alive, ember.State);
            Assert.AreEqual(40, gauge.Current);
        }

        [Test]
        public void DamageWhileOwnerDowned_DoesNotCharge()
        {
            // 기획서 v0.9.5: 쓰러져 있는 동안에는 자동 충전과 피해 충전 모두 멈춘다.
            // 쏜 뒤 날아가서 맞는 공격이 주인이 쓰러진 뒤 맞아도 차지 않는다.
            ember.TakeDamage(new DamageInfo(ember.CurrentHealth, DamageKind.NormalAttack, enemy));

            enemy.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack, ember));

            Assert.AreEqual(0, gauge.Current);
        }

        [Test]
        public void DamageAfterOwnerRemoved_DoesNotCharge()
        {
            ember.Remove();

            enemy.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack, ember));
            gauge.Tick(10f);

            Assert.AreEqual(0, gauge.Current);
        }

        // ---- 자동 충전 ----

        private const int AutoMax = 10000;

        private UltimateGauge AutoGauge()
        {
            return new UltimateGauge(registry, ember, AutoMax);
        }

        private static void TickFrames(UltimateGauge target, float dt, int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                target.Tick(dt);
            }
        }

        [Test]
        public void AutoCharge_DefaultIsFivePerSecond()
        {
            Assert.AreEqual(5, UltimateGauge.DefaultAutoChargePerSecond);
            Assert.AreEqual(5, gauge.AutoChargePerSecond);
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        [TestCase(240)]
        [TestCase(7)]
        [TestCase(1)]
        public void AutoCharge_OneSecondAtAnyFrameRate_IsExactlyFive(int fps)
        {
            var target = AutoGauge();

            TickFrames(target, 1f / fps, fps);

            Assert.AreEqual(5, target.Current);
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        [TestCase(240)]
        public void AutoCharge_TenSecondsAndLongRun_HasNoDrift(int fps)
        {
            var target = AutoGauge();

            TickFrames(target, 1f / fps, fps * 10);
            Assert.AreEqual(50, target.Current);

            // 100초 더 흘려도 어긋나지 않는다.
            TickFrames(target, 1f / fps, fps * 100);
            Assert.AreEqual(550, target.Current);
        }

        [Test]
        public void AutoCharge_IrregularFrames_CarryRemainder()
        {
            var target = AutoGauge();
            var frames = new[] { 0.013f, 0.05f, 0.0071f, 0.1f, 0.0299f, 0.3f, 0.5f };
            var elapsed = 0d;
            for (var round = 0; round < 50; round++)
            {
                foreach (var dt in frames)
                {
                    target.Tick(dt);
                    elapsed += dt;

                    // 어느 순간이든 지금까지 흐른 시간 × 5의 정수 부분이다.
                    Assert.AreEqual((int)Math.Floor(elapsed * 5d + 1e-4), target.Current);
                }
            }

            // 한 바퀴가 1초라 50바퀴면 250.
            Assert.AreEqual(250, target.Current);
        }

        [Test]
        public void AutoCharge_SmallFramesBelowOneUnit_AddUp()
        {
            var target = AutoGauge();

            target.Tick(0.1f);
            Assert.AreEqual(0, target.Current);
            target.Tick(0.1f);
            Assert.AreEqual(1, target.Current);
            target.Tick(0.05f);
            Assert.AreEqual(1, target.Current);
        }

        [Test]
        public void AutoCharge_LongFrame_ChargesAllAndStopsAtMax()
        {
            var target = AutoGauge();

            target.Tick(3f);
            Assert.AreEqual(15, target.Current);

            gauge.Tick(19.9f);
            Assert.AreEqual(99, gauge.Current);
            gauge.Tick(1000f);
            Assert.AreEqual(Max, gauge.Current);
            Assert.IsTrue(gauge.IsFull);
            gauge.Tick(10f);
            Assert.AreEqual(Max, gauge.Current);
        }

        [Test]
        public void AutoCharge_IgnoresInvalidDeltaTime()
        {
            gauge.Tick(0f);
            gauge.Tick(-1f);
            gauge.Tick(float.NaN);
            gauge.Tick(float.PositiveInfinity);
            gauge.Tick(float.NegativeInfinity);

            Assert.AreEqual(0, gauge.Current);

            gauge.Tick(1f);
            Assert.AreEqual(5, gauge.Current);
        }

        [Test]
        public void AutoCharge_AddsOnTopOfNormalAttackDamage()
        {
            var target = AutoGauge();

            target.Tick(1f);
            enemy.TakeDamage(new DamageInfo(15, DamageKind.NormalAttack, ember));
            target.Tick(1f);

            Assert.AreEqual(25, target.Current);
        }

        [Test]
        public void AutoCharge_SkillTerrainAndOthersDamage_AddNothingBeyondAuto()
        {
            var target = AutoGauge();

            enemy.TakeDamage(new DamageInfo(30, DamageKind.Skill, ember));
            enemy.TakeDamage(new DamageInfo(30, DamageKind.TerrainDevice, ember));
            enemy.TakeDamage(new DamageInfo(30, DamageKind.NormalAttack, ally));
            target.Tick(2f);

            Assert.AreEqual(10, target.Current);
        }

        [Test]
        public void AutoCharge_ZeroRate_DoesNotAutoCharge()
        {
            var target = new UltimateGauge(registry, ember, Max, 0);

            target.Tick(100f);
            Assert.AreEqual(0, target.Current);

            enemy.TakeDamage(new DamageInfo(7, DamageKind.NormalAttack, ember));
            Assert.AreEqual(7, target.Current);
        }

        [Test]
        public void AutoCharge_CustomRate()
        {
            var target = new UltimateGauge(registry, ember, Max, 3);

            TickFrames(target, 1f / 60f, 600);

            Assert.AreEqual(30, target.Current);
        }

        [Test]
        public void Constructor_NegativeAutoCharge_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new UltimateGauge(registry, ember, Max, -1));
        }

        [Test]
        public void AutoCharge_Blocked_StopsAndResumes()
        {
            var target = AutoGauge();
            target.Tick(1f);

            target.ChargeBlocked = true;
            target.Tick(5f);
            Assert.AreEqual(5, target.Current);

            target.ChargeBlocked = false;
            target.Tick(1f);
            Assert.AreEqual(10, target.Current);
        }

        [Test]
        public void AutoCharge_StopsWhileDowned_ResumesAfterRevive_KeepsValue()
        {
            var target = AutoGauge();
            target.Tick(2f);
            Assert.AreEqual(10, target.Current);

            ember.TakeDamage(new DamageInfo(ember.CurrentHealth, DamageKind.NormalAttack, enemy));
            Assert.AreEqual(UnitLifeState.Downed, ember.State);
            TickFrames(target, 1f / 60f, 60 * 5);
            Assert.AreEqual(10, target.Current);

            registry.Tick(TestDefinitions.PlayerReviveDelay);
            Assert.AreEqual(UnitLifeState.Alive, ember.State);
            Assert.AreEqual(10, target.Current);

            TickFrames(target, 1f / 60f, 60);
            Assert.AreEqual(15, target.Current);
        }

        [Test]
        public void TryConsume_ThenAutoCharge_StartsFromZeroWithoutLeftover()
        {
            gauge.Tick(19.9f); // 99.5: 99, 남은 몫 0.5
            Assert.AreEqual(99, gauge.Current);
            gauge.Tick(0.2f); // 가득 차며 남은 몫은 버린다
            Assert.IsTrue(gauge.IsFull);

            Assert.IsTrue(gauge.TryConsume());
            Assert.AreEqual(0, gauge.Current);

            gauge.Tick(0.19f); // 0.95: 남은 몫이 넘어왔다면 1이 된다
            Assert.AreEqual(0, gauge.Current);
            gauge.Tick(0.01f);
            Assert.AreEqual(1, gauge.Current);
        }

        [Test]
        public void AutoCharge_RaisesChangedOnlyWhenValueChanges()
        {
            var changes = 0;
            gauge.Changed += _ => changes++;

            gauge.Tick(0.1f);
            Assert.AreEqual(0, changes);
            gauge.Tick(0.1f);
            Assert.AreEqual(1, changes);
            gauge.Tick(100f);
            Assert.AreEqual(2, changes);
            gauge.Tick(100f);
            Assert.AreEqual(2, changes);
        }

        // ---- 쓰기 ----

        [Test]
        public void TryConsume_NotFull_ReturnsFalseAndKeepsValue()
        {
            gauge.Charge(new DamageInfo(Max - 1, DamageKind.NormalAttack, ember));

            Assert.IsFalse(gauge.TryConsume());
            Assert.AreEqual(Max - 1, gauge.Current);
        }

        [Test]
        public void TryConsume_Full_EmptiesGauge()
        {
            gauge.Charge(new DamageInfo(Max, DamageKind.NormalAttack, ember));

            Assert.IsTrue(gauge.TryConsume());
            Assert.AreEqual(0, gauge.Current);
            Assert.IsFalse(gauge.IsFull);
        }

        [Test]
        public void Changed_RaisedOnlyWhenValueChanges()
        {
            var changes = 0;
            gauge.Changed += _ => changes++;

            gauge.Charge(new DamageInfo(10, DamageKind.Skill, ember));
            Assert.AreEqual(0, changes);

            gauge.Charge(new DamageInfo(Max, DamageKind.NormalAttack, ember));
            Assert.AreEqual(1, changes);

            gauge.Charge(new DamageInfo(10, DamageKind.NormalAttack, ember));
            Assert.AreEqual(1, changes);

            Assert.IsTrue(gauge.TryConsume());
            Assert.AreEqual(2, changes);

            Assert.IsFalse(gauge.TryConsume());
            Assert.AreEqual(2, changes);
        }
    }
}
