using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class UnitMotorTests
    {
        private const float Dt = 1f / 60f;
        private const float Tolerance = 1e-4f;

        private static readonly GroundInfo Grounded = new GroundInfo(true);
        private static readonly GroundInfo Airborne = new GroundInfo(false);

        private static MotorSettings Settings(float maxSpeed = 5.5f, float acceleration = 50f,
            float friction = 40f, float airControl = 0.3f, float gravity = 20f, float jumpSpeed = 7f,
            float maxFallSpeed = 30f)
        {
            return new MotorSettings(maxSpeed, acceleration, friction, airControl, gravity, jumpSpeed,
                maxFallSpeed);
        }

        private static MoveIntent Move(float x, float z, bool jump = false)
        {
            return new MoveIntent(new Vector3(x, 0f, z), jump);
        }

        private static float HorizontalSpeed(MotorState state)
        {
            return new Vector2(state.Velocity.X, state.Velocity.Z).Length();
        }

        /// <summary>땅 위에서 같은 의도로 여러 스텝 돌린다.</summary>
        private static MotorState Run(MotorState state, MoveIntent intent, MotorSettings settings, int steps,
            GroundInfo ground, float speedMultiplier = 1f)
        {
            for (var i = 0; i < steps; i++)
            {
                state = UnitMotor.Step(state, intent, settings, ground, Dt, speedMultiplier);
            }

            return state;
        }

        [Test]
        public void Acceleration_ReachesMaxSpeedWithoutExceeding()
        {
            var settings = Settings();
            var state = new MotorState(Vector3.Zero, true);
            var maxSeen = 0f;
            for (var i = 0; i < 120; i++)
            {
                state = UnitMotor.Step(state, Move(1f, 0f), settings, Grounded, Dt);
                maxSeen = System.MathF.Max(maxSeen, HorizontalSpeed(state));
            }

            Assert.AreEqual(5.5f, state.Velocity.X, Tolerance);
            Assert.AreEqual(0f, state.Velocity.Z, Tolerance);
            Assert.LessOrEqual(maxSeen, 5.5f + Tolerance);
        }

        [Test]
        public void Acceleration_ChangesSpeedByRateTimesDt()
        {
            var state = UnitMotor.Step(new MotorState(Vector3.Zero, true), Move(0f, 1f), Settings(), Grounded,
                0.1f);

            Assert.AreEqual(5f, state.Velocity.Z, Tolerance);
        }

        [Test]
        public void Friction_StopsWithoutIntent()
        {
            var settings = Settings();
            var state = new MotorState(new Vector3(5.5f, 0f, 0f), true);

            var afterOne = UnitMotor.Step(state, MoveIntent.None, settings, Grounded, 0.1f);
            Assert.AreEqual(1.5f, afterOne.Velocity.X, Tolerance);

            var stopped = Run(state, MoveIntent.None, settings, 60, Grounded);
            Assert.AreEqual(Vector3.Zero, stopped.Velocity);
        }

        [Test]
        public void Direction_DiagonalAndOversized_IsClampedToLengthOne()
        {
            var settings = Settings();
            var diagonal = Run(new MotorState(Vector3.Zero, true), Move(1f, 1f), settings, 120, Grounded);
            var oversized = Run(new MotorState(Vector3.Zero, true), Move(0f, 10f), settings, 120, Grounded);
            var huge = Run(new MotorState(Vector3.Zero, true), Move(1e30f, 1e30f), settings, 120, Grounded);

            Assert.AreEqual(5.5f, HorizontalSpeed(diagonal), Tolerance);
            Assert.AreEqual(diagonal.Velocity.X, diagonal.Velocity.Z, Tolerance);
            Assert.AreEqual(5.5f, oversized.Velocity.Z, Tolerance);
            Assert.AreEqual(5.5f, HorizontalSpeed(huge), Tolerance);
        }

        [Test]
        public void Direction_ShorterThanOne_MovesSlower()
        {
            var state = Run(new MotorState(Vector3.Zero, true), Move(0.5f, 0f), Settings(), 120, Grounded);

            Assert.AreEqual(2.75f, state.Velocity.X, Tolerance);
        }

        [Test]
        public void Direction_YIsIgnored()
        {
            var settings = Settings();
            var up = new MoveIntent(new Vector3(0f, 5f, 0f), false);
            var tilted = new MoveIntent(new Vector3(1f, 100f, 0f), false);

            var fromUp = Run(new MotorState(Vector3.Zero, true), up, settings, 60, Grounded);
            var fromTilted = Run(new MotorState(Vector3.Zero, true), tilted, settings, 120, Grounded);

            Assert.AreEqual(Vector3.Zero, fromUp.Velocity);
            Assert.AreEqual(5.5f, fromTilted.Velocity.X, Tolerance);
            Assert.AreEqual(0f, fromTilted.Velocity.Y);
        }

        [Test]
        public void AirControl_ScalesAccelerationAndFriction()
        {
            var settings = Settings(airControl: 0.3f);

            var accel = UnitMotor.Step(new MotorState(Vector3.Zero, false), Move(1f, 0f), settings, Airborne, 0.1f);
            Assert.AreEqual(1.5f, accel.Velocity.X, Tolerance);

            var friction = UnitMotor.Step(new MotorState(new Vector3(5f, 0f, 0f), false), MoveIntent.None, settings,
                Airborne, 0.1f);
            Assert.AreEqual(3.8f, friction.Velocity.X, Tolerance);
        }

        [Test]
        public void AirControl_Zero_KeepsHorizontalVelocityInAir()
        {
            var settings = Settings(airControl: 0f);
            var state = UnitMotor.Step(new MotorState(new Vector3(3f, 0f, 0f), false), Move(-1f, 0f), settings,
                Airborne, 0.1f);

            Assert.AreEqual(3f, state.Velocity.X, Tolerance);
        }

        [Test]
        public void Gravity_PullsDownInAir()
        {
            var state = UnitMotor.Step(new MotorState(Vector3.Zero, false), MoveIntent.None, Settings(gravity: 20f),
                Airborne, 0.1f);

            Assert.AreEqual(-2f, state.Velocity.Y, Tolerance);
            Assert.IsFalse(state.IsGrounded);
        }

        [Test]
        public void Gravity_FallSpeedIsClamped()
        {
            var state = Run(new MotorState(Vector3.Zero, false), MoveIntent.None, Settings(maxFallSpeed: 30f), 600,
                Airborne);

            Assert.AreEqual(-30f, state.Velocity.Y, Tolerance);
        }

        [Test]
        public void Jump_WhenGrounded_SetsJumpSpeedAndLeavesGround()
        {
            var state = UnitMotor.Step(new MotorState(Vector3.Zero, true), Move(0f, 0f, jump: true), Settings(),
                Grounded, 0.1f);

            // 점프 스텝에는 중력이 반 스텝만큼 들어간다: 7 - 20 * 0.1 / 2.
            Assert.AreEqual(6f, state.Velocity.Y, Tolerance);
            Assert.IsFalse(state.IsGrounded);
        }

        [TestCase(1f / 30f)]
        [TestCase(1f / 60f)]
        [TestCase(1f / 144f)]
        public void Jump_ApexHeight_DoesNotDependOnFrameRate(float dt)
        {
            var settings = Settings(gravity: 20f, jumpSpeed: 7f);
            var state = UnitMotor.Step(new MotorState(Vector3.Zero, true), Move(0f, 0f, jump: true), settings,
                Grounded, dt);
            var height = state.Velocity.Y * dt;
            var apex = height;
            while (state.Velocity.Y > 0f)
            {
                state = UnitMotor.Step(state, MoveIntent.None, settings, Airborne, dt);
                height += state.Velocity.Y * dt;
                apex = System.MathF.Max(apex, height);
            }

            // 7² / (2 * 20) = 1.225. 이산 표본이라 꼭대기 근처 오차만 허용한다.
            Assert.AreEqual(1.225f, apex, 0.01f);
        }

        [Test]
        public void Jump_InAir_IsIgnored()
        {
            var state = UnitMotor.Step(new MotorState(Vector3.Zero, false), Move(0f, 0f, jump: true), Settings(),
                Airborne, 0.1f);

            Assert.AreEqual(-2f, state.Velocity.Y, Tolerance);
        }

        [Test]
        public void Jump_WhileStillRisingOnGround_IsNotRepeated()
        {
            // 점프 직후 충돌 계층이 아직 땅에 닿았다고 알려도 다시 점프하지 않고 공중으로 계산한다.
            var settings = Settings();
            var jumped = UnitMotor.Step(new MotorState(Vector3.Zero, true), Move(0f, 0f, jump: true), settings,
                Grounded, 0.1f);
            var next = UnitMotor.Step(jumped, Move(0f, 0f, jump: true), settings, Grounded, 0.1f);

            Assert.AreEqual(4f, next.Velocity.Y, Tolerance);
            Assert.IsFalse(next.IsGrounded);
        }

        [Test]
        public void Jump_ZeroJumpSpeed_DoesNotJump()
        {
            var state = UnitMotor.Step(new MotorState(Vector3.Zero, true), Move(0f, 0f, jump: true),
                Settings(jumpSpeed: 0f), Grounded, Dt);

            Assert.AreEqual(0f, state.Velocity.Y);
            Assert.IsTrue(state.IsGrounded);
        }

        [Test]
        public void Grounded_ResetsDownwardVelocity()
        {
            var state = UnitMotor.Step(new MotorState(new Vector3(0f, -12f, 0f), false), MoveIntent.None, Settings(),
                Grounded, Dt);

            Assert.AreEqual(0f, state.Velocity.Y);
            Assert.IsTrue(state.IsGrounded);
        }

        [Test]
        public void NonPositiveOrNaNDt_ReturnsStateUnchanged()
        {
            var settings = Settings();
            var state = new MotorState(new Vector3(1f, -3f, 2f), false);

            foreach (var dt in new[] { 0f, -0.1f, float.NaN, float.PositiveInfinity })
            {
                var result = UnitMotor.Step(state, Move(1f, 0f, jump: true), settings, Grounded, dt);
                Assert.AreEqual(state.Velocity, result.Velocity, $"dt={dt}");
                Assert.AreEqual(state.IsGrounded, result.IsGrounded, $"dt={dt}");
            }
        }

        [Test]
        public void NonFiniteDirection_IsTreatedAsNoDirection()
        {
            var settings = Settings();
            var start = new MotorState(new Vector3(5f, 0f, 0f), true);

            foreach (var bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                var intent = new MoveIntent(new Vector3(bad, 0f, 1f), false);
                var result = UnitMotor.Step(start, intent, settings, Grounded, 0.1f);
                Assert.AreEqual(1f, result.Velocity.X, Tolerance, $"x={bad}");
                Assert.AreEqual(0f, result.Velocity.Z, Tolerance, $"x={bad}");
            }

            // Y의 NaN은 어차피 무시되므로 수평 이동에 영향이 없다.
            var yNaN = UnitMotor.Step(new MotorState(Vector3.Zero, true), new MoveIntent(new Vector3(1f, float.NaN, 0f),
                false), settings, Grounded, 0.1f);
            Assert.AreEqual(5f, yNaN.Velocity.X, Tolerance);
        }

        [Test]
        public void NonFiniteStateVelocity_IsTreatedAsZero()
        {
            var settings = Settings();
            var broken = new MotorState(new Vector3(float.NaN, float.PositiveInfinity, float.NegativeInfinity), false);

            var inAir = UnitMotor.Step(broken, MoveIntent.None, settings, Airborne, 0.1f);
            Assert.AreEqual(new Vector3(0f, -2f, 0f), inAir.Velocity);

            var onGround = UnitMotor.Step(broken, Move(1f, 0f), settings, Grounded, 0.1f);
            Assert.AreEqual(5f, onGround.Velocity.X, Tolerance);
            Assert.AreEqual(0f, onGround.Velocity.Y);
            Assert.AreEqual(0f, onGround.Velocity.Z);
            Assert.IsTrue(onGround.IsGrounded);
        }

        [Test]
        public void SpeedMultiplier_ScalesMaxSpeedOnly()
        {
            var settings = Settings();

            var slowed = Run(new MotorState(Vector3.Zero, true), Move(1f, 0f), settings, 120, Grounded, 0.5f);
            Assert.AreEqual(2.75f, slowed.Velocity.X, Tolerance);

            // 가속 율은 그대로다.
            var firstStep = UnitMotor.Step(new MotorState(Vector3.Zero, true), Move(1f, 0f), settings, Grounded, 0.01f,
                2f);
            Assert.AreEqual(0.5f, firstStep.Velocity.X, Tolerance);
        }

        [Test]
        public void SpeedMultiplier_NegativeIsZero_NonFiniteIsOne()
        {
            var settings = Settings();
            var start = new MotorState(Vector3.Zero, true);

            Assert.AreEqual(0f, Run(start, Move(1f, 0f), settings, 60, Grounded, -1f).Velocity.X, Tolerance);
            Assert.AreEqual(5.5f, Run(start, Move(1f, 0f), settings, 120, Grounded, float.NaN).Velocity.X, Tolerance);
            Assert.AreEqual(5.5f, Run(start, Move(1f, 0f), settings, 120, Grounded, float.PositiveInfinity).Velocity.X,
                Tolerance);
        }

        [Test]
        public void SameRules_DifferentSettings_EachReachOwnMaxSpeed()
        {
            var player = Settings(maxSpeed: 5.5f);
            var enemy = Settings(maxSpeed: 3.5f);
            var intent = Move(0f, 1f);

            var playerState = Run(new MotorState(Vector3.Zero, true), intent, player, 120, Grounded);
            var enemyState = Run(new MotorState(Vector3.Zero, true), intent, enemy, 120, Grounded);

            Assert.AreEqual(5.5f, playerState.Velocity.Z, Tolerance);
            Assert.AreEqual(3.5f, enemyState.Velocity.Z, Tolerance);

            // 같은 가속 율이므로 첫 스텝은 똑같다.
            var playerFirst = UnitMotor.Step(new MotorState(Vector3.Zero, true), intent, player, Grounded, Dt);
            var enemyFirst = UnitMotor.Step(new MotorState(Vector3.Zero, true), intent, enemy, Grounded, Dt);
            Assert.AreEqual(playerFirst.Velocity, enemyFirst.Velocity);
        }

        private static MoveIntent Crouch(float x, float z, bool jump = false)
        {
            return new MoveIntent(new Vector3(x, 0f, z), jump, crouch: true);
        }

        [Test]
        public void Crouch_HalvesMaxSpeed_AndReleasingRestores()
        {
            var settings = Settings();
            var crouched = Run(new MotorState(Vector3.Zero, true), Crouch(1f, 0f), settings, 120, Grounded);

            Assert.IsTrue(crouched.IsCrouched);
            Assert.AreEqual(5.5f * 0.5f, crouched.Velocity.X, Tolerance);

            var standing = Run(crouched, Move(1f, 0f), settings, 120, Grounded);
            Assert.IsFalse(standing.IsCrouched);
            Assert.AreEqual(5.5f, standing.Velocity.X, Tolerance);
        }

        [Test]
        public void Crouch_StacksWithSpeedMultiplier()
        {
            var settings = Settings();
            var state = Run(new MotorState(Vector3.Zero, true), Crouch(0f, 1f), settings, 120, Grounded, 1.2f);

            Assert.AreEqual(5.5f * 1.2f * 0.5f, state.Velocity.Z, Tolerance);

            // 돌진처럼 배율이 0이면 앉아 있어도 0이다.
            var stopped = Run(state, Crouch(0f, 1f), settings, 120, Grounded, 0f);
            Assert.AreEqual(0f, stopped.Velocity.Z, Tolerance);
            Assert.IsTrue(stopped.IsCrouched);
        }

        [Test]
        public void Crouch_UsesSettingsMultiplier()
        {
            var settings = new MotorSettings(4f, 50f, 40f, 0.3f, 20f, 7f, 30f, crouchSpeedMultiplier: 0.25f);
            var state = Run(new MotorState(Vector3.Zero, true), Crouch(1f, 0f), settings, 120, Grounded);

            Assert.AreEqual(1f, state.Velocity.X, Tolerance);
        }

        [Test]
        public void Crouch_ReleasedUnderLowCeiling_StaysCrouchedUntilRoom()
        {
            var settings = Settings();
            var blocked = new GroundInfo(true, canStand: false);
            var state = Run(new MotorState(Vector3.Zero, true), Crouch(1f, 0f), settings, 10, Grounded);

            state = Run(state, Move(1f, 0f), settings, 120, blocked);
            Assert.IsTrue(state.IsCrouched);
            Assert.AreEqual(5.5f * 0.5f, state.Velocity.X, Tolerance);

            state = UnitMotor.Step(state, Move(1f, 0f), settings, Grounded, Dt);
            Assert.IsFalse(state.IsCrouched);
        }

        [Test]
        public void Crouch_CanStandFalseWhileStanding_DoesNotCrouch()
        {
            var state = UnitMotor.Step(new MotorState(Vector3.Zero, true), Move(1f, 0f), Settings(),
                new GroundInfo(true, canStand: false), Dt);

            Assert.IsFalse(state.IsCrouched);
        }

        [Test]
        public void Crouch_InAir_AppliesAndJumpStillWorks()
        {
            var settings = Settings();
            var airborne = UnitMotor.Step(new MotorState(new Vector3(0f, 2f, 0f), false), Crouch(0f, 0f), settings,
                Airborne, Dt);
            Assert.IsTrue(airborne.IsCrouched);
            Assert.IsFalse(airborne.IsGrounded);

            var jumped = UnitMotor.Step(new MotorState(Vector3.Zero, true), Crouch(0f, 0f, jump: true), settings,
                Grounded, Dt);
            Assert.IsTrue(jumped.IsCrouched);
            Assert.Greater(jumped.Velocity.Y, 0f);
        }

        [Test]
        public void Crouch_DefaultsAreStandingAndNoBlock()
        {
            Assert.IsFalse(MoveIntent.None.Crouch);
            Assert.IsFalse(new MoveIntent(Vector3.Zero, false).Crouch);
            Assert.IsFalse(new MotorState(Vector3.Zero, true).IsCrouched);
            Assert.IsTrue(default(GroundInfo).CanStand);
            Assert.IsTrue(new GroundInfo(true).CanStand);
        }

        [Test]
        public void ZeroDt_KeepsCrouchState()
        {
            var state = new MotorState(Vector3.Zero, true, isCrouched: true);

            Assert.IsTrue(UnitMotor.Step(state, Move(1f, 0f), Settings(), Grounded, 0f).IsCrouched);
        }

        [Test]
        public void NullSettings_Throws()
        {
            Assert.Throws<System.ArgumentNullException>(() =>
                UnitMotor.Step(new MotorState(Vector3.Zero, true), MoveIntent.None, null, Grounded, Dt));
        }
    }
}
