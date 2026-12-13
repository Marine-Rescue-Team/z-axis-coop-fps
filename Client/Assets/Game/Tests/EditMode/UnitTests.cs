using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class UnitTests
    {
        private UnitRegistry registry;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
        }

        private static void Kill(Unit unit)
        {
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.NormalAttack));
        }

        [Test]
        public void NewUnit_IsAliveWithFullHealth()
        {
            var unit = registry.Create(TestDefinitions.Boss(), Team.Enemy, new Vector3(1, 2, 3));

            Assert.AreEqual(UnitLifeState.Alive, unit.State);
            Assert.AreEqual(TestDefinitions.MaxHealth, unit.MaxHealth);
            Assert.AreEqual(TestDefinitions.MaxHealth, unit.CurrentHealth);
            Assert.AreEqual(new Vector3(1, 2, 3), unit.Position);
            Assert.AreEqual(Team.Enemy, unit.Team);
            Assert.IsTrue(unit.CanBeDamaged);
            Assert.IsFalse(unit.IsRemoved);
        }

        [Test]
        public void TakeDamage_ReducesHealthAndRaisesDamaged()
        {
            var attacker = registry.Create(TestDefinitions.Mob(), Team.Enemy, Vector3.Zero);
            var unit = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var received = new List<DamageInfo>();
            unit.Damaged += (_, damage) => received.Add(damage);

            unit.TakeDamage(new DamageInfo(30, DamageKind.NormalAttack, attacker));

            Assert.AreEqual(70, unit.CurrentHealth);
            Assert.AreEqual(UnitLifeState.Alive, unit.State);
            Assert.AreEqual(1, received.Count);
            Assert.AreEqual(30, received[0].Amount);
            Assert.AreSame(attacker, received[0].Attacker);
        }

        [Test]
        public void TakeDamage_PassesDamageKindToDamaged()
        {
            var unit = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            var received = new List<DamageInfo>();
            unit.Damaged += (_, damage) => received.Add(damage);

            unit.TakeDamage(new DamageInfo(10, DamageKind.Skill));
            unit.TakeDamage(new DamageInfo(10, DamageKind.TerrainDevice));

            Assert.AreEqual(2, received.Count);
            Assert.AreEqual(DamageKind.Skill, received[0].Kind);
            Assert.AreEqual(DamageKind.TerrainDevice, received[1].Kind);
        }

        [Test]
        public void TakeDamage_ZeroOrNegative_DoesNothing()
        {
            var unit = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var damagedCount = 0;
            unit.Damaged += (_, _) => damagedCount++;

            unit.TakeDamage(new DamageInfo(0, DamageKind.NormalAttack));
            unit.TakeDamage(new DamageInfo(-50, DamageKind.NormalAttack));

            Assert.AreEqual(TestDefinitions.MaxHealth, unit.CurrentHealth);
            Assert.AreEqual(0, damagedCount);
        }

        [Test]
        public void HealthReachingZero_DownsUnitAndRecordsPosition()
        {
            var unit = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            unit.Position = new Vector3(5, 0, 7);
            var events = new List<string>();
            unit.Damaged += (_, _) => events.Add("Damaged");
            unit.Downed += _ => events.Add("Downed");

            unit.TakeDamage(new DamageInfo(TestDefinitions.MaxHealth + 999, DamageKind.NormalAttack));

            Assert.AreEqual(0, unit.CurrentHealth);
            Assert.AreEqual(UnitLifeState.Downed, unit.State);
            Assert.AreEqual(new Vector3(5, 0, 7), unit.DownedPosition);
            CollectionAssert.AreEqual(new[] { "Damaged", "Downed" }, events);
        }

        [Test]
        public void FatalDamage_DamagedHandlerSeesDownedUnit_AndExtraDamageIsIgnored()
        {
            var unit = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            unit.Position = new Vector3(5, 0, 7);
            var damagedCount = 0;
            var downedCount = 0;
            unit.Downed += _ => downedCount++;
            unit.Damaged += (_, _) =>
            {
                damagedCount++;
                Assert.AreEqual(0, unit.CurrentHealth);
                Assert.AreEqual(UnitLifeState.Downed, unit.State);
                Assert.IsFalse(unit.CanBeDamaged);
                Assert.AreEqual(new Vector3(5, 0, 7), unit.DownedPosition);
                Assert.AreEqual(0, registry.CountAlive(Team.Enemy));
                Assert.AreEqual(1, registry.CountDowned(Team.Enemy));
                Assert.AreEqual(0, downedCount);

                unit.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));
            };

            unit.TakeDamage(new DamageInfo(TestDefinitions.MaxHealth, DamageKind.NormalAttack));

            Assert.AreEqual(1, damagedCount);
            Assert.AreEqual(1, downedCount);
            Assert.AreEqual(UnitLifeState.Downed, unit.State);
        }

        [Test]
        public void FatalDamage_RemovedInDamagedHandler_EndsRemovedWithoutDownedEvent()
        {
            var unit = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            var events = new List<string>();
            unit.Damaged += (_, _) =>
            {
                events.Add("Damaged");
                unit.Remove();
            };
            unit.Downed += _ => events.Add("Downed");
            unit.Removed += _ => events.Add("Removed");
            registry.UnitDowned += _ => events.Add("RegistryDowned");
            registry.UnitRemoved += _ => events.Add("RegistryRemoved");

            unit.TakeDamage(new DamageInfo(TestDefinitions.MaxHealth, DamageKind.NormalAttack));

            // 제거된 유닛에는 Downed를 올리지 않는다. 상태 값은 쓰러짐으로 남는다.
            CollectionAssert.AreEqual(new[] { "Damaged", "RegistryRemoved", "Removed" }, events);
            Assert.IsTrue(unit.IsRemoved);
            Assert.AreEqual(UnitLifeState.Downed, unit.State);
            Assert.AreEqual(0, unit.CurrentHealth);
            Assert.IsFalse(registry.TryGet(unit.Id, out _));
            Assert.AreEqual(0, registry.CountDowned(Team.Enemy));
        }

        [Test]
        public void DownedUnit_TakesNoDamage()
        {
            var unit = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            Kill(unit);
            var eventCount = 0;
            unit.Damaged += (_, _) => eventCount++;
            unit.Downed += _ => eventCount++;

            unit.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));

            Assert.IsFalse(unit.CanBeDamaged);
            Assert.AreEqual(0, unit.CurrentHealth);
            Assert.AreEqual(UnitLifeState.Downed, unit.State);
            Assert.AreEqual(0, eventCount);
        }

        [Test]
        public void Revive_WhenDowned_RestoresAtGivenPositionAndHealth()
        {
            var unit = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            Kill(unit);
            var revivedCount = 0;
            unit.Revived += _ => revivedCount++;

            var revived = unit.Revive(new Vector3(9, 0, 9), 40);

            Assert.IsTrue(revived);
            Assert.AreEqual(UnitLifeState.Alive, unit.State);
            Assert.AreEqual(40, unit.CurrentHealth);
            Assert.AreEqual(new Vector3(9, 0, 9), unit.Position);
            Assert.IsTrue(unit.CanBeDamaged);
            Assert.AreEqual(1, revivedCount);
        }

        [Test]
        public void Revive_ClampsHealthBetweenOneAndMax()
        {
            var unit = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);

            Kill(unit);
            unit.Revive(Vector3.Zero, 0);
            Assert.AreEqual(1, unit.CurrentHealth);

            Kill(unit);
            unit.Revive(Vector3.Zero, TestDefinitions.MaxHealth + 500);
            Assert.AreEqual(TestDefinitions.MaxHealth, unit.CurrentHealth);
        }

        [Test]
        public void Revive_WhenAlive_DoesNothing()
        {
            var unit = registry.Create(TestDefinitions.Boss(), Team.Enemy, new Vector3(1, 0, 1));
            unit.TakeDamage(new DamageInfo(30, DamageKind.NormalAttack));
            var revivedCount = 0;
            unit.Revived += _ => revivedCount++;

            var revived = unit.Revive(new Vector3(9, 0, 9), 100);

            Assert.IsFalse(revived);
            Assert.AreEqual(70, unit.CurrentHealth);
            Assert.AreEqual(new Vector3(1, 0, 1), unit.Position);
            Assert.AreEqual(0, revivedCount);
        }

        [Test]
        public void Remove_RaisesRemovedOnce_AndBlocksDamageAndRevive()
        {
            var unit = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            Kill(unit);
            var removedCount = 0;
            unit.Removed += _ => removedCount++;

            unit.Remove();
            unit.Remove();

            Assert.IsTrue(unit.IsRemoved);
            Assert.AreEqual(1, removedCount);
            Assert.IsFalse(unit.CanBeDamaged);
            Assert.IsFalse(unit.Revive(Vector3.Zero, 100));
            Assert.AreEqual(UnitLifeState.Downed, unit.State);
        }

        [Test]
        public void Remove_AliveUnit_BlocksDamage()
        {
            var unit = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);

            unit.Remove();
            unit.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));

            Assert.IsTrue(unit.IsRemoved);
            Assert.IsFalse(unit.CanBeDamaged);
            Assert.AreEqual(TestDefinitions.MaxHealth, unit.CurrentHealth);
        }

        [Test]
        public void MobDefinition_IsRemovedImmediatelyWhenDowned()
        {
            var unit = registry.Create(TestDefinitions.Mob(), Team.Enemy, Vector3.Zero);
            var events = new List<string>();
            unit.Downed += _ => events.Add("Downed");
            unit.Removed += _ => events.Add("Removed");

            Kill(unit);

            Assert.IsTrue(unit.IsRemoved);
            CollectionAssert.AreEqual(new[] { "Downed", "Removed" }, events);
        }

        [Test]
        public void BossDefinition_StaysDownedUntilRevivedFromOutside()
        {
            var unit = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            Kill(unit);

            registry.Tick(1000f);

            Assert.IsFalse(unit.IsRemoved);
            Assert.AreEqual(UnitLifeState.Downed, unit.State);
        }

        // ---- 걸린 효과 (Unit.AddEffect) ----

        [Test]
        public void Effect_End_RunsEndOnce()
        {
            var unit = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var ends = 0;
            var effect = unit.AddEffect(() => ends++);
            Assert.IsTrue(effect.IsActive);
            Assert.AreEqual(unit, effect.Target);
            Assert.AreEqual(1, unit.EffectCount);

            effect.End();
            effect.End();

            Assert.AreEqual(1, ends);
            Assert.IsFalse(effect.IsActive);
            Assert.AreEqual(0, unit.EffectCount);
        }

        [Test]
        public void Effect_Downed_EndsAllBeforeDownedEvent_AndLaterEndDoesNothing()
        {
            var unit = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var other = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var events = new List<string>();
            var first = unit.AddEffect(() => events.Add("first"));
            var second = unit.AddEffect(() => events.Add("second"));
            var others = other.AddEffect(() => events.Add("other"));
            unit.Downed += _ => events.Add("Downed:" + unit.EffectCount);

            Kill(unit);

            CollectionAssert.AreEquivalent(new[] { "first", "second", "Downed:0" }, events);
            Assert.AreEqual("Downed:0", events[2]);
            Assert.IsFalse(first.IsActive);
            Assert.IsFalse(second.IsActive);
            Assert.IsTrue(others.IsActive);

            first.End();
            Assert.AreEqual(3, events.Count);

            // 부활해도 효과는 돌아오지 않는다.
            registry.Tick(TestDefinitions.PlayerReviveDelay);
            Assert.AreEqual(UnitLifeState.Alive, unit.State);
            Assert.AreEqual(0, unit.EffectCount);
            Assert.AreEqual(3, events.Count);
        }

        [Test]
        public void Effect_Removed_EndsAllBeforeRemovedEvent()
        {
            var unit = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var events = new List<string>();
            unit.AddEffect(() => events.Add("effect"));
            unit.Removed += _ => events.Add("Removed:" + unit.EffectCount);

            unit.Remove();

            CollectionAssert.AreEqual(new[] { "effect", "Removed:0" }, events);
        }

        [Test]
        public void Effect_EndCallingEndAgain_RunsOnce()
        {
            var unit = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var ends = 0;
            UnitEffect effect = null;
            effect = unit.AddEffect(() =>
            {
                ends++;
                effect.End();
            });

            Kill(unit);

            Assert.AreEqual(1, ends);
        }

        [Test]
        public void Effect_UndoThrows_OtherEffectsStillEnd_DownedAndRemovedStillRaised()
        {
            var unit = registry.Create(TestDefinitions.Mob(), Team.Enemy, Vector3.Zero);
            var events = new List<string>();
            unit.AddEffect(() => events.Add("first"));
            unit.AddEffect(() => throw new InvalidOperationException("undo"));
            unit.AddEffect(() => events.Add("third"));
            unit.Downed += _ => events.Add("Downed");
            unit.Removed += _ => events.Add("Removed");

            var thrown = Assert.Throws<InvalidOperationException>(() => Kill(unit));

            Assert.AreEqual("undo", thrown.Message);
            CollectionAssert.AreEqual(new[] { "third", "first", "Downed", "Removed" }, events);
            Assert.AreEqual(0, unit.EffectCount);
            Assert.IsTrue(unit.IsRemoved);
        }

        [Test]
        public void Effect_UndoThrows_RemoveStillRaisesRemoved()
        {
            var unit = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var removed = 0;
            unit.AddEffect(() => throw new InvalidOperationException("undo"));
            unit.Removed += _ => removed++;

            Assert.Throws<InvalidOperationException>(() => unit.Remove());

            Assert.IsTrue(unit.IsRemoved);
            Assert.AreEqual(1, removed);
            Assert.AreEqual(0, unit.EffectCount);
        }

        [Test]
        public void Effect_AddToDownedOrRemovedUnit_Throws()
        {
            var downed = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var removed = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            Kill(downed);
            removed.Remove();

            Assert.Throws<InvalidOperationException>(() => downed.AddEffect(() => { }));
            Assert.Throws<InvalidOperationException>(() => removed.AddEffect(() => { }));
            Assert.Throws<ArgumentNullException>(() => registry
                .Create(TestDefinitions.Player(), Team.Player, Vector3.Zero).AddEffect(null));
        }
    }
}
