using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>뿔 들이받기(스킬 1).</summary>
    public class EmberChargeTests
    {
        private UnitRegistry registry;
        private Unit emberUnit;
        private List<Hero> heroes;
        private List<(Unit target, Vector3 displacement)> pushes;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            emberUnit = registry.Create(TestDefinitions.Player(), Team.Player, Vector3.Zero);
            heroes = new List<Hero>();
            pushes = new List<(Unit, Vector3)>();
        }

        private EmberKit Kit(float sharedGap = TestDefinitions.EmberSharedGap,
            int chargeDamage = TestDefinitions.ChargeDamage, float crateHitPause = TestDefinitions.ChargeCrateHitPause)
        {
            var kit = new EmberKit(registry, emberUnit, TestDefinitions.Rifle(),
                TestDefinitions.EmberKit(sharedGap, chargeDamage: chargeDamage, chargeCrateHitPause: crateHitPause),
                () => heroes);
            heroes.Add(kit.Hero);
            kit.ChargePushed += (target, displacement) => pushes.Add((target, displacement));
            return kit;
        }

        [Test]
        public void TryCharge_WhereCannotStand_IsNotUsed_KeepsCooldownAndDirection()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitX));
            EndCharge(kit);
            kit.Tick(TestDefinitions.ChargeCooldown + TestDefinitions.EmberSharedGap);
            Assert.AreEqual(0f, ChargeCooldownRemaining(kit));

            kit.CanStand = () => false;
            Assert.IsFalse(kit.TryCharge(Vector3.UnitZ));

            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(0f, ChargeCooldownRemaining(kit));
            Assert.IsTrue(kit.Hero.Abilities.CanUse(AbilitySlot.Skill2));
            Assert.IsTrue(kit.CanCrouch);

            // 일어설 수 있게 되면 쓰인다. 막혔던 시도의 방향은 남지 않는다.
            kit.CanStand = () => true;
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill1));
            AssertVector(Vector3.UnitX, kit.ChargeDirection);
        }

        // 가짜 산타의 썰매(#356)에 부딪히면 돌진이 멈추고, 풀릴 때까지 스킬을 쓰지 못한다.
        [Test]
        public void Stunned_StopsCharge_WithoutPushing_AndCannotUseUntilOver()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0, 0, 1));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);
            Assert.IsTrue(enemy.IsHeld);
            emberUnit.Stun(1f);
            kit.Tick(0.05f);
            Assert.IsFalse(kit.IsCharging);
            Assert.IsFalse(enemy.IsHeld);
            Assert.IsEmpty(pushes);

            kit.Tick(TestDefinitions.ChargeCooldown + TestDefinitions.EmberSharedGap);
            Assert.IsFalse(kit.TryCharge(Vector3.UnitZ));
            registry.Tick(1f);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
        }

        // 기절한 프레임에 돌진의 끝이 먼저 처리돼도 밀지 않는다.
        [Test]
        public void Stunned_ThenChargeEndsBeforeTick_DoesNotPush()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0, 0, 1));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.05f);
            Assert.IsTrue(enemy.IsHeld);
            emberUnit.Stun(1f);
            Assert.IsTrue(kit.TryStopAtWall(-Vector3.UnitZ));
            kit.FinishCarry();
            Assert.IsFalse(enemy.IsHeld);
            Assert.IsEmpty(pushes);
        }

        [Test]
        public void CanCrouch_FalseWhileCharging_TrueAgainAfter()
        {
            var kit = Kit();
            Assert.IsTrue(kit.CanCrouch);

            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            Assert.IsFalse(kit.CanCrouch);
            kit.Tick(0.1f);
            Assert.IsFalse(kit.CanCrouch);

            // 지속이 끝난 Tick에는 마지막 돌진 이동이 남아 있어 아직 서 있고(CanJump와 같다), 다음 Tick부터 앉을 수 있다.
            EndCharge(kit);
            Assert.IsFalse(kit.CanCrouch);
            kit.Tick(0.01f);
            Assert.IsTrue(kit.CanCrouch);
        }

        private Unit Enemy(Vector3 position)
        {
            return registry.Create(TestDefinitions.Boss(), Team.Enemy, position);
        }

        private static void Kill(Unit unit)
        {
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.NormalAttack));
        }

        // 돌진을 끝까지 보내고 끌고 가던 적을 놓는다(바깥 계층이 하듯 FinishCarry). 밀어내기는 이때 올라온다(#127).
        private static void EndCharge(EmberKit kit)
        {
            kit.Tick(TestDefinitions.ChargeDuration);
            Assert.IsFalse(kit.IsCharging);
            kit.FinishCarry();
        }

        private static float ChargeCooldownRemaining(EmberKit kit)
        {
            return kit.Hero.Abilities.Get(AbilitySlot.Skill1).CooldownRemaining;
        }

        // 밀 변위의 기대값. 앞 forward, 오른쪽 right, 치우침 t(−1~1)로 최대 각도 공식을 따로 계산한다(#127).
        private static Vector3 ExpectedPush(Vector3 forward, Vector3 right, float t)
        {
            var radians = TestDefinitions.PushMaxAngle * Math.PI / 180.0;
            var direction = forward * (float)Math.Cos(radians) + right * (t * (float)Math.Sin(radians));
            return Vector3.Normalize(direction) * TestDefinitions.PushDistance;
        }

        private static void AssertVector(Vector3 expected, Vector3 actual)
        {
            Assert.AreEqual(expected.X, actual.X, 1e-5f, "X");
            Assert.AreEqual(expected.Y, actual.Y, 1e-5f, "Y");
            Assert.AreEqual(expected.Z, actual.Z, 1e-5f, "Z");
        }

        // ---- 쓰기 ----

        [Test]
        public void TryCharge_FixesNormalizedHorizontalDirection()
        {
            var kit = Kit();
            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(1f, kit.EffectiveMoveSpeedMultiplier);

            Assert.IsTrue(kit.TryCharge(new Vector3(3, 5, 4)));

            Assert.IsTrue(kit.IsCharging);
            AssertVector(new Vector3(0.6f, 0f, 0.8f), kit.ChargeDirection);
            Assert.AreEqual(0f, kit.EffectiveMoveSpeedMultiplier);
            Assert.AreEqual(TestDefinitions.ChargeCooldown, ChargeCooldownRemaining(kit));

            // 돌진 중에 다른 방향으로 다시 써도 바뀌지 않는다.
            Assert.IsFalse(kit.TryCharge(new Vector3(-1, 0, 0)));
            AssertVector(new Vector3(0.6f, 0f, 0.8f), kit.ChargeDirection);
        }

        [Test]
        public void TryCharge_ZeroVerticalOrNaNDirection_IsRejectedWithoutCooldown()
        {
            var kit = Kit();

            Assert.IsFalse(kit.TryCharge(Vector3.Zero));
            Assert.IsFalse(kit.TryCharge(new Vector3(0, 5, 0)));
            Assert.IsFalse(kit.TryCharge(new Vector3(float.NaN, 0, 1)));
            Assert.IsFalse(kit.TryCharge(new Vector3(float.PositiveInfinity, 0, 0)));

            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(0f, ChargeCooldownRemaining(kit));
            Assert.IsTrue(kit.TryCharge(new Vector3(1, 0, 0)));
        }

        [Test]
        public void TryCharge_EndsAfterDuration_ReadyExactlyCooldownAfterEnd()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            // 돌진하는 동안(0.4초)은 재사용 대기가 흐르지 않는다.
            kit.Tick(0.25f);
            Assert.IsTrue(kit.IsCharging);
            Assert.AreEqual(TestDefinitions.ChargeCooldown, ChargeCooldownRemaining(kit));

            kit.Tick(TestDefinitions.ChargeDuration - 0.25f);
            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(1f, kit.EffectiveMoveSpeedMultiplier);
            Assert.AreEqual(TestDefinitions.ChargeCooldown, ChargeCooldownRemaining(kit));

            // 끝난 순간부터 8초. 쓴 순간부터 셌다면 7.6초에 쓸 수 있었다.
            kit.Tick(7.75f);
            Assert.IsFalse(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.25f);
            Assert.AreEqual(0f, ChargeCooldownRemaining(kit));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
        }

        [Test]
        public void TryCharge_DurationEndsMidTick_LeftoverDoesNotCountTowardCooldown()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            // 0.4초짜리 돌진에 1초를 흘려도 끝난 순간 재사용 대기는 전체다.
            kit.Tick(1f);
            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(TestDefinitions.ChargeCooldown, ChargeCooldownRemaining(kit));
        }

        [Test]
        public void TryCharge_Rejected_KeepsLastDirection_DirectTryUseUsesIt()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitX));
            kit.Tick(TestDefinitions.ChargeDuration);

            Assert.IsFalse(kit.TryCharge(Vector3.UnitZ));
            AssertVector(Vector3.UnitX, kit.ChargeDirection);

            kit.Tick(TestDefinitions.ChargeCooldown);
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill1));
            AssertVector(Vector3.UnitX, kit.ChargeDirection);
        }

        [Test]
        public void SharedGap_BlocksChargeRightAfterHornCall()
        {
            var kit = Kit(sharedGap: 0.5f);
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));

            Assert.IsFalse(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.5f);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
        }

        [Test]
        public void EmberDowned_CannotCharge()
        {
            var kit = Kit();
            Kill(emberUnit);

            Assert.IsFalse(kit.TryCharge(Vector3.UnitZ));
            Assert.AreEqual(0f, ChargeCooldownRemaining(kit));
        }

        // ---- 돌진 이동량 ----

        [TestCase(1f / 30f)]
        [TestCase(1f / 60f)]
        [TestCase(1f / 144f)]
        [TestCase(0.007f)]
        [TestCase(0.15f)]
        public void ChargeStep_SumsToSpeedTimesDurationAtAnyFrameRate(float frameTime)
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(new Vector3(1, 0, 1)));

            var total = Vector3.Zero;
            for (var i = 0; i < 10000 && kit.IsCharging; i++)
            {
                kit.Tick(frameTime);
                total += kit.ChargeStep;
            }

            Assert.IsFalse(kit.IsCharging);
            var expected = TestDefinitions.ChargeSpeed * TestDefinitions.ChargeDuration;
            Assert.AreEqual(expected, total.Length(), 1e-4f);
            AssertVector(kit.ChargeDirection * expected, total);

            // 끝난 뒤에는 움직이지 않는다.
            kit.Tick(frameTime);
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);
        }

        [Test]
        public void ChargeStep_ZeroWhenNotChargingOrInvalidTick()
        {
            var kit = Kit();
            kit.Tick(0.1f);
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);

            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);
            AssertVector(new Vector3(0, 0, TestDefinitions.ChargeSpeed * 0.1f), kit.ChargeStep);

            kit.Tick(float.NaN);
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);
        }

        [Test]
        public void ChargeStep_ZeroWhenDownedBeforeTick()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            Kill(emberUnit);

            kit.Tick(0.1f);

            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);
        }

        [Test]
        public void ChargeStep_ZeroWhenCancelledDuringTick()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(1, 0, 0));
            enemy.Damaged += (_, _) => Kill(emberUnit);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.1f);

            // 닿은 적의 피해를 듣는 쪽이 엠버를 쓰러뜨렸다. 끌고 가지도 밀지도 않는다.
            Assert.AreEqual(0, kit.Carried.Count);
            Assert.IsFalse(enemy.IsHeld);
            Assert.AreEqual(0, pushes.Count);
            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);
        }

        // ---- 판정과 밀어내기 ----
        // 닿은 적은 돌진 동안 끌려가고(Carried), 돌진이 끝나야 밀린다(ChargePushed, #127).

        [Test]
        public void Charge_PushesAliveEnemiesInRadiusOnly()
        {
            var kit = Kit();
            var near = Enemy(new Vector3(1, 0, 0));
            var edge = Enemy(new Vector3(0, 0, TestDefinitions.ChargeHitRadius));
            var far = Enemy(new Vector3(3, 0, 0));
            var downed = Enemy(new Vector3(0.5f, 0, 0));
            var removed = Enemy(new Vector3(0.5f, 0, 0));
            var ally = registry.Create(TestDefinitions.Player(), Team.Player, new Vector3(1, 0, 0));
            Kill(downed);
            removed.Remove();

            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);
            CollectionAssert.AreEqual(new[] { near, edge }, kit.Carried);
            Assert.AreEqual(0, pushes.Count, "끝나기 전에는 밀지 않는다");
            EndCharge(kit);

            // 옆(+X, 중심선에서 1m)에서 닿은 대상은 돌진 방향(+Z)에서 +X 쪽으로 기운 대각선으로, 중심선 위의 대상은 앞으로 밀린다.
            Assert.AreEqual(2, pushes.Count);
            Assert.AreEqual(near, pushes[0].target);
            AssertVector(ExpectedPush(Vector3.UnitZ, Vector3.UnitX, 1f / TestDefinitions.ChargeHitRadius),
                pushes[0].displacement);
            Assert.AreEqual(edge, pushes[1].target);
            AssertVector(new Vector3(0, 0, TestDefinitions.PushDistance), pushes[1].displacement);
            Assert.AreNotEqual(far, pushes[0].target);
            Assert.AreNotEqual(ally, pushes[0].target);
        }

        [Test]
        public void Charge_PushesEachTargetOncePerCharge_NewTargetsAlsoCount()
        {
            var kit = Kit();
            var near = Enemy(new Vector3(1, 0, 0));
            var later = Enemy(new Vector3(0, 0, 10));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            var damaged = new List<Unit>();
            registry.UnitDamaged += (unit, _) => damaged.Add(unit);

            kit.Tick(0.1f);
            kit.Tick(0.1f);
            CollectionAssert.AreEqual(new[] { near }, damaged);

            // 돌진해서 다가간 것처럼 엠버를 옮긴다.
            emberUnit.Position = new Vector3(0, 0, 9);
            kit.Tick(0.1f);
            CollectionAssert.AreEqual(new[] { near, later }, damaged);
            CollectionAssert.AreEqual(new[] { near, later }, kit.Carried);

            // 끝나면 한 번씩 밀고, 다음 돌진에서는 다시 닿을 수 있다.
            kit.Tick(TestDefinitions.ChargeDuration);
            kit.Tick(TestDefinitions.ChargeCooldown);
            CollectionAssert.AreEqual(new[] { near, later }, pushes.ConvertAll(p => p.target));
            emberUnit.Position = Vector3.Zero;
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);
            CollectionAssert.AreEqual(new[] { near, later, near }, damaged);
            CollectionAssert.AreEqual(new[] { near }, kit.Carried);
        }

        [Test]
        public void Charge_PushesForwardLeaningToTheSideItWasOn_BehindStartIsNotTouched()
        {
            var kit = Kit();
            var front = Enemy(new Vector3(1, 0, 0));
            var behind = Enemy(new Vector3(-1, 0, 0));
            var left = Enemy(new Vector3(0, 0, 1));
            var right = Enemy(new Vector3(0.5f, 0, -1));
            Assert.IsTrue(kit.TryCharge(new Vector3(2, 0, 0)));

            kit.Tick(0.1f);
            EndCharge(kit);

            // 돌진 방향 +X의 오른쪽은 -Z. 중심선 위(앞)는 +X로, 왼쪽(+Z)·오른쪽(-Z)은 그쪽 앞 대각선으로 밀린다.
            // 돌진 시작점보다 뒤(-X)의 적은 닿지 않는다(임시 규칙): 피해도 밀어내기도 없다.
            Assert.AreEqual(3, pushes.Count);
            CollectionAssert.AreEquivalent(new[] { front, left, right }, pushes.ConvertAll(p => p.target));
            Assert.AreEqual(TestDefinitions.MaxHealth, behind.CurrentHealth);
            var pushRight = -Vector3.UnitZ;
            var sideT = 1f / TestDefinitions.ChargeHitRadius;
            foreach (var push in pushes)
            {
                var t = push.target == left ? -sideT : push.target == right ? sideT : 0f;
                AssertVector(ExpectedPush(Vector3.UnitX, pushRight, t), push.displacement);
                Assert.AreEqual(TestDefinitions.PushDistance, push.displacement.Length(), 1e-5f);
            }
        }

        [Test]
        public void Charge_OverlappingTarget_PushedAlongChargeDirection()
        {
            var kit = Kit();
            Enemy(new Vector3(0, 1, 0));
            Assert.IsTrue(kit.TryCharge(new Vector3(0, 0, -2)));

            kit.Tick(0.1f);
            EndCharge(kit);

            Assert.AreEqual(1, pushes.Count);
            AssertVector(new Vector3(0, 0, -TestDefinitions.PushDistance), pushes[0].displacement);
        }

        [Test]
        public void NotCharging_DoesNotPush()
        {
            var kit = Kit();
            Enemy(new Vector3(1, 0, 0));

            kit.Tick(0.1f);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(float.NaN);
            kit.Tick(0f);

            Assert.AreEqual(0, pushes.Count);
            Assert.AreEqual(0, kit.Carried.Count);
        }

        [Test]
        public void ZeroDamage_KeepsHealth()
        {
            var kit = Kit(chargeDamage: 0);
            var enemy = Enemy(new Vector3(1, 0, 0));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.1f);

            CollectionAssert.AreEqual(new[] { enemy }, kit.Carried);
            Assert.AreEqual(TestDefinitions.MaxHealth, enemy.CurrentHealth);
        }

        [Test]
        public void PositiveDamage_IsSkillDamageAndDoesNotChargeGauge()
        {
            var kit = Kit(chargeDamage: 20);
            var enemy = Enemy(new Vector3(1, 0, 0));
            var kinds = new List<DamageKind>();
            registry.UnitDamaged += (_, damage) =>
            {
                kinds.Add(damage.Kind);
                Assert.AreEqual(emberUnit, damage.Attacker);
            };
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.1f);

            Assert.AreEqual(TestDefinitions.MaxHealth - 20, enemy.CurrentHealth);
            CollectionAssert.AreEqual(new[] { DamageKind.Skill }, kinds);
            Assert.AreEqual(0, kit.Hero.Gauge.Current);
        }

        [Test]
        public void EmberChargeDamage_DoesNotChargeGauge_RifleStillDoes()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(1, 0, 0));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.1f);

            Assert.AreEqual(TestDefinitions.MaxHealth - TestDefinitions.ChargeDamage, enemy.CurrentHealth);
            Assert.AreEqual(0, kit.Hero.Gauge.Current);

            // 같은 엠버의 소총 피해는 찬다(게이지가 살아 있음을 확인).
            Assert.AreEqual(AttackHitResult.Applied, kit.Hero.Attack.ApplyHit(enemy, 1f));
            Assert.AreEqual(TestDefinitions.RifleDamage, kit.Hero.Gauge.Current);
        }

        [Test]
        public void InvincibleEnemy_IsPushedButTakesNoDamage()
        {
            var kit = Kit(chargeDamage: 20);
            var enemy = registry.Create(TestDefinitions.InvinciblePlayer(), Team.Enemy, new Vector3(1, 0, 0));
            Kill(enemy);
            Assert.IsTrue(registry.Revive(enemy));
            enemy.Position = new Vector3(1, 0, 0);
            Assert.IsTrue(enemy.IsInvincible);
            var health = enemy.CurrentHealth;
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.1f);
            CollectionAssert.AreEqual(new[] { enemy }, kit.Carried);
            EndCharge(kit);

            Assert.AreEqual(1, pushes.Count);
            Assert.AreEqual(health, enemy.CurrentHealth);
        }

        // ---- 파괴 가능한 물체 ----

        [Test]
        public void EmberKit_IsChargeWithItsBreaker()
        {
            var kit = Kit();
            ICharge charge = kit;

            Assert.IsNotNull(kit.Breaker);
            Assert.AreSame(kit.Breaker, charge.Breaker);
        }

        // 상자에 닿으면 부수고, 닿은 자리에서 잠깐(0.03초) 멈췄다가 이어 간다(#127). 멈춘 동안에도 돌진 시간은 흐른다.
        private const float Pause = TestDefinitions.ChargeCrateHitPause;

        // 돌진이 끝날 때까지 dt씩 흘려, 그동안의 돌진 이동 합과 흐른 시간을 돌려준다.
        private static (float distance, float time) RunCharge(EmberKit kit, float dt)
        {
            var distance = 0f;
            var time = 0f;
            for (var i = 0; i < 10000 && kit.IsCharging; i++)
            {
                kit.Tick(dt);
                distance += kit.ChargeStep.Length();
                time += dt;
            }

            return (distance, time);
        }

        [Test]
        public void Breaker_DuringCharge_BreaksCrate_PausesWhereItTouched_ThenContinues()
        {
            var kit = Kit();
            var crate = new Destructible(10000);
            var ended = 0;
            kit.Hero.Abilities.Get(AbilitySlot.Skill1).Ended += _ => ended++;
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);
            Assert.AreEqual(TestDefinitions.ChargeSpeed * 0.1f, kit.ChargeStep.Length(), 1e-5f);

            Assert.IsTrue(kit.Breaker.TryBreak(crate, 0.5f));

            // 체력과 상관없이 부서지고, 돌진은 끝나지 않는다. 이번 이동(2m)은 닿은 자리(0.5m)까지 가서 0.03초 멈춘 뒤
            // 이 Tick에 남은 시간(1.5m ÷ 20m/s − 0.03 = 0.045초)만큼 더 간다: 0.5 + 0.9 = 1.4m.
            Assert.IsTrue(crate.IsBroken);
            Assert.IsTrue(kit.IsCharging);
            Assert.AreEqual(0, ended);
            AssertVector(new Vector3(0, 0, 0.5f + TestDefinitions.ChargeSpeed * (0.075f - Pause)), kit.ChargeStep);
            Assert.AreEqual(0f, kit.EffectiveMoveSpeedMultiplier);
            Assert.IsFalse(kit.CanJump);

            // 남은 시간은 멈춤 없이 간다. 합은 속도 × (지속 − 멈춤), 돌진 시간은 그대로 0.4초.
            var moved = kit.ChargeStep.Length();
            var (rest, time) = RunCharge(kit, 0.05f);
            Assert.AreEqual(TestDefinitions.ChargeSpeed * (TestDefinitions.ChargeDuration - Pause), moved + rest, 1e-4f);
            Assert.AreEqual(TestDefinitions.ChargeDuration - 0.1f, time, 0.051f, "돌진 시간은 늘지 않는다(Tick 하나의 오차)");
            Assert.AreEqual(1, ended);

            // 재사용 대기는 상자에 닿은 때가 아니라 돌진이 끝난 그 순간부터 전체를 센다.
            Assert.AreEqual(TestDefinitions.ChargeCooldown, ChargeCooldownRemaining(kit), 0.051f);
        }

        // 한 Tick이 멈춤보다 짧으면 멈춤이 여러 Tick에 걸친다. 그동안 이동은 0이고 돌진 시간은 흐른다.
        [TestCase(0.01f)]
        [TestCase(1f / 60f)]
        [TestCase(0.004f)]
        public void Breaker_PauseSpansTicks_NoMoveWhilePaused_TotalTimeKept_DistanceShortenedByPause(float dt)
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(dt);
            var full = TestDefinitions.ChargeSpeed * dt;
            Assert.AreEqual(full, kit.ChargeStep.Length(), 1e-5f);

            // 이번 이동의 4분의 1 지점에서 닿는다. 닿은 뒤 이 Tick에 남은 시간(0.75 dt)은 멈춤(0.03)보다 짧다.
            Assert.IsTrue(kit.Breaker.TryBreak(new Destructible(50), full * 0.25f));
            Assert.AreEqual(full * 0.25f, kit.ChargeStep.Length(), 1e-5f);
            var distance = kit.ChargeStep.Length();
            var time = dt;

            // 남은 멈춤이 한 Tick보다 긴 동안은 전혀 움직이지 않는다.
            var pauseLeft = Pause - dt * 0.75f;
            var zeroTicks = 0;
            while (pauseLeft >= dt)
            {
                kit.Tick(dt);
                Assert.AreEqual(Vector3.Zero, kit.ChargeStep, "멈춤 중");
                Assert.IsTrue(kit.IsCharging);
                Assert.IsFalse(kit.CanJump);
                Assert.AreEqual(0f, kit.EffectiveMoveSpeedMultiplier);
                pauseLeft -= dt;
                time += dt;
                zeroTicks++;
            }

            Assert.Greater(zeroTicks, 0);
            var (rest, restTime) = RunCharge(kit, dt);
            distance += rest;
            time += restTime;

            Assert.AreEqual(TestDefinitions.ChargeSpeed * (TestDefinitions.ChargeDuration - Pause), distance, 1e-3f);
            Assert.AreEqual(TestDefinitions.ChargeDuration, time, dt + 1e-4f, "돌진 시간은 늘지 않는다");
        }

        [Test]
        public void Breaker_ZeroPause_PassesThrough_FullDistance()
        {
            var kit = Kit(crateHitPause: 0f);
            var crate = new Destructible(50);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);

            Assert.IsTrue(kit.Breaker.TryBreak(crate, 0.5f));

            // 멈춤이 0이면 이번 이동도 줄지 않는다(상자가 어디에 있든 끝까지 8m).
            Assert.IsTrue(crate.IsBroken);
            Assert.IsTrue(kit.IsCharging);
            AssertVector(new Vector3(0, 0, TestDefinitions.ChargeSpeed * 0.1f), kit.ChargeStep);
            var (rest, _) = RunCharge(kit, 0.05f);
            Assert.AreEqual(TestDefinitions.ChargeSpeed * TestDefinitions.ChargeDuration, TestDefinitions.ChargeSpeed * 0.1f + rest,
                1e-4f);
        }

        [Test]
        public void Breaker_ManyCratesInSameSweep_BreaksAll_PausesOnceAtNearest()
        {
            var kit = Kit();
            var far = new Destructible(50);
            var touching = new Destructible(50);
            var middle = new Destructible(50);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);

            // 같은 살핌의 상자는 모두 부순다. 처음부터 겹친 상자(거리 0)도 같다. 멈춤은 가장 가까운 자리에서 한 번이다.
            Assert.IsTrue(kit.Breaker.TryBreak(far, 1.2f));
            Assert.IsTrue(kit.Breaker.TryBreak(touching, 0f));
            Assert.IsTrue(kit.Breaker.TryBreak(middle, 0.8f));

            Assert.IsTrue(far.IsBroken);
            Assert.IsTrue(touching.IsBroken);
            Assert.IsTrue(middle.IsBroken);
            Assert.IsTrue(kit.IsCharging);
            AssertVector(new Vector3(0, 0, TestDefinitions.ChargeSpeed * (0.1f - Pause)), kit.ChargeStep);
            var (rest, _) = RunCharge(kit, 0.05f);
            Assert.AreEqual(TestDefinitions.ChargeSpeed * (TestDefinitions.ChargeDuration - Pause),
                TestDefinitions.ChargeSpeed * (0.1f - Pause) + rest, 1e-4f);
        }

        [Test]
        public void Breaker_HitAgainWhilePaused_PauseRestarts_NotExtended()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.01f);
            Assert.IsTrue(kit.Breaker.TryBreak(new Destructible(50), 0f));
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);

            // 멈춤 0.03 중 0.01은 닿은 Tick에, 0.01은 이 Tick에 흘렀다(남은 0.01). 여기서 또 닿으면 0.03을 새로 센다(0.01 + 0.03이 아니다).
            kit.Tick(0.01f);
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);
            Assert.IsTrue(kit.Breaker.TryBreak(new Destructible(50), 0f));

            var (rest, time) = RunCharge(kit, 0.01f);
            Assert.AreEqual(TestDefinitions.ChargeSpeed * (TestDefinitions.ChargeDuration - 0.02f - Pause), rest, 1e-3f);
            Assert.AreEqual(TestDefinitions.ChargeDuration - 0.02f, time, 0.011f);
        }

        [Test]
        public void Breaker_CrateBeyondThisStep_FullStepKept_PauseStartsNextTick()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);

            Assert.IsTrue(kit.Breaker.TryBreak(new Destructible(50), 5f));

            Assert.IsTrue(kit.IsCharging);
            AssertVector(new Vector3(0, 0, TestDefinitions.ChargeSpeed * 0.1f), kit.ChargeStep);
            kit.Tick(0.1f);
            AssertVector(new Vector3(0, 0, TestDefinitions.ChargeSpeed * (0.1f - Pause)), kit.ChargeStep);
        }

        [Test]
        public void Breaker_AfterCrate_WallStillEndsCharge()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);
            Assert.IsTrue(kit.Breaker.TryBreak(new Destructible(50), 0.5f));
            Assert.IsTrue(kit.IsCharging);

            // 벽은 그대로다. 멈춘 중이든 이어 가는 중이든 정면 벽이면 돌진이 끝나고 재사용 대기를 그 순간부터 센다.
            Assert.IsTrue(kit.TryStopAtWall(-Vector3.UnitZ));

            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(TestDefinitions.ChargeCooldown, ChargeCooldownRemaining(kit));
            kit.Tick(0.05f);
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);
        }

        [Test]
        public void Breaker_PauseDoesNotCarryOverToNextCharge()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            // 지속이 끝나는 Tick의 살핌에서 닿으면 남은 멈춤이 생기지만, 다음 돌진은 멈춤 없이 시작한다.
            kit.Tick(TestDefinitions.ChargeDuration);
            Assert.IsTrue(kit.Breaker.TryBreak(new Destructible(50), 100f));
            kit.Tick(TestDefinitions.ChargeCooldown);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.02f);

            AssertVector(new Vector3(0, 0, TestDefinitions.ChargeSpeed * 0.02f), kit.ChargeStep);
        }

        [Test]
        public void Breaker_AlreadyBrokenCrate_DoesNotStopCharge()
        {
            var kit = Kit();
            var crate = new Destructible(50);
            crate.Break();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);

            Assert.IsFalse(kit.Breaker.TryBreak(crate, 0f));

            Assert.IsTrue(kit.IsCharging);
            AssertVector(new Vector3(0, 0, TestDefinitions.ChargeSpeed * 0.1f), kit.ChargeStep);
        }

        [Test]
        public void AliveEnemiesHit_DoNotStopCharge_GoesFullDistance()
        {
            var kit = Kit();
            Enemy(new Vector3(0, 0, 1));
            Enemy(new Vector3(0, 0, 4));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            var total = Vector3.Zero;
            for (var i = 0; i < 100 && kit.IsCharging; i++)
            {
                // 판정은 Unit.Position으로 하므로 엠버를 돌진만큼 옮긴다.
                kit.Tick(0.05f);
                total += kit.ChargeStep;
                emberUnit.Position += kit.ChargeStep;
            }

            kit.FinishCarry();
            Assert.AreEqual(2, pushes.Count);
            Assert.AreEqual(TestDefinitions.ChargeSpeed * TestDefinitions.ChargeDuration, total.Length(), 1e-4f);
        }

        [Test]
        public void Breaker_NotCharging_DoesNotBreak()
        {
            var kit = Kit();
            var crate = new Destructible(50);

            Assert.IsFalse(kit.Breaker.TryBreak(crate, 0f));

            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(TestDefinitions.ChargeDuration);
            kit.Tick(0.1f);
            Assert.IsFalse(kit.Breaker.TryBreak(crate, 0f));
            Assert.IsFalse(crate.IsBroken);
        }

        [Test]
        public void Breaker_LastTickOfCharge_StillBreaksBeforeThatStepMoves()
        {
            var kit = Kit();
            var crate = new Destructible(50);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            // 지속이 이 Tick에 끝나도 남은 이동이 있다. 그 이동을 하기 전에 부술 수 있어야 막히지 않는다.
            kit.Tick(TestDefinitions.ChargeDuration);
            Assert.IsFalse(kit.IsCharging);
            Assert.AreNotEqual(Vector3.Zero, kit.ChargeStep);

            Assert.IsTrue(kit.Breaker.TryBreak(crate, 0.1f));

            // 마지막 이동(8m)도 닿은 자리에서 0.03초 멈춘 만큼 줄어든다: 8 − 20 × 0.03 = 7.4m.
            Assert.IsTrue(crate.IsBroken);
            AssertVector(new Vector3(0, 0, TestDefinitions.ChargeSpeed * (TestDefinitions.ChargeDuration - Pause)),
                kit.ChargeStep);
        }

        [Test]
        public void Breaker_EmberDownedDuringCharge_DoesNotBreak()
        {
            var kit = Kit();
            var crate = new Destructible(50);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            Kill(emberUnit);

            Assert.IsFalse(kit.Breaker.TryBreak(crate, 0f));
            Assert.IsFalse(crate.IsBroken);
        }

        // ---- 벽 (임시 규칙) ----

        [Test]
        public void Wall_HeadOn_EndsCharge_CooldownStartsFromThatMoment()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.1f);

            Assert.IsTrue(kit.TryStopAtWall(new Vector3(0, 0, -1)));

            Assert.IsFalse(kit.IsCharging);
            Assert.IsFalse(kit.CanJump);
            Assert.AreEqual(TestDefinitions.ChargeCooldown, ChargeCooldownRemaining(kit));
            kit.Tick(0.25f);
            Assert.AreEqual(Vector3.Zero, kit.ChargeStep);
            Assert.IsTrue(kit.CanJump);
            Assert.IsFalse(kit.TryStopAtWall(new Vector3(0, 0, -1)));

            // 막힌 순간부터 8초 뒤에 다시 쓸 수 있다.
            kit.Tick(TestDefinitions.ChargeCooldown - 0.25f - 0.25f);
            Assert.IsFalse(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.25f);
            Assert.AreEqual(0f, ChargeCooldownRemaining(kit));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
        }

        [Test]
        public void EmberDowned_DuringCharge_CooldownStartsFromThatMoment()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            kit.Tick(0.25f);

            Kill(emberUnit);

            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(TestDefinitions.ChargeCooldown, ChargeCooldownRemaining(kit));
            kit.Tick(0.5f);
            Assert.AreEqual(TestDefinitions.ChargeCooldown - 0.5f, ChargeCooldownRemaining(kit));
        }

        [Test]
        public void Wall_NotCharging_DoesNothing()
        {
            var kit = Kit();

            Assert.IsFalse(kit.TryStopAtWall(new Vector3(0, 0, -1)));
            Assert.IsTrue(kit.Hero.Abilities.Get(AbilitySlot.Skill1).IsReady);
        }

        [TestCase(0f, 0f, -1f, true, TestName = "Wall_HeadOn")]
        [TestCase(-1f, 0f, -1f, true, TestName = "Wall_45DegreesExactly")]
        [TestCase(0f, 0.5f, -0.866f, true, TestName = "Wall_SteepSlopeHeadOn")]
        [TestCase(-1.0355f, 0f, -1f, false, TestName = "Wall_46Degrees_Glancing")]
        [TestCase(-1f, 0f, -0.2f, false, TestName = "Wall_ShallowGlancing")]
        [TestCase(-1f, 0f, 0f, false, TestName = "Wall_Parallel")]
        [TestCase(0f, 0f, 1f, false, TestName = "Wall_Behind")]
        [TestCase(0f, 1f, 0f, false, TestName = "Floor")]
        [TestCase(0f, 0.8f, -0.6f, false, TestName = "WalkableSlopeHeadOn")]
        [TestCase(0f, -1f, 0f, false, TestName = "Ceiling")]
        [TestCase(0f, -0.8f, -0.6f, false, TestName = "SlopedCeiling")]
        [TestCase(0f, 0f, 0f, false, TestName = "ZeroNormal")]
        [TestCase(float.NaN, 0f, -1f, false, TestName = "NaNNormal")]
        public void WallRule_DefaultAngle(float x, float y, float z, bool expected)
        {
            Assert.AreEqual(expected, ChargeWallRule.IsBlockedHeadOn(Vector3.UnitZ, new Vector3(x, y, z),
                TestDefinitions.ChargeWallStopAngle));

            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            Assert.AreEqual(expected, kit.TryStopAtWall(new Vector3(x, y, z)));
            Assert.AreEqual(!expected, kit.IsCharging);
        }

        [Test]
        public void WallRule_UsesAngleAndDirection()
        {
            // 돌진 방향 (1,0,1)에 대해 정면인 면은 법선 (-1,0,-1). 높이(Y)는 방향에서 버린다.
            var direction = new Vector3(1, 3, 1);
            Assert.IsTrue(ChargeWallRule.IsBlockedHeadOn(direction, new Vector3(-1, 0, -1), 0f));
            Assert.IsTrue(ChargeWallRule.IsBlockedHeadOn(direction, new Vector3(0, 0, -1), 45f));
            Assert.IsFalse(ChargeWallRule.IsBlockedHeadOn(direction, new Vector3(0, 0, -1), 30f));
            Assert.IsTrue(ChargeWallRule.IsBlockedHeadOn(direction, new Vector3(1, 0, -1.01f), 90f));
            Assert.IsFalse(ChargeWallRule.IsBlockedHeadOn(direction, new Vector3(1, 0, -1), 90f));
            Assert.IsFalse(ChargeWallRule.IsBlockedHeadOn(Vector3.UnitY, new Vector3(0, 0, -1), 90f));
        }

        // ---- 점프 ----

        [Test]
        public void CanJump_FalseOnlyWhileCharging()
        {
            var kit = Kit();
            Assert.IsTrue(kit.CanJump);

            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));
            Assert.IsFalse(kit.CanJump);
            kit.Tick(0.2f);
            Assert.IsFalse(kit.CanJump);

            // 지속이 끝나는 Tick에도 남은 돌진 이동이 있어 그 프레임은 뛸 수 없다. 다음 Tick부터 뛸 수 있다.
            kit.Tick(0.2f);
            Assert.IsFalse(kit.IsCharging);
            Assert.IsFalse(kit.CanJump);
            kit.Tick(0.1f);
            Assert.IsTrue(kit.CanJump);
        }

        [Test]
        public void CanJump_TrueAfterEmberDownedDuringCharge()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            Kill(emberUnit);

            Assert.IsTrue(kit.CanJump);
        }

        // ---- 쓰러짐 ----

        [Test]
        public void EmberDowned_EndsChargeImmediately()
        {
            var kit = Kit();
            var enemy = Enemy(new Vector3(0, 0, 5));
            var ended = 0;
            kit.Hero.Abilities.Get(AbilitySlot.Skill1).Ended += _ => ended++;
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            Kill(emberUnit);

            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(1, ended);
            Assert.AreEqual(kit.Hero.MoveSpeedMultiplier, kit.EffectiveMoveSpeedMultiplier);

            enemy.Position = new Vector3(0, 0, 1);
            kit.Tick(0.1f);
            Assert.AreEqual(0, pushes.Count);
            Assert.AreEqual(1, ended);
        }

        [Test]
        public void EmberDownedDuringHornCall_EffectiveMultiplierReturnsToBase()
        {
            var kit = Kit();
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            Kill(emberUnit);

            // 돌진도 끝나고, 엠버가 받은 호령 효과도 쓰러질 때 사라진다(#96).
            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(1f, kit.EffectiveMoveSpeedMultiplier);
        }

        [Test]
        public void EmberRemoved_EndsChargeImmediately()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            emberUnit.Remove();

            Assert.IsFalse(kit.IsCharging);
        }

        // ---- 방울 호령과 겹칠 때 ----

        [Test]
        public void HornCallStartedDuringCharge_AfterChargeEffectiveIsHornValue()
        {
            var kit = Kit();
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            // 공용 간격이 0이라 돌진 중에도 호령을 쓸 수 있다.
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            Assert.AreEqual(0f, kit.EffectiveMoveSpeedMultiplier);
            Assert.AreEqual(TestDefinitions.HornCallMoveSpeedMultiplier, kit.Hero.MoveSpeedMultiplier);

            kit.Tick(TestDefinitions.ChargeDuration);

            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(TestDefinitions.HornCallMoveSpeedMultiplier, kit.EffectiveMoveSpeedMultiplier);

            kit.Tick(TestDefinitions.HornCallDuration);
            Assert.AreEqual(1f, kit.EffectiveMoveSpeedMultiplier);
        }

        [Test]
        public void HornCallEndedDuringCharge_AfterChargeEffectiveIsExactlyOne()
        {
            var kit = Kit();
            Assert.IsTrue(kit.Hero.Abilities.TryUse(AbilitySlot.Skill2));
            kit.Tick(5f);
            kit.Tick(0.8f);
            Assert.IsTrue(kit.TryCharge(Vector3.UnitZ));

            kit.Tick(0.3f);
            Assert.IsTrue(kit.IsCharging);
            Assert.IsFalse(kit.Hero.Abilities.Get(AbilitySlot.Skill2).IsActive);
            Assert.AreEqual(0f, kit.EffectiveMoveSpeedMultiplier);
            Assert.AreEqual(1f, kit.Hero.MoveSpeedMultiplier);

            kit.Tick(0.2f);
            Assert.IsFalse(kit.IsCharging);
            Assert.AreEqual(1f, kit.EffectiveMoveSpeedMultiplier);
        }
    }
}
