using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class AreaBlastTests
    {
        private const int BlastDamage = 10;
        private const float Range = 15f;
        private const int GateDurability = 500;

        private UnitRegistry registry;
        private Unit enemy;
        private Unit player;
        private Gate gate;
        private Attack attack;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            enemy = registry.Create(TestDefinitions.Mob(), Team.Enemy, Vector3.Zero);
            player = registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(0f, 0f, Range));
            gate = new Gate(Team.Player, GateDurability);
            attack = new Attack(enemy, new AttackDefinition(BlastDamage, 2.5f, Range, magazineSize: 0,
                reloadTime: 0f));
        }

        [Test]
        public void Apply_AtRange_DamagesPlayerAndGate_WithNormalAttackFromOwner()
        {
            var received = new List<DamageInfo>();
            player.Damaged += (_, damage) => received.Add(damage);
            gate.Damaged += (_, damage) => received.Add(damage);
            var targets = new IDamageable[] { player, gate };
            var hitUnits = new List<Unit> { enemy };

            Assert.IsTrue(attack.TryFire());
            var count = AreaBlast.Apply(attack, Range, targets, hitUnits);

            Assert.AreEqual(2, count);
            Assert.AreEqual(TestDefinitions.MaxHealth - BlastDamage, player.CurrentHealth);
            Assert.AreEqual(GateDurability - BlastDamage, gate.CurrentDurability);
            CollectionAssert.AreEqual(new[] { player }, hitUnits);
            Assert.AreEqual(2, received.Count);
            foreach (var damage in received)
            {
                Assert.AreEqual(BlastDamage, damage.Amount);
                Assert.AreEqual(DamageKind.NormalAttack, damage.Kind);
                Assert.AreSame(enemy, damage.Attacker);
            }
        }

        [Test]
        public void Apply_SameTeam_DoesNotDamageEnemies()
        {
            var ally = registry.Create(TestDefinitions.Mob(), Team.Enemy, Vector3.Zero);
            var targets = new IDamageable[] { enemy, ally };
            var hitUnits = new List<Unit>();

            var count = AreaBlast.Apply(attack, 0f, targets, hitUnits);

            Assert.AreEqual(0, count);
            Assert.AreEqual(TestDefinitions.MaxHealth, enemy.CurrentHealth);
            Assert.AreEqual(TestDefinitions.MaxHealth, ally.CurrentHealth);
            Assert.IsEmpty(hitUnits);
        }

        [TestCase(Range + 0.01f)]
        [TestCase(float.NaN)]
        public void Apply_OutOfRange_DoesNotDamagePlayerOrGate(float ownerToBlastDistance)
        {
            var targets = new IDamageable[] { player, gate };
            var hitUnits = new List<Unit> { player };

            var count = AreaBlast.Apply(attack, ownerToBlastDistance, targets, hitUnits);

            Assert.AreEqual(0, count);
            Assert.AreEqual(TestDefinitions.MaxHealth, player.CurrentHealth);
            Assert.AreEqual(GateDurability, gate.CurrentDurability);
            Assert.IsEmpty(hitUnits);
        }

        [Test]
        public void Apply_NullAndRepeatedTargets_AreSkipped()
        {
            var targets = new IDamageable[] { null, player, gate, player, null, gate };
            var hitUnits = new List<Unit>();

            var count = AreaBlast.Apply(attack, Range, targets, hitUnits);

            Assert.AreEqual(2, count);
            Assert.AreEqual(TestDefinitions.MaxHealth - BlastDamage, player.CurrentHealth);
            Assert.AreEqual(GateDurability - BlastDamage, gate.CurrentDurability);
            CollectionAssert.AreEqual(new[] { player }, hitUnits);
        }

        [Test]
        public void Apply_OwnerRemovedAfterFire_StillDamagesTarget()
        {
            Assert.IsTrue(attack.TryFire());
            enemy.Remove();
            var targets = new IDamageable[] { player };
            var hitUnits = new List<Unit>();

            var count = AreaBlast.Apply(attack, Range, targets, hitUnits);

            Assert.AreEqual(1, count);
            Assert.AreEqual(TestDefinitions.MaxHealth - BlastDamage, player.CurrentHealth);
            CollectionAssert.AreEqual(new[] { player }, hitUnits);
        }

        [Test]
        public void Apply_DamageListenerChangesTargetList_UsesOriginalTargets()
        {
            var lateTarget = new Gate(Team.Player, GateDurability);
            var targets = new List<IDamageable> { player, gate };
            player.Damaged += (unit, _) => unit.Remove();
            player.Removed += unit =>
            {
                targets.Remove(unit);
                targets.Add(lateTarget);
            };
            var hitUnits = new List<Unit>();

            var count = AreaBlast.Apply(attack, Range, targets, hitUnits);

            Assert.AreEqual(2, count);
            Assert.IsTrue(player.IsRemoved);
            Assert.AreEqual(GateDurability - BlastDamage, gate.CurrentDurability);
            Assert.AreEqual(GateDurability, lateTarget.CurrentDurability);
            CollectionAssert.AreEqual(new[] { player }, hitUnits);
        }

        [Test]
        public void Apply_TargetsAndHitUnitsCanShareOneList()
        {
            var hitUnits = new List<Unit> { player, enemy };

            var count = AreaBlast.Apply(attack, Range, hitUnits, hitUnits);

            Assert.AreEqual(1, count);
            Assert.AreEqual(TestDefinitions.MaxHealth - BlastDamage, player.CurrentHealth);
            CollectionAssert.AreEqual(new[] { player }, hitUnits);
        }

        [Test]
        public void Apply_DamageListenersChangeSharedInputAndOutput_PublishesAllHitsAfterwards()
        {
            var nextPlayer = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var targetsAndHits = new List<Unit> { player, nextPlayer };
            var snapshot = new List<IDamageable> { gate };
            player.Damaged += (_, _) => targetsAndHits.Clear();
            nextPlayer.Damaged += (_, _) =>
            {
                targetsAndHits.Clear();
                targetsAndHits.Add(enemy);
            };

            var count = AreaBlast.Apply(attack, Range, targetsAndHits, targetsAndHits, snapshot);

            Assert.AreEqual(2, count);
            Assert.AreEqual(TestDefinitions.MaxHealth - BlastDamage, player.CurrentHealth);
            Assert.AreEqual(TestDefinitions.MaxHealth - BlastDamage, nextPlayer.CurrentHealth);
            Assert.AreEqual(GateDurability, gate.CurrentDurability);
            CollectionAssert.AreEqual(new[] { player, nextPlayer }, targetsAndHits);
            Assert.IsEmpty(snapshot);
        }

        [Test]
        public void Apply_DamageListenersThrow_DamagesRemainingTargetsAndRethrowsFirstException()
        {
            var firstException = new InvalidOperationException("플레이어 피해 이벤트");
            player.Damaged += (_, _) => throw firstException;
            gate.Damaged += (_, _) => throw new InvalidOperationException("거점 피해 이벤트");
            var nextPlayer = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var targets = new IDamageable[] { player, gate, player, nextPlayer };
            var hitUnits = new List<Unit>();
            var snapshot = new List<IDamageable>();

            var caught = Assert.Throws<InvalidOperationException>(
                () => AreaBlast.Apply(attack, Range, targets, hitUnits, snapshot));

            Assert.AreSame(firstException, caught);
            StringAssert.Contains(nameof(Unit.TakeDamage), caught.StackTrace);
            Assert.AreEqual(TestDefinitions.MaxHealth - BlastDamage, player.CurrentHealth);
            Assert.AreEqual(GateDurability - BlastDamage, gate.CurrentDurability);
            Assert.AreEqual(TestDefinitions.MaxHealth - BlastDamage, nextPlayer.CurrentHealth);
            CollectionAssert.AreEqual(new[] { nextPlayer }, hitUnits);
            Assert.IsEmpty(snapshot);
        }
    }
}
