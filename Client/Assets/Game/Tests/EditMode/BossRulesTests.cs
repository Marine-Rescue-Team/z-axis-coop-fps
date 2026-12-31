using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>
    /// 보스 공통 규칙 가운데 유닛 정의 값으로 내는 것(#198): 기절 면역, 엠버의 돌진에 밀리지 않음,
    /// 멈추는 거리에서 서기(RangedHarasserSettings.StopsToAttack이 false).
    /// </summary>
    public class BossRulesTests
    {
        private UnitRegistry registry;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
        }

        private static UnitDefinition BossDefinition()
        {
            return new UnitDefinition(6000, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f, immuneToStun: true,
                immuneToPush: true);
        }

        // ---- 기절 면역 ----

        [Test]
        public void Stun_ImmuneUnit_IsNotStunned()
        {
            var boss = registry.Create(BossDefinition(), Team.Enemy, Vector3.Zero);

            Assert.IsFalse(boss.Stun(2f));
            Assert.IsFalse(boss.IsStunned);
            Assert.AreEqual(0f, boss.StunRemaining);
        }

        [Test]
        public void Stun_DefaultDefinition_IsNotImmune()
        {
            var definition = TestDefinitions.Boss();
            Assert.IsFalse(definition.ImmuneToStun);
            Assert.IsFalse(definition.ImmuneToPush);

            var unit = registry.Create(definition, Team.Enemy, Vector3.Zero);
            Assert.IsTrue(unit.Stun(2f));
        }

        // ---- 돌진에 밀리지 않음 ----

        private EmberKit Kit(Unit ember, List<(Unit, Vector3)> pushes)
        {
            var kit = new EmberKit(registry, ember, TestDefinitions.Rifle(), TestDefinitions.EmberKit(),
                () => new List<Hero>());
            kit.ChargePushed += (target, displacement) => pushes.Add((target, displacement));
            return kit;
        }

        [Test]
        public void Charge_TouchesBoss_DamagesOnceButDoesNotCarryOrPush()
        {
            var ember = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            var pushes = new List<(Unit, Vector3)>();
            var kit = Kit(ember, pushes);
            var boss = registry.Create(BossDefinition(), Team.Enemy, new Vector3(0, 0, 1));
            var mob = registry.Create(TestDefinitions.Boss(), Team.Enemy, new Vector3(0.5f, 0, 1));

            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);

            Assert.AreEqual(boss.MaxHealth - TestDefinitions.ChargeDamage, boss.CurrentHealth);
            Assert.IsFalse(boss.IsHeld);
            CollectionAssert.DoesNotContain(kit.Carried, boss);
            CollectionAssert.Contains(kit.Carried, mob);

            // 돌진 내내 다시 닿아도 피해는 한 번이고, 다른 적이 끌려와 닿아도 끌려가지 않는다.
            boss.Position = new Vector3(0, 0, 1.5f);
            Assert.IsFalse(kit.TryCarry(boss));
            kit.Tick(0.05f);
            Assert.AreEqual(boss.MaxHealth - TestDefinitions.ChargeDamage, boss.CurrentHealth);

            kit.Tick(TestDefinitions.ChargeDuration);
            kit.FinishCarry();

            Assert.IsFalse(boss.IsHeld);
            Assert.That(pushes.ConvertAll(p => p.Item1), Is.EqualTo(new[] { mob }));
        }

        // ---- 멈추는 거리에서 선다 ----

        private RangedHarasserBrain HoldingBrain(Unit owner, Attack attack)
        {
            // 장난감 병정과 같은 멈추는 거리 6m, 범위 0, 다가가면서도 쏨.
            return new RangedHarasserBrain(owner, attack,
                new RangedHarasserSettings(6f, 0f, 0.8f, 1f, 0f, 0f, stopsToAttack: false));
        }

        [TestCase(10f, RangedHarasserState.Approach)]
        [TestCase(6f, RangedHarasserState.Hold)]
        [TestCase(5f, RangedHarasserState.Hold)]
        [TestCase(1f, RangedHarasserState.Hold)]
        public void Brain_Boss_ApproachesUntilStopDistanceThenHoldsWithoutRetreat(float distance,
            RangedHarasserState expected)
        {
            var owner = registry.Create(BossDefinition(), Team.Enemy, Vector3.Zero);
            var brain = HoldingBrain(owner, new Attack(owner, new AttackDefinition(45, 1.2f, 15f, 6, 2.5f)));

            var (direction, state) = brain.Tick(0.1f, new Vector3(0, 0, distance), true);

            Assert.AreEqual(expected, state);
            Assert.AreEqual(expected == RangedHarasserState.Approach ? Vector3.UnitZ : Vector3.Zero, direction);
        }

        [Test]
        public void Brain_Boss_HiddenThenRevealedInsideStopDistance_Holds()
        {
            var owner = registry.Create(BossDefinition(), Team.Enemy, Vector3.Zero);
            var brain = HoldingBrain(owner, new Attack(owner, new AttackDefinition(45, 1.2f, 15f, 6, 2.5f)));
            var target = new Vector3(0, 0, 4);

            Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(0.5f, target, false).State);
            Assert.AreEqual(RangedHarasserState.Hold, brain.Tick(0.1f, target, true).State);
        }

        [Test]
        public void Brain_Boss_TargetHidesWhileEnteringStopDistance_HoldsUntilHiddenDelay()
        {
            var owner = registry.Create(BossDefinition(), Team.Enemy, Vector3.Zero);
            var brain = HoldingBrain(owner, new Attack(owner, new AttackDefinition(45, 1.2f, 15f, 6, 2.5f)));

            Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(0.1f, new Vector3(0, 0, 7), true).State);
            Assert.AreEqual(RangedHarasserState.Hold, brain.Tick(0.1f, new Vector3(0, 0, 5), false).State);
            Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(0.3f, new Vector3(0, 0, 5), false).State);
        }

        // ---- 탄창이 비면 바로 재장전 ----

        [Test]
        public void Brain_LastRoundFired_StartsReloadAtOnce_EvenIfTargetThenHides()
        {
            var owner = registry.Create(BossDefinition(), Team.Enemy, Vector3.Zero);
            var attack = new Attack(owner, new AttackDefinition(45, 1.2f, 15f, 6, 2.5f));
            var brain = HoldingBrain(owner, attack);
            var target = new Vector3(0, 0, 5);
            var shots = 0;
            brain.Thrown += (_, _, _) => shots++;

            brain.Tick(0.1f, target, true);
            for (var i = 1; i < 6; i++)
            {
                brain.Tick(1.2f, target, true);
            }

            Assert.AreEqual(6, shots);
            Assert.AreEqual(0, attack.Ammo);
            Assert.IsTrue(attack.IsReloading, "마지막 발을 쏜 그 스텝에 재장전을 시작한다");

            // 쏜 뒤 대상이 가려져도(쏘려 하지 않아도) 재장전은 2.5초에 끝난다.
            brain.Tick(2.5f, target, false);
            Assert.IsFalse(attack.IsReloading);
            Assert.AreEqual(6, attack.Ammo);
        }

        [Test]
        public void Brain_AttackWithoutMagazine_NeverReloads()
        {
            // 키다리·트리 맨처럼 탄창이 없는 공격은 쏜 뒤에도 재장전하지 않고 간격마다 쏜다.
            var owner = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            var attack = new Attack(owner, new AttackDefinition(15, 2.5f, 16f, 0, 0f));
            var brain = new RangedHarasserBrain(owner, attack, new RangedHarasserSettings(12f, 1.5f, 0.8f, 2f, 1.5f, 0.2f));
            var shots = 0;
            brain.Thrown += (_, _, _) => shots++;

            brain.Tick(0.1f, new Vector3(0, 0, 12), true);
            Assert.AreEqual(1, shots);
            Assert.IsFalse(attack.IsReloading);
            brain.Tick(2.5f, new Vector3(0, 0, 12), true);
            Assert.AreEqual(2, shots);
        }

        [Test]
        public void Brain_BossShootsWhileApproaching_LankyOnlyWhileStanding()
        {
            var target = new Vector3(0, 0, 10);
            foreach (var stops in new[] { false, true })
            {
                var owner = registry.Create(BossDefinition(), Team.Enemy, Vector3.Zero);
                var brain = new RangedHarasserBrain(owner, new Attack(owner, new AttackDefinition(45, 1.2f, 15f, 6, 2.5f)),
                    new RangedHarasserSettings(6f, 0f, 0.8f, 1f, 0f, 0f, stopsToAttack: stops));
                var shots = 0;
                brain.Thrown += (_, _, _) => shots++;

                Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(0.1f, target, true).State);
                Assert.AreEqual(stops ? 0 : 1, shots);
            }
        }
    }
}
