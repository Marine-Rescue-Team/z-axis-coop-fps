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

        private static readonly Vector3 HoldTarget = new Vector3(0f, 0f, 12f);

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
            float projectileFlightTime = FlightTime, float blastRadius = 2f,
            float knockbackDistance = 1.5f, float knockbackDuration = 0.2f,
            float aimTime = 0f)
        {
            return new RangedHarasserSettings(preferredDistance, distanceTolerance, projectileFlightTime, blastRadius,
                knockbackDistance, knockbackDuration, aimTime: aimTime);
        }

        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void Settings_RejectNegativeAndNonFiniteValues(float bad)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(preferredDistance: bad));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(distanceTolerance: bad));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(aimTime: bad));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(projectileFlightTime: bad));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(blastRadius: bad));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(knockbackDistance: bad));
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(knockbackDuration: bad));
        }

        [Test]
        public void Settings_OnlyToleranceKnockbackAndAimTimeAcceptZero()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => CreateSettings(preferredDistance: 0f));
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

        [TestCase(0.5f, RangedHarasserState.Hold, 0f)]
        [TestCase(12f, RangedHarasserState.Hold, 0f)]
        [TestCase(12.25f, RangedHarasserState.Approach, 1f)]
        public void Tick_StopsAtPreferredDistanceAndNeverRetreats(float distance, RangedHarasserState expectedState, float z)
        {
            var result = brain.Tick(0.25f, new Vector3(0f, 0f, distance));

            Assert.AreEqual(expectedState, result.State);
            Assert.AreEqual(new Vector3(0f, 0f, z), result.Direction);
        }

        // 선 뒤에는 유지 거리 + 범위(14m)까지 서 있고, 그보다 멀어지면 유지 거리(12m)까지 다시 다가간다.
        [Test]
        public void Tick_HoldsUntilTargetLeavesTolerance_ThenApproachesBackToPreferredDistance()
        {
            Assert.AreEqual(RangedHarasserState.Hold, brain.Tick(0.1f, HoldTarget).State);
            Assert.AreEqual(RangedHarasserState.Hold, brain.Tick(0.1f, Vector3.UnitZ * 14f).State);
            Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(0.1f, Vector3.UnitZ * 14.25f).State);
            Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(0.1f, Vector3.UnitZ * 13f).State);
            Assert.AreEqual(RangedHarasserState.Hold, brain.Tick(0.1f, HoldTarget).State);
        }

        [Test]
        public void Tick_AimsBeforeFirstThrow_ThenThrowsEveryFireInterval()
        {
            brain = new RangedHarasserBrain(owner, attack, CreateSettings(aimTime: 0.5f));
            var throws = 0;
            brain.Thrown += (_, _, _) => throws++;

            brain.Tick(0.25f, HoldTarget);
            brain.Tick(0.25f, HoldTarget);
            Assert.AreEqual(0, throws);
            brain.Tick(0.25f, HoldTarget);
            Assert.AreEqual(1, throws);
            brain.Tick(FireInterval, HoldTarget);
            Assert.AreEqual(2, throws);

            // 다시 다가갔다가 서면 처음부터 겨눈다.
            brain.Tick(FireInterval, Vector3.UnitZ * 15f);
            brain.Tick(0.25f, HoldTarget);
            brain.Tick(0.25f, HoldTarget);
            Assert.AreEqual(2, throws);
            brain.Tick(0.25f, HoldTarget);
            Assert.AreEqual(3, throws);
        }

        // 갈 길이 없으면 유지 거리까지 못 가도 사거리(16m) 안에서 서서 던진다. 사거리 밖이면 다가가려 한다.
        [Test]
        public void Tick_CannotApproach_HoldsAndThrowsInsideRange()
        {
            var throws = 0;
            brain.Thrown += (_, _, _) => throws++;

            Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(0.1f, Vector3.UnitZ * 16.25f, true, false).State);
            // 유지 거리 + 범위(14m)보다 멀어도 선다. 선 뒤에는 갈 길이 없다고 다시 알리지 않아도 사거리까지 서 있다.
            Assert.AreEqual(RangedHarasserState.Hold, brain.Tick(0.1f, Vector3.UnitZ * 15f, true, false).State);
            Assert.AreEqual(1, throws);
            Assert.AreEqual(RangedHarasserState.Hold, brain.Tick(FireInterval, Vector3.UnitZ * 15f).State);
            Assert.AreEqual(2, throws);
            Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(0.1f, Vector3.UnitZ * 16.25f).State);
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

            Assert.AreEqual(RangedHarasserState.Hold, result.State);
            Assert.AreEqual(Vector3.Zero, result.Direction);
        }

        [Test]
        public void Tick_NoTarget_IdlesWithoutThrowingAndAdvancesCooldown()
        {
            var throws = 0;
            brain.Thrown += (_, _, _) => throws++;

            Assert.AreEqual((Vector3.Zero, RangedHarasserState.Idle), brain.Tick(0.25f, null));
            Assert.AreEqual(0, throws);
            brain.Tick(0.25f, HoldTarget);
            Assert.AreEqual(1, throws);

            Assert.AreEqual((Vector3.Zero, RangedHarasserState.Idle), brain.Tick(FireInterval, null));
            Assert.AreEqual(1, throws);
            brain.Tick(0.25f, HoldTarget);
            Assert.AreEqual(2, throws);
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
            Assert.AreEqual(RangedHarasserState.Hold, brain.Tick(dt, HoldTarget).State);
            Assert.AreEqual(0, throws);
            Assert.IsTrue(attack.CanFire);

            brain.Tick(0.75f, HoldTarget);

            Assert.AreEqual(RangedHarasserState.Hold, brain.Tick(dt, HoldTarget).State);
            Assert.AreEqual(1, throws);
            Assert.IsFalse(attack.CanFire);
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

            Assert.AreEqual(idle, brain.Tick(0.25f, HoldTarget));

            owner.Position = Vector3.Zero;
            Assert.AreEqual(idle, brain.Tick(0.25f, new Vector3(0f, height, HoldTarget.Z)));
            Assert.AreEqual(0, throws);
            Assert.IsTrue(attack.CanFire);
        }

        [Test]
        public void Tick_ThrowsAtExactRangeAndRespectsFireInterval()
        {
            brain = new RangedHarasserBrain(owner, attack, CreateSettings(preferredDistance: Range));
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

        // 서 있던 적은 가려진 지 HiddenApproachDelay(0.3초)가 되기 전에는 서 있고, 그 뒤로는 다가간다. 그동안 던지지 않는다.
        [TestCase(5f)]
        [TestCase(12f)]
        public void Tick_HiddenTarget_ApproachesAfterDelayWithoutThrowing(float distance)
        {
            var target = new Vector3(0f, 0f, distance);
            brain.Tick(0.1f, target, true);
            var throws = 0;
            brain.Thrown += (_, _, _) => throws++;

            Assert.AreEqual(RangedHarasserState.Hold, brain.Tick(0.25f, target, false).State);
            Assert.AreEqual((Vector3.UnitZ, RangedHarasserState.Approach), brain.Tick(0.125f, target, false));
            brain.Tick(FireInterval, target, false);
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
        public void ResetChase_StartsAimingAgain()
        {
            brain = new RangedHarasserBrain(owner, attack, CreateSettings(aimTime: 0.5f));
            var throws = 0;
            brain.Thrown += (_, _, _) => throws++;
            brain.Tick(0.1f, HoldTarget);
            brain.Tick(0.4f, HoldTarget);
            brain.ResetChase();

            brain.Tick(0.1f, HoldTarget);
            brain.Tick(0.4f, HoldTarget);
            Assert.AreEqual(0, throws);
            brain.Tick(0.1f, HoldTarget);
            Assert.AreEqual(1, throws);
        }

        [Test]
        public void Tick_HiddenWhenReadyToThrow_SkipsThatThrowAndThrowsOnFirstVisibleStep()
        {
            var throws = 0;
            brain.Thrown += (_, _, _) => throws++;
            brain.Tick(0.25f, HoldTarget, true);
            Assert.AreEqual(1, throws);

            // 대기시간이 끝나는 스텝에 가려졌다. 던지지 않고 다가가며, 대기시간은 그대로 흘렀다.
            Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(FireInterval, HoldTarget, false).State);
            Assert.AreEqual(1, throws);
            Assert.IsTrue(attack.CanFire);
            Assert.AreEqual(RangedHarasserState.Approach, brain.Tick(0.25f, HoldTarget, false).State);
            Assert.AreEqual(1, throws);

            Assert.AreEqual(RangedHarasserState.Hold, brain.Tick(0.01f, HoldTarget, true).State);
            Assert.AreEqual(2, throws);
        }

        [Test]
        public void Thrown_UsesLaunchPositionsAfterUpdatingTimersWithoutApplyingDamage()
        {
            var launchPosition = new Vector3(3f, 10f, 4f);
            var target = registry.Create(TestDefinitions.Player(), Team.Player, launchPosition + HoldTarget + Vector3.UnitY);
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
                Assert.AreEqual(launchPosition, origin);
                Assert.AreEqual(targetPosition, destination);
                Assert.AreEqual(FlightTime, flightTime);
            };

            Assert.AreEqual(RangedHarasserState.Hold, brain.Tick(1f, target.Position).State);
            Assert.AreEqual(1, throws);
            Assert.AreEqual(target.MaxHealth, target.CurrentHealth);
        }

        [Test]
        public void Tick_DownedOwnerIdlesWithoutAdvancingAttack()
        {
            var throws = 0;
            brain.Thrown += (_, _, _) => throws++;
            brain.Tick(0.75f, HoldTarget);
            owner.TakeDamage(new DamageInfo(owner.MaxHealth, DamageKind.NormalAttack));

            Assert.AreEqual((Vector3.Zero, RangedHarasserState.Idle), brain.Tick(FireInterval, HoldTarget));
            Assert.AreEqual(1, throws);
            Assert.IsTrue(owner.Revive(Vector3.Zero, owner.MaxHealth));
            Assert.IsFalse(attack.CanFire);
            Assert.AreEqual(RangedHarasserState.Hold, brain.Tick(0f, HoldTarget).State);
        }

        [Test]
        public void Tick_RemovedOwnerIdles()
        {
            owner.Remove();
            brain.Thrown += (_, _, _) => Assert.Fail("제거된 유닛이 투척했다.");

            Assert.AreEqual((Vector3.Zero, RangedHarasserState.Idle), brain.Tick(0.25f, HoldTarget));
        }

        [Test]
        public void Tick_ReloadListenerRemovesOwner_Idles()
        {
            attack = new Attack(owner, new AttackDefinition(10, FireInterval, Range, magazineSize: 1, reloadTime: 1f));
            brain = new RangedHarasserBrain(owner, attack, CreateSettings());
            brain.Tick(0.25f, HoldTarget);
            brain.Tick(0.25f, HoldTarget);
            Assert.IsTrue(attack.IsReloading);
            attack.Reloaded += _ => owner.Remove();

            Assert.AreEqual((Vector3.Zero, RangedHarasserState.Idle), brain.Tick(1f, HoldTarget));
            Assert.IsTrue(owner.IsRemoved);
        }

        [Test]
        public void Tick_FiredListenerDownsOwner_IdlesWithoutThrowing()
        {
            attack.Fired += _ => owner.TakeDamage(new DamageInfo(owner.MaxHealth, DamageKind.NormalAttack));
            brain.Thrown += (_, _, _) => Assert.Fail("발사 알림 중 쓰러진 유닛이 투척했다.");

            Assert.AreEqual((Vector3.Zero, RangedHarasserState.Idle), brain.Tick(0.25f, HoldTarget));
            Assert.AreEqual(UnitLifeState.Downed, owner.State);
        }
    }
}
