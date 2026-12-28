using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>
    /// 방울 호령의 시전(#219): 누르면 시전이 시작되고, 시전 시간이 지난 Tick에 효과가 걸린다(#195).
    /// </summary>
    public class EmberHornCallWindUpTests
    {
        private const float WindUp = 1f;

        private UnitRegistry registry;
        private Unit emberUnit;
        private List<Hero> heroes;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            emberUnit = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            heroes = new List<Hero>();
        }

        private EmberKit Kit(float windUp = WindUp)
        {
            var kit = new EmberKit(registry, emberUnit, TestDefinitions.Rifle(),
                TestDefinitions.EmberKit(hornCallWindUp: windUp), () => heroes);
            heroes.Add(kit.Hero);
            return kit;
        }

        private Hero Ally(Vector3 position)
        {
            var unit = registry.Create(TestDefinitions.Player(), Team.Player, position);
            var gauge = new UltimateGauge(registry, unit, 1);
            var hero = new Hero(unit, new Attack(unit, TestDefinitions.Rifle()), gauge,
                new AbilitySet(unit, gauge, null, null, null, 0f));
            heroes.Add(hero);
            return hero;
        }

        private static void AssertBuffed(Hero hero)
        {
            Assert.AreEqual(TestDefinitions.HornCallMoveSpeedMultiplier, hero.MoveSpeedMultiplier);
            Assert.AreEqual(TestDefinitions.HornCallReloadSpeedMultiplier, hero.Attack.ReloadSpeedMultiplier);
        }

        private static void AssertNotBuffed(Hero hero)
        {
            Assert.AreEqual(1f, hero.MoveSpeedMultiplier);
            Assert.AreEqual(1f, hero.Attack.ReloadSpeedMultiplier);
        }

        [Test]
        public void Definition_WindUpDefaultsToZero_AndRejectsInvalid()
        {
            var ability = new AbilityDefinition(1f, 1f);
            Assert.AreEqual(0f, new EmberKitDefinition(1, 0f, ability, 1f, 0f, 0f, 0f, 0, ability, 1f, 1f, false,
                ability, 1f, 1f, 0f).HornCallWindUp);
            foreach (var bad in new[] { -0.1f, float.NaN, float.PositiveInfinity })
            {
                Assert.Throws<System.ArgumentOutOfRangeException>(() => TestDefinitions.EmberKit(hornCallWindUp: bad),
                    "hornCallWindUp " + bad);
            }
        }

        // 놓은 Kit의 호령은 판의 시간으로 끝난다(#295). 다시 이 Kit을 흘리면 두 곳에서 세지 않는다. 시전 중이면 버린다.
        [Test]
        public void HandOver_CountsOnce_WithRegistryOrKit_AndDropsCasting()
        {
            var kit = Kit();
            var ally = Ally(Vector3.UnitX);
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            kit.HandOverHornCall();
            Assert.IsFalse(kit.IsHornCallCasting);

            kit = Kit(0f);
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            var quarter = TestDefinitions.HornCallDuration * 0.25f;
            kit.HandOverHornCall();
            kit.HandOverHornCall();
            registry.Tick(quarter);
            Assert.AreEqual(quarter * 3f, kit.HornCallRemaining, 1e-4f);

            kit.Tick(quarter);
            registry.Tick(quarter);
            Assert.AreEqual(quarter * 2f, kit.HornCallRemaining, 1e-4f);
            AssertBuffed(ally);

            kit.HandOverHornCall();
            registry.Tick(quarter * 2.1f);
            Assert.IsFalse(kit.IsHornCallActive);
            AssertNotBuffed(ally);
        }

        [Test]
        public void WindUpZero_AppliesOnPress()
        {
            var kit = Kit(0f);

            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));

            Assert.IsFalse(kit.IsHornCallCasting);
            Assert.IsTrue(kit.IsHornCallActive);
            AssertBuffed(kit.Hero);
        }

        [Test]
        public void Press_StartsCasting_WithoutBuff()
        {
            var kit = Kit();

            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            kit.Tick(WindUp * 0.5f);

            Assert.IsTrue(kit.IsHornCallCasting);
            Assert.IsFalse(kit.IsHornCallActive);
            Assert.AreEqual(0, kit.HornCallTargets.Count);
            AssertNotBuffed(kit.Hero);

            // 스킬(재사용 대기, 공용 간격)은 누른 순간부터 쓰였다.
            Assert.IsTrue(kit.Hero.Abilities.Get(AbilitySlot.Skill2).IsActive);
            Assert.IsFalse(kit.Hero.Abilities.CanUse(AbilitySlot.Skill2));
        }

        [Test]
        public void AtWindUp_AppliesOnce()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));

            kit.Tick(WindUp - 0.01f);
            Assert.IsTrue(kit.IsHornCallCasting);
            AssertNotBuffed(kit.Hero);

            kit.Tick(0.01f);
            Assert.IsFalse(kit.IsHornCallCasting);
            Assert.IsTrue(kit.IsHornCallActive);
            Assert.AreEqual(TestDefinitions.HornCallDuration, kit.HornCallRemaining);
            CollectionAssert.AreEquivalent(new[] { kit.Hero, ally }, kit.HornCallTargets);

            // 시간이 더 지나도 배율이 두 번 곱해지지 않는다.
            kit.Tick(WindUp);
            AssertBuffed(kit.Hero);
            AssertBuffed(ally);
            Assert.AreEqual(1, kit.HornCallApplyCount);
        }

        [Test]
        public void TargetsChosenByPositionAtWindUp()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(TestDefinitions.HornCallRadius + 5f, 0, 0));
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));

            ally.Unit.Position = new Vector3(TestDefinitions.HornCallRadius - 1f, 0, 0);
            kit.Tick(WindUp);

            CollectionAssert.Contains(kit.HornCallTargets, ally);
            AssertBuffed(ally);
        }

        [Test]
        public void Buff_LastsFullDurationFromApplication_CooldownStillFromPress()
        {
            var kit = Kit();
            var hornCall = kit.Hero.Abilities.Get(AbilitySlot.Skill2);
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            kit.Tick(WindUp);
            Assert.AreEqual(TestDefinitions.HornCallDuration, kit.HornCallRemaining);

            // 누른 뒤 6초: 스킬의 지속은 끝나 재사용 대기를 세기 시작하지만 효과는 건 뒤 6초까지 간다.
            kit.Tick(TestDefinitions.HornCallDuration - WindUp);
            Assert.IsFalse(hornCall.IsActive);
            Assert.AreEqual(TestDefinitions.HornCallCooldown, hornCall.CooldownRemaining);
            Assert.IsTrue(kit.IsHornCallActive);
            AssertBuffed(kit.Hero);

            kit.Tick(WindUp - 0.01f);
            Assert.IsTrue(kit.IsHornCallActive);
            AssertBuffed(kit.Hero);

            kit.Tick(0.02f);
            Assert.IsFalse(kit.IsHornCallActive);
            Assert.AreEqual(0f, kit.HornCallRemaining);
            Assert.AreEqual(0, kit.HornCallTargets.Count);
            AssertNotBuffed(kit.Hero);

            // 재사용 대기는 누른 뒤 6초 + 14초에 끝난다(시전 시간과 상관없다).
            kit.Tick(TestDefinitions.HornCallCooldown - WindUp - 0.01f - 0.01f);
            Assert.IsFalse(kit.Hero.Abilities.CanUse(AbilitySlot.Skill2));
            kit.Tick(0.02f);
            Assert.IsTrue(kit.Hero.Abilities.CanUse(AbilitySlot.Skill2));
        }

        [Test]
        public void EmberDownedBeforeWindUp_CastDropped_NothingApplied()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            kit.Tick(0.3f);

            emberUnit.TakeDamage(new DamageInfo(emberUnit.CurrentHealth, DamageKind.NormalAttack));
            Assert.AreNotEqual(UnitLifeState.Alive, emberUnit.State);

            Assert.IsFalse(kit.IsHornCallCasting);
            kit.Tick(WindUp * 2f);
            Assert.IsFalse(kit.IsHornCallActive);
            Assert.AreEqual(0, kit.HornCallTargets.Count);
            AssertNotBuffed(ally);
            AssertNotBuffed(kit.Hero);
        }

        [Test]
        public void EmberRemovedBeforeWindUp_CastDropped()
        {
            var kit = Kit();
            var ally = Ally(new Vector3(5, 0, 0));
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));

            emberUnit.Remove();

            kit.Tick(WindUp * 2f);
            AssertNotBuffed(ally);
        }
    }
}
