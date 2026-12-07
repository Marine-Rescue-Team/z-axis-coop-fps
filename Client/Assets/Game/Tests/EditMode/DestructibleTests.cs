using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>파괴 가능한 물체와 돌진 공통 규칙(ChargeBreaker).</summary>
    public class DestructibleTests
    {
        // ---- Destructible ----

        [Test]
        public void NewDestructible_IsEnvironmentWithFullHealth()
        {
            var crate = new Destructible(50);

            Assert.AreEqual(Team.Environment, crate.Team);
            Assert.AreEqual(50, crate.MaxHealth);
            Assert.AreEqual(50, crate.CurrentHealth);
            Assert.IsFalse(crate.IsBroken);
            Assert.IsTrue(crate.CanBeDamaged);
        }

        [Test]
        public void Constructor_NonPositiveHealth_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new Destructible(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Destructible(-1));
        }

        [Test]
        public void TakeDamage_ReducesHealth_BreaksAtZero_DamagedThenBrokenOnce()
        {
            var crate = new Destructible(50);
            var events = new List<string>();
            crate.Damaged += (_, damage) => events.Add("Damaged " + damage.Amount);
            crate.Broken += _ => events.Add("Broken");

            crate.TakeDamage(new DamageInfo(20, DamageKind.NormalAttack));
            crate.TakeDamage(new DamageInfo(0, DamageKind.NormalAttack));
            Assert.AreEqual(30, crate.CurrentHealth);
            Assert.IsFalse(crate.IsBroken);

            crate.TakeDamage(new DamageInfo(999, DamageKind.NormalAttack));
            crate.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));

            Assert.AreEqual(0, crate.CurrentHealth);
            Assert.IsTrue(crate.IsBroken);
            Assert.IsFalse(crate.CanBeDamaged);
            CollectionAssert.AreEqual(new[] { "Damaged 20", "Damaged 999", "Broken" }, events);
        }

        [Test]
        public void DamagedListenerBreaksAgain_BrokenRaisedOnce()
        {
            var crate = new Destructible(50);
            var broken = 0;
            crate.Damaged += (c, _) => c.Break();
            crate.Broken += _ => broken++;

            crate.TakeDamage(new DamageInfo(50, DamageKind.NormalAttack));

            Assert.AreEqual(1, broken);
        }

        [Test]
        public void DamagedListenerThrows_BrokenStillRaised()
        {
            var crate = new Destructible(50);
            var broken = 0;
            crate.Damaged += (_, _) => throw new InvalidOperationException();
            crate.Broken += _ => broken++;

            Assert.Throws<InvalidOperationException>(() =>
                crate.TakeDamage(new DamageInfo(50, DamageKind.NormalAttack)));
            Assert.AreEqual(1, broken);
        }

        [Test]
        public void Break_IgnoresHealth_RaisesBrokenWithoutDamaged_OnlyOnce()
        {
            var crate = new Destructible(1000);
            var events = new List<string>();
            crate.Damaged += (_, _) => events.Add("Damaged");
            crate.Broken += _ => events.Add("Broken");

            Assert.IsTrue(crate.Break());
            Assert.IsFalse(crate.Break());

            Assert.AreEqual(0, crate.CurrentHealth);
            Assert.IsTrue(crate.IsBroken);
            CollectionAssert.AreEqual(new[] { "Broken" }, events);
        }

        // ---- 사격과 궁극기 게이지 ----

        [Test]
        public void ShootingAndBreakingDestructible_DoesNotChargeGauge()
        {
            var registry = new UnitRegistry();
            var shooter = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var gauge = new UltimateGauge(registry, shooter, 1000);
            var attack = new Attack(shooter, TestDefinitions.Rifle());
            // 소총 피해(15) 세 발째에 부서진다.
            var crate = new Destructible(40);

            Assert.AreEqual(AttackHitResult.Applied, attack.ApplyHit(crate, 5f));
            Assert.AreEqual(AttackHitResult.Applied, attack.ApplyHit(crate, 5f));
            Assert.AreEqual(AttackHitResult.Applied, attack.ApplyHit(crate, 5f));

            Assert.IsTrue(crate.IsBroken);
            Assert.AreEqual(AttackHitResult.TargetCannotBeDamaged, attack.ApplyHit(crate, 5f));
            Assert.AreEqual(0, gauge.Current);

            // 같은 사격으로 적을 맞히면 찬다(게이지가 살아 있음을 확인).
            var enemy = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            attack.ApplyHit(enemy, 5f);
            Assert.AreEqual(TestDefinitions.RifleDamage, gauge.Current);
        }

        [Test]
        public void EnemyAttack_CanAlsoDamageDestructible()
        {
            var registry = new UnitRegistry();
            var enemy = registry.Create(TestDefinitions.Mob(), Team.Enemy, Vector3.Zero);
            var crate = new Destructible(50);

            Assert.AreEqual(AttackHitResult.Applied, new Attack(enemy, TestDefinitions.Axe()).ApplyHit(crate, 1f));
            Assert.AreEqual(50 - TestDefinitions.AxeDamage, crate.CurrentHealth);
        }

        // ---- ChargeBreaker ----

        [Test]
        public void ChargeBreaker_WhileCharging_BreaksRegardlessOfHealth_ManyPerCharge()
        {
            var breaker = new ChargeBreaker(() => true);
            var broke = new List<Destructible>();
            breaker.Broke += broke.Add;
            var first = new Destructible(10000);
            var second = new Destructible(1);

            Assert.IsTrue(breaker.TryBreak(first));
            Assert.IsTrue(breaker.TryBreak(second));

            Assert.IsTrue(first.IsBroken);
            Assert.IsTrue(second.IsBroken);
            CollectionAssert.AreEqual(new[] { first, second }, broke);
        }

        [Test]
        public void ChargeBreaker_NotCharging_DoesNothing()
        {
            var charging = false;
            var breaker = new ChargeBreaker(() => charging);
            var broke = 0;
            breaker.Broke += _ => broke++;
            var crate = new Destructible(10);

            Assert.IsFalse(breaker.TryBreak(crate));
            Assert.IsFalse(crate.IsBroken);
            Assert.AreEqual(0, broke);

            charging = true;
            Assert.IsTrue(breaker.TryBreak(crate));
        }

        [Test]
        public void ChargeBreaker_AlreadyBroken_ReturnsFalseWithoutEvent()
        {
            var breaker = new ChargeBreaker(() => true);
            var broke = 0;
            breaker.Broke += _ => broke++;
            var crate = new Destructible(10);
            crate.Break();

            Assert.IsFalse(breaker.TryBreak(crate));
            Assert.AreEqual(0, broke);
        }

        [Test]
        public void ChargeBreaker_NullArguments_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => new ChargeBreaker(null));
            Assert.Throws<ArgumentNullException>(() => new ChargeBreaker(() => true).TryBreak(null));
        }
    }
}
