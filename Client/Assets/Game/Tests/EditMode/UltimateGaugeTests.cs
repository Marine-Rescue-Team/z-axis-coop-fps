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
        public void DownedOwnersBulletsStillInFlight_StillCharge()
        {
            // 쏜 뒤 날아가서 맞는 공격은 맞는 순간 주인이 쓰러져 있을 수 있다. 일반 공격 피해라 센다.
            ember.TakeDamage(new DamageInfo(ember.CurrentHealth, DamageKind.NormalAttack, enemy));

            enemy.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack, ember));

            Assert.AreEqual(10, gauge.Current);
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
