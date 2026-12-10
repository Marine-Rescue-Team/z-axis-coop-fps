using System;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class RangedHarasserBrainTests
    {
        private const float FireInterval = 2.5f;
        private const float Range = 16f;
        private const float FlightTime = 0.5f;

        private static readonly Vector3 StrafeTarget = new Vector3(0f, 0f, 12f);

        private UnitRegistry registry;
        private Unit owner;
        private Attack attack;
        private RangedHarasserBrain brain;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
            owner = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            attack = CreateAttack(owner);
            brain = new RangedHarasserBrain(owner, attack, CreateSettings());
        }

        private static Attack CreateAttack(Unit unit)
        {
            return new Attack(unit, new AttackDefinition(10, FireInterval, Range, magazineSize: 0, reloadTime: 0f));
        }

        private static RangedHarasserSettings CreateSettings(float preferredDistance = 12f, float distanceTolerance = 2f,
            float strafeSwitchInterval = 1f, float projectileFlightTime = FlightTime, float blastRadius = 2f,
            float knockbackDistance = 1.5f, float knockbackDuration = 0.2f)
        {
            return new RangedHarasserSettings(preferredDistance, distanceTolerance, strafeSwitchInterval,
                projectileFlightTime, blastRadius, knockbackDistance, knockbackDuration);
        }

        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void Settings_RejectNegativeAndNonFiniteValues(float bad)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(preferredDistance: bad));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(distanceTolerance: bad));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(strafeSwitchInterval: bad));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(projectileFlightTime: bad));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(blastRadius: bad));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(knockbackDistance: bad));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(knockbackDuration: bad));
        }

        [Test]
        public void Settings_OnlyToleranceAndKnockbackAcceptZero()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(preferredDistance: 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(strafeSwitchInterval: 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(projectileFlightTime: 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(blastRadius: 0f));

            var settings = CreateSettings(distanceTolerance: 0f, knockbackDistance: 0f, knockbackDuration: 0f);
            Assert.AreEqual(0f, settings.DistanceTolerance);
            Assert.AreEqual(0f, settings.KnockbackDistance);
            Assert.AreEqual(0f, settings.KnockbackDuration);
        }

        [Test]
        public void Constructor_AttackHasDifferentOwner_Throws()
        {
            var other = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            Assert.Throws<ArgumentException>(() => new RangedHarasserBrain(other, attack, CreateSettings()));
        }

        [TestCase(9.75f, RangedHarasserState.Retreat, 0f, -1f)]
        [TestCase(10f, RangedHarasserState.Strafe, 1f, 0f)]
        [TestCase(14f, RangedHarasserState.Strafe, 1f, 0f)]
        [TestCase(14.25f, RangedHarasserState.Approach, 0f, 1f)]
        public void Tick_ClassifiesDistanceAndIncludesBothBoundaries(float distance,
            RangedHarasserState expectedState, float x, float z)
        {
            var result = brain.Tick(0.25f, new Vector3(0f, 0f, distance));

            Assert.AreEqual(expectedState, result.State);
            Assert.AreEqual(new Vector3(x, 0f, z), result.Direction);
        }

        [Test]
        public void Tick_UsesHorizontalDistanceAndReturnsUnitDirection()
        {
            owner.Position = new Vector3(10f, 5f, -2f);

            var result = brain.Tick(0.25f, new Vector3(19f, 500f, 10f));

            Assert.AreEqual(RangedHarasserState.Approach, result.State);
            Assert.AreEqual(new Vector3(0.6f, 0f, 0.8f), result.Direction);
        }

        [TestCase(0f)]
        [TestCase(20f)]
        public void Tick_HorizontalOverlapHasZeroDirection(float targetHeight)
        {
            var result = brain.Tick(0.25f, new Vector3(0f, targetHeight, 0f));

            Assert.AreEqual(RangedHarasserState.Retreat, result.State);
            Assert.AreEqual(Vector3.Zero, result.Direction);
        }

        [Test]
        public void Tick_NoTarget_IdlesWithoutThrowingAndAdvancesCooldown()
        {
            var throws = 0;
            brain.Thrown += (_, _, _) => throws++;

            Assert.AreEqual((Vector3.Zero, RangedHarasserState.Idle), brain.Tick(0.25f, null));
            Assert.AreEqual(0, throws);
            brain.Tick(0.25f, StrafeTarget);
            Assert.AreEqual(1, throws);

            Assert.AreEqual((Vector3.Zero, RangedHarasserState.Idle), brain.Tick(FireInterval, null));
            Assert.AreEqual(1, throws);
            brain.Tick(0.25f, StrafeTarget);
            Assert.AreEqual(2, throws);
        }

        [Test]
        public void Tick_OddAndEvenIdsStartOnOppositeSides()
        {
            var even = registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            var evenBrain = new RangedHarasserBrain(even, CreateAttack(even), CreateSettings());

            Assert.AreEqual(Vector3.UnitX, brain.Tick(0.25f, StrafeTarget).Direction);
            Assert.AreEqual(-Vector3.UnitX, evenBrain.Tick(0.25f, StrafeTarget).Direction);
        }

        [Test]
        public void Tick_FlipsAtExactIntervalAndKeepsTheRemainder()
        {
            Assert.AreEqual(Vector3.UnitX, brain.Tick(0.75f, StrafeTarget).Direction);
            Assert.AreEqual(-Vector3.UnitX, brain.Tick(0.25f, StrafeTarget).Direction);
            Assert.AreEqual(Vector3.UnitX, brain.Tick(1.75f, StrafeTarget).Direction);
            Assert.AreEqual(-Vector3.UnitX, brain.Tick(0.25f, StrafeTarget).Direction);
        }

        [Test]
        public void Tick_StrafeTimerPausesOutsideStrafing()
        {
            brain.Tick(0.75f, StrafeTarget);
            brain.Tick(1f, null);
            brain.Tick(1f, Vector3.UnitZ * 20f);

            Assert.AreEqual(Vector3.UnitX, brain.Tick(0.125f, StrafeTarget).Direction);
            Assert.AreEqual(-Vector3.UnitX, brain.Tick(0.125f, StrafeTarget).Direction);
        }

        [Test]
        public void Tick_LargeStepPreservesStrafePhaseAndThrowsOnce()
        {
            brain.Tick(0.75f, StrafeTarget);
            var throws = 0;
            brain.Thrown += (_, _, _) => throws++;

            Assert.AreEqual(Vector3.UnitX, brain.Tick(float.MaxValue, StrafeTarget).Direction);
            Assert.AreEqual(1, throws);
            Assert.AreEqual(-Vector3.UnitX, brain.Tick(0.25f, StrafeTarget).Direction);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void Tick_InvalidOrZeroTimeDoesNotAdvanceTimers(float dt)
        {
            var throws = 0;
            brain.Thrown += (_, _, _) => throws++;

            Assert.IsTrue(attack.CanFire);
            Assert.AreEqual(Vector3.UnitX, brain.Tick(dt, StrafeTarget).Direction);
            Assert.AreEqual(0, throws);
            Assert.IsTrue(attack.CanFire);

            brain.Tick(0.75f, StrafeTarget);

            Assert.AreEqual(Vector3.UnitX, brain.Tick(dt, StrafeTarget).Direction);
            Assert.AreEqual(1, throws);
            Assert.IsFalse(attack.CanFire);
            Assert.AreEqual(-Vector3.UnitX, brain.Tick(0.25f, StrafeTarget).Direction);
            Assert.AreEqual(1, throws);
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void Tick_NonFiniteOriginOrTargetHeight_IdlesWithoutThrowing(float height)
        {
            var idle = (Vector3.Zero, RangedHarasserState.Idle);
            var throws = 0;
            brain.Thrown += (_, _, _) => throws++;
            owner.Position = new Vector3(0f, height, 0f);

            Assert.AreEqual(idle, brain.Tick(0.25f, StrafeTarget));

            owner.Position = Vector3.Zero;
            Assert.AreEqual(idle, brain.Tick(0.25f, new Vector3(0f, height, StrafeTarget.Z)));
            Assert.AreEqual(0, throws);
            Assert.IsTrue(attack.CanFire);
        }

        [Test]
        public void Tick_ThrowsAtExactRangeAndRespectsFireInterval()
        {
            var throws = 0;
            brain.Thrown += (_, _, _) => throws++;
            var atRange = new Vector3(0f, 100f, Range);

            brain.Tick(0.25f, new Vector3(0f, 100f, Range + 0.25f));
            Assert.AreEqual(0, throws);
            brain.Tick(0.25f, atRange);
            Assert.AreEqual(1, throws);
            brain.Tick(FireInterval - 0.25f, atRange);
            Assert.AreEqual(1, throws);
            brain.Tick(0.25f, atRange);
            Assert.AreEqual(2, throws);
        }

        // 물러날 거리, 좌우로 움직일 거리, 다가갈 거리 모두 사거리 안이다.
        // 가려진 지 HiddenApproachDelay(0.3초)가 되기 전에는 거리별 행동을 그대로 하고, 그 뒤로는 다가간다. 그동안 던지지 않는다.
        [TestCase(5f, RangedHarasserState.Retreat)]
        [TestCase(12f, RangedHarasserState.Strafe)]
        [TestCase(15f, RangedHarasserState.Approach)]
        public void Tick_HiddenTarget_ApproachesAfterDelayWithoutThrowingEvenInRange(float distance,
            RangedHarasserState beforeDelay)
        {
            var throws = 0;
            brain.Thrown += (_, _, _) => throws++;
            var target = new Vector3(0f, 0f, distance);

            Assert.AreEqual(beforeDelay, brain.Tick(0.25f, target, false).State);
            var result = brain.Tick(0.125f, target, false);

            Assert.AreEqual((Vector3.UnitZ, RangedHarasserState.Approach), result);
            Assert.AreEqual(0, throws);
            Assert.IsTrue(attack.CanFire);
        }

        // 모퉁이에서 시야가 프레임마다 깜박여도 이동 상태가 바뀌지 않는다(가려짐이 유예만큼 이어지지 않는다).
        [TestCase(5f, false)]
        [TestCase(12f, false)]
        [TestCase(5f, true)]
        [TestCase(12f, true)]
        public void Tick_VisibilityFlickersEveryFrame_StateChangesAtMostOnce(float distance, bool chasingFirst)
        {
            var target = new Vector3(0f, 0f, distance);
            if (chasingFirst)
            {
                Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(0.5f, target, false).State);
            }

            var previous = brain.Tick(1f / 60f, target, true).State;
            var changes = 0;
            for (var frame = 0; frame < 120; frame++)
            {
                var state = brain.Tick(1f / 60f, target, frame % 2 == 1).State;
                if (state != previous)
                {
                    changes++;
                    previous = state;
                }
            }

            Assert.LessOrEqual(changes, 1);
        }

        [Test]
        public void Tick_RevealedAtCloseRangeWhileChasing_StrafesBeforeRetreating()
        {
            var close = new Vector3(0f, 0f, 5f);
            Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(0.5f, close, false).State);

            // 모퉁이를 돌아 막 보였다. 곧바로 물러나지 않는다.
            Assert.AreEqual(RangedHarasserState.Strafe, brain.Tick(0.25f, close, true).State);
            Assert.AreEqual(RangedHarasserState.Strafe, brain.Tick(0.125f, close, true).State);
            // 다시 보인 지 RevealedApproachHold(0.5초)가 지나면 거리별 행동(물러남)으로 돌아간다.
            Assert.AreEqual(RangedHarasserState.Retreat, brain.Tick(0.25f, close, true).State);
        }

        [Test]
        public void Tick_RevealedFarWhileChasing_KeepsApproachingThenStrafesInBand()
        {
            var far = new Vector3(0f, 0f, 15f);
            Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(0.5f, StrafeTarget, false).State);

            Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(0.25f, far, true).State);
            Assert.AreEqual(RangedHarasserState.Strafe, brain.Tick(0.25f, StrafeTarget, true).State);
        }

        [Test]
        public void Tick_HideDuringChaseHold_ShortKeepsHoldLongRestartsApproach()
        {
            var close = new Vector3(0f, 0f, 5f);
            Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(0.5f, close, false).State);
            Assert.AreEqual(RangedHarasserState.Strafe, brain.Tick(0.25f, close, true).State);

            // 유예보다 짧게 가려지면 그대로 좌우로 움직인다.
            Assert.AreEqual(RangedHarasserState.Strafe, brain.Tick(0.0625f, close, false).State);
            // 가려짐이 0.3초를 넘기면 다시 다가가고, 다시 보이면 유예를 처음부터 센다.
            Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(0.25f, close, false).State);
            Assert.AreEqual(RangedHarasserState.Strafe, brain.Tick(0.25f, close, true).State);
            Assert.AreEqual(RangedHarasserState.Strafe, brain.Tick(0.125f, close, true).State);
            Assert.AreEqual(RangedHarasserState.Retreat, brain.Tick(0.25f, close, true).State);
        }

        [Test]
        public void Tick_LosingTarget_ClearsChase()
        {
            var close = new Vector3(0f, 0f, 5f);
            brain.Tick(0.5f, close, false);
            Assert.AreEqual((Vector3.Zero, RangedHarasserState.Idle), brain.Tick(0.1f, null, false));

            Assert.AreEqual(RangedHarasserState.Retreat, brain.Tick(0.1f, close, true).State);
        }

        [Test]
        public void Tick_VisibleTarget_KeepsDistanceRulesAndThrows()
        {
            var throws = 0;
            brain.Thrown += (_, _, _) => throws++;

            Assert.AreEqual(RangedHarasserState.Strafe, brain.Tick(0.25f, StrafeTarget, true).State);
            Assert.AreEqual(1, throws);
            Assert.AreEqual((-Vector3.UnitZ, RangedHarasserState.Retreat),
                brain.Tick(0.25f, new Vector3(0f, 0f, 5f), true));
        }

        [Test]
        public void Tick_HiddenWhenReadyToThrow_SkipsThatThrowAndThrowsOnFirstVisibleStep()
        {
            var throws = 0;
            brain.Thrown += (_, _, _) => throws++;
            brain.Tick(0.25f, StrafeTarget, true);
            Assert.AreEqual(1, throws);

            // 대기시간이 끝나는 스텝에 가려졌다. 던지지 않고 다가가며, 대기시간은 그대로 흘렀다.
            Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(FireInterval, StrafeTarget, false).State);
            Assert.AreEqual(1, throws);
            Assert.IsTrue(attack.CanFire);
            Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(0.25f, StrafeTarget, false).State);
            Assert.AreEqual(1, throws);

            Assert.AreEqual(RangedHarasserState.Strafe, brain.Tick(0.01f, StrafeTarget, true).State);
            Assert.AreEqual(2, throws);
        }

        [Test]
        public void Thrown_UsesLaunchPositionsAfterUpdatingTimersWithoutApplyingDamage()
        {
            var launchPosition = new Vector3(3f, 10f, 4f);
            var target = registry.Create(TestDefinitions.Player(), Team.Player, launchPosition + StrafeTarget + Vector3.UnitY);
            var targetPosition = target.Position;
            owner.Position = launchPosition;
            attack.Fired += _ =>
            {
                owner.Position = Vector3.Zero;
                target.Position = Vector3.Zero;
            };

            var throws = 0;
            brain.Thrown += (origin, destination, flightTime) =>
            {
                throws++;
                Assert.IsFalse(attack.CanFire);
                Assert.AreEqual(-Vector3.UnitX, brain.Tick(0f, StrafeTarget).Direction);
                Assert.AreEqual(launchPosition, origin);
                Assert.AreEqual(targetPosition, destination);
                Assert.AreEqual(FlightTime, flightTime);
            };

            Assert.AreEqual(-Vector3.UnitX, brain.Tick(1f, target.Position).Direction);
            Assert.AreEqual(1, throws);
            Assert.AreEqual(target.MaxHealth, target.CurrentHealth);
        }

        [Test]
        public void Tick_DownedOwnerIdlesWithoutAdvancingAttack()
        {
            var throws = 0;
            brain.Thrown += (_, _, _) => throws++;
            brain.Tick(0.75f, StrafeTarget);
            owner.TakeDamage(new DamageInfo(owner.MaxHealth, DamageKind.NormalAttack));

            Assert.AreEqual((Vector3.Zero, RangedHarasserState.Idle), brain.Tick(FireInterval, StrafeTarget));
            Assert.AreEqual(1, throws);
            Assert.IsTrue(owner.Revive(Vector3.Zero, owner.MaxHealth));
            Assert.IsFalse(attack.CanFire);
            Assert.AreEqual(Vector3.UnitX, brain.Tick(0f, StrafeTarget).Direction);
        }

        [Test]
        public void Tick_RemovedOwnerIdles()
        {
            owner.Remove();
            brain.Thrown += (_, _, _) => Assert.Fail("제거된 유닛이 투척했다.");

            Assert.AreEqual((Vector3.Zero, RangedHarasserState.Idle), brain.Tick(0.25f, StrafeTarget));
        }

        [Test]
        public void Tick_ReloadListenerRemovesOwner_Idles()
        {
            attack = new Attack(owner, new AttackDefinition(10, FireInterval, Range, magazineSize: 1, reloadTime: 1f));
            brain = new RangedHarasserBrain(owner, attack, CreateSettings());
            brain.Tick(0.25f, StrafeTarget);
            brain.Tick(0.25f, StrafeTarget);
            Assert.IsTrue(attack.IsReloading);
            attack.Reloaded += _ => owner.Remove();

            Assert.AreEqual((Vector3.Zero, RangedHarasserState.Idle), brain.Tick(1f, StrafeTarget));
            Assert.IsTrue(owner.IsRemoved);
        }

        [Test]
        public void Tick_FiredListenerDownsOwner_IdlesWithoutThrowing()
        {
            attack.Fired += _ => owner.TakeDamage(new DamageInfo(owner.MaxHealth, DamageKind.NormalAttack));
            brain.Thrown += (_, _, _) => Assert.Fail("발사 알림 중 쓰러진 유닛이 투척했다.");

            Assert.AreEqual((Vector3.Zero, RangedHarasserState.Idle), brain.Tick(0.25f, StrafeTarget));
            Assert.AreEqual(UnitLifeState.Downed, owner.State);
        }
    }
}
