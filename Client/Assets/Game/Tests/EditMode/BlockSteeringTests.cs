using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class BlockSteeringTests
    {
        private const float Dt = 1f / 60f;
        private const float Tolerance = 1e-4f;
        private const float SelfRadius = 0.5f;

        private static readonly Vector3 Forward = new Vector3(0f, 0f, 1f);

        private static BlockSteeringSettings Settings(float lookAhead = 2f, float sideHoldTime = 0.5f,
            float clearance = 0.2f)
        {
            return new BlockSteeringSettings(lookAhead, sideHoldTime, clearance);
        }

        private static Blocker[] One(float x, float z, float radius = 0.5f)
        {
            return new[] { new Blocker(new Vector3(x, 0f, z), radius) };
        }

        private static Vector3 Steer(Vector3 desired, IReadOnlyList<Blocker> blockers, bool preferLeft = false)
        {
            return BlockSteering.Steer(desired, SelfRadius, blockers, Settings(), BlockSteeringState.None, Dt,
                preferLeft, out _);
        }

        private static Vector3 Steer(Vector3 desired, IReadOnlyList<Blocker> blockers, BlockSteeringState state,
            float dt, out BlockSteeringState next, bool preferLeft = false, BlockSteeringSettings settings = null)
        {
            return BlockSteering.Steer(desired, SelfRadius, blockers, settings ?? Settings(), state, dt, preferLeft,
                out next);
        }

        /// <summary>f에 대한 오른쪽 성분. 양수면 오른쪽, 음수면 왼쪽.</summary>
        private static float RightComponent(Vector3 result, Vector3 forward)
        {
            var f = Vector3.Normalize(new Vector3(forward.X, 0f, forward.Z));
            return result.X * f.Z - result.Z * f.X;
        }

        private static void AssertUnitHorizontal(Vector3 v)
        {
            Assert.AreEqual(0f, v.Y);
            Assert.AreEqual(1f, v.Length(), Tolerance);
        }

        [Test]
        public void NoBlockers_ReturnsDesiredDirection()
        {
            var result = Steer(new Vector3(0f, 0f, 3f), Array.Empty<Blocker>());

            Assert.AreEqual(Forward, result);
        }

        [Test]
        public void NullBlockers_TreatedAsEmpty()
        {
            var result = Steer(Forward, null, BlockSteeringState.None, Dt, out var next);

            Assert.AreEqual(Forward, result);
            Assert.AreEqual(BlockSide.None, next.Side);
        }

        [Test]
        public void HeadOn_PreferLeft_GoesLeft()
        {
            var result = Steer(Forward, One(0f, 2f), BlockSteeringState.None, Dt, out var next, preferLeft: true);

            Assert.Less(result.X, 0f);
            Assert.Greater(result.Z, 0f);
            Assert.AreEqual(BlockSide.Left, next.Side);
            Assert.AreEqual(0.5f, next.HoldRemaining, Tolerance);
        }

        [Test]
        public void HeadOn_PreferRight_GoesRight()
        {
            var result = Steer(Forward, One(0f, 2f), BlockSteeringState.None, Dt, out var next, preferLeft: false);

            Assert.Greater(result.X, 0f);
            Assert.AreEqual(BlockSide.Right, next.Side);
        }

        [Test]
        public void BlockerLeftOfCenter_GoesRight()
        {
            var result = Steer(Forward, One(-0.3f, 2f), BlockSteeringState.None, Dt, out var next, preferLeft: true);

            Assert.Greater(result.X, 0f);
            Assert.AreEqual(BlockSide.Right, next.Side);
        }

        [Test]
        public void BlockerRightOfCenter_GoesLeft()
        {
            var result = Steer(Forward, One(0.3f, 2f), BlockSteeringState.None, Dt, out var next, preferLeft: false);

            Assert.Less(result.X, 0f);
            Assert.AreEqual(BlockSide.Left, next.Side);
        }

        [Test]
        public void BlockerBehind_Ignored()
        {
            Assert.AreEqual(Forward, Steer(Forward, One(0f, -1f)));
            Assert.AreEqual(Forward, Steer(Forward, One(0.5f, 0f)));
        }

        [Test]
        public void BlockerBeyondLookAhead_Ignored()
        {
            // 틈 = 3.1 - 0.5 - 0.5 = 2.1 > 2.
            Assert.AreEqual(Forward, Steer(Forward, One(0f, 3.1f)));
        }

        [Test]
        public void BlockerOutsidePathWidth_Ignored()
        {
            // 경로 폭 = 0.5 + 0.5 + 0.2 = 1.2.
            Assert.AreEqual(Forward, Steer(Forward, One(1.2f, 1.5f)));
            Assert.AreEqual(Forward, Steer(Forward, One(-1.5f, 1.5f)));
            Assert.AreNotEqual(Forward, Steer(Forward, One(1.1f, 1.5f)));
        }

        [Test]
        public void MultipleBlockers_UsesClosest()
        {
            // 가까운 것은 오른쪽(+X)에 있으므로 왼쪽으로. 먼 것은 왼쪽에 있지만 무시된다.
            var blockers = new[]
            {
                new Blocker(new Vector3(-0.3f, 0f, 2.5f), 0.5f),
                new Blocker(new Vector3(0.3f, 0f, 1.5f), 0.5f),
            };

            Steer(Forward, blockers, BlockSteeringState.None, Dt, out var next);

            Assert.AreEqual(BlockSide.Left, next.Side);
        }

        [Test]
        public void SideHeld_WhileHoldTimeRemains_EvenIfBlockerShifts()
        {
            var state = BlockSteeringState.None;
            Steer(Forward, One(-0.1f, 2f), state, Dt, out state);
            Assert.AreEqual(BlockSide.Right, state.Side);

            // 막는 것이 반대편(오른쪽)으로 살짝 옮겨도 유지 시간 동안은 오른쪽이다.
            for (var i = 0; i < 20; i++)
            {
                var result = Steer(Forward, One(0.1f, 2f), state, Dt, out state);
                Assert.AreEqual(BlockSide.Right, state.Side);
                Assert.Greater(result.X, 0f);
            }
        }

        [Test]
        public void SideRechosen_AfterHoldTimeEnds()
        {
            var state = BlockSteeringState.None;
            Steer(Forward, One(-0.1f, 2f), state, Dt, out state);
            Assert.AreEqual(BlockSide.Right, state.Side);

            Steer(Forward, One(0.1f, 2f), state, 0.3f, out state);
            Assert.AreEqual(BlockSide.Right, state.Side);
            Assert.AreEqual(0.2f, state.HoldRemaining, Tolerance);

            var result = Steer(Forward, One(0.1f, 2f), state, 0.3f, out state);
            Assert.AreEqual(BlockSide.Left, state.Side);
            Assert.AreEqual(0.5f, state.HoldRemaining, Tolerance);
            Assert.Less(result.X, 0f);
        }

        [Test]
        public void ZeroHoldTime_RechoosesEveryStep()
        {
            var settings = Settings(sideHoldTime: 0f);
            var state = BlockSteeringState.None;
            Steer(Forward, One(-0.1f, 2f), state, Dt, out state, settings: settings);
            Assert.AreEqual(BlockSide.Right, state.Side);

            Steer(Forward, One(0.1f, 2f), state, Dt, out state, settings: settings);
            Assert.AreEqual(BlockSide.Left, state.Side);
        }

        [Test]
        public void BlockerGone_ReturnsToDesired_AndForgetsSideAfterHold()
        {
            var state = BlockSteeringState.None;
            Steer(Forward, One(0f, 2f), state, Dt, out state);
            Assert.AreEqual(BlockSide.Right, state.Side);

            var result = Steer(Forward, Array.Empty<Blocker>(), state, Dt, out state);
            Assert.AreEqual(Forward, result);
            Assert.AreEqual(BlockSide.Right, state.Side);

            result = Steer(Forward, Array.Empty<Blocker>(), state, 1f, out state);
            Assert.AreEqual(Forward, result);
            Assert.AreEqual(BlockSide.None, state.Side);
            Assert.AreEqual(0f, state.HoldRemaining);
        }

        [Test]
        public void Result_AlwaysUnitLength_AndNeverBackward()
        {
            for (var angle = 0; angle < 360; angle += 15)
            {
                var radians = angle * MathF.PI / 180f;
                var desired = new Vector3(MathF.Sin(radians), 0f, MathF.Cos(radians));
                for (var bx = -2f; bx <= 2f; bx += 0.25f)
                {
                    for (var bz = -2f; bz <= 3f; bz += 0.25f)
                    {
                        var result = Steer(desired, One(bx, bz));
                        AssertUnitHorizontal(result);
                        Assert.GreaterOrEqual(Vector3.Dot(result, desired), -Tolerance);
                    }
                }
            }
        }

        [Test]
        public void Closer_TurnsMore()
        {
            var previousSide = 0f;
            for (var z = 3f; z >= 0.6f; z -= 0.2f)
            {
                var sideAmount = Steer(Forward, One(0f, z)).X;
                Assert.GreaterOrEqual(sideAmount, previousSide);
                previousSide = sideAmount;
            }

            Assert.Greater(Steer(Forward, One(0f, 1.2f)).X, Steer(Forward, One(0f, 2.5f)).X);
        }

        [Test]
        public void Overlapping_GoesFullySideways()
        {
            var result = Steer(Forward, One(0f, 0.8f));

            Assert.AreEqual(1f, result.X, Tolerance);
            Assert.AreEqual(0f, result.Z, Tolerance);
        }

        [Test]
        public void ZeroDesired_ReturnsZero()
        {
            var result = Steer(Vector3.Zero, One(0f, 2f), BlockSteeringState.None, Dt, out var next);

            Assert.AreEqual(Vector3.Zero, result);
            Assert.AreEqual(BlockSide.None, next.Side);

            // 위로만 향하는 방향도 수평으로는 0이다.
            Assert.AreEqual(Vector3.Zero, Steer(new Vector3(0f, 5f, 0f), One(0f, 2f)));
        }

        [Test]
        public void NonFiniteDesired_ReturnsZero()
        {
            Assert.AreEqual(Vector3.Zero, Steer(new Vector3(float.NaN, 0f, 1f), One(0f, 2f)));
            Assert.AreEqual(Vector3.Zero, Steer(new Vector3(0f, 0f, float.PositiveInfinity), One(0f, 2f)));
        }

        [Test]
        public void HugeDesired_StillUnit()
        {
            var result = Steer(new Vector3(float.MaxValue, 0f, float.MaxValue), Array.Empty<Blocker>());

            AssertUnitHorizontal(result);
            Assert.AreEqual(result.X, result.Z, Tolerance);
        }

        [Test]
        public void BrokenBlockers_Ignored()
        {
            var blockers = new[]
            {
                new Blocker(new Vector3(float.NaN, 0f, 1.5f), 0.5f),
                new Blocker(new Vector3(0f, 0f, float.PositiveInfinity), 0.5f),
                new Blocker(new Vector3(0f, 0f, 1.5f), float.NaN),
                new Blocker(new Vector3(0f, 0f, 1.5f), float.PositiveInfinity),
                new Blocker(new Vector3(0f, 0f, 1.5f), -1f),
            };

            var result = Steer(Forward, blockers, BlockSteeringState.None, Dt, out var next);

            Assert.AreEqual(Forward, result);
            Assert.AreEqual(BlockSide.None, next.Side);
        }

        [Test]
        public void BrokenSelfRadius_TreatedAsZero()
        {
            foreach (var radius in new[] { float.NaN, float.PositiveInfinity, -1f })
            {
                var result = BlockSteering.Steer(Forward, radius, One(0f, 2f), Settings(), BlockSteeringState.None,
                    Dt, false, out _);
                AssertUnitHorizontal(result);
                Assert.Greater(result.X, 0f);
            }
        }

        [Test]
        public void BrokenState_TreatedAsNone()
        {
            var broken = new BlockSteeringState(BlockSide.Left, float.NaN);
            Steer(Forward, One(-0.3f, 2f), broken, Dt, out var next);
            Assert.AreEqual(BlockSide.Right, next.Side);

            var unknownSide = new BlockSteeringState((BlockSide)42, 10f);
            Steer(Forward, One(-0.3f, 2f), unknownSide, Dt, out next);
            Assert.AreEqual(BlockSide.Right, next.Side);
        }

        [Test]
        public void InvalidDt_KeepsState_ButStillSteers()
        {
            var held = new BlockSteeringState(BlockSide.Left, 0.3f);
            foreach (var dt in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            {
                var result = Steer(Forward, One(-0.3f, 2f), held, dt, out var next);
                Assert.AreEqual(held.Side, next.Side);
                Assert.AreEqual(held.HoldRemaining, next.HoldRemaining);
                Assert.Less(result.X, 0f);

                // 고른 쪽이 없어도 방향은 고르지만 상태는 그대로다.
                result = Steer(Forward, One(-0.3f, 2f), BlockSteeringState.None, dt, out next);
                Assert.AreEqual(BlockSide.None, next.Side);
                Assert.Greater(result.X, 0f);
            }
        }

        [Test]
        public void DesiredPlusX_RightIsMinusZ()
        {
            var desired = new Vector3(1f, 0f, 0f);

            // 원하는 방향이 +X면 왼쪽은 +Z. 막는 것이 왼쪽에 있으므로 오른쪽(-Z)으로.
            var result = Steer(desired, One(2f, 0.3f), BlockSteeringState.None, Dt, out var next);

            Assert.AreEqual(BlockSide.Right, next.Side);
            Assert.Less(result.Z, 0f);
            Assert.Greater(result.X, 0f);
        }

        [Test]
        public void DiagonalDesired_SidesMatch()
        {
            var desired = new Vector3(1f, 0f, 1f);

            // 정확히 대각선 위의 막는 것은 정면이다.
            var result = Steer(desired, One(1.5f, 1.5f), BlockSteeringState.None, Dt, out var next, preferLeft: true);
            Assert.AreEqual(BlockSide.Left, next.Side);
            Assert.Less(RightComponent(result, desired), 0f);

            // 오른쪽은 (1, 0, -1) 방향. 그쪽으로 살짝 치우친 막는 것이면 왼쪽으로.
            result = Steer(desired, One(1.7f, 1.3f), BlockSteeringState.None, Dt, out next);
            Assert.AreEqual(BlockSide.Left, next.Side);
            Assert.Less(RightComponent(result, desired), 0f);

            result = Steer(desired, One(1.3f, 1.7f), BlockSteeringState.None, Dt, out next, preferLeft: true);
            Assert.AreEqual(BlockSide.Right, next.Side);
            Assert.Greater(RightComponent(result, desired), 0f);
        }

        [Test]
        public void YComponents_Ignored()
        {
            var flat = Steer(Forward, One(0.3f, 2f));
            var tilted = Steer(new Vector3(0f, 7f, 1f), new[] { new Blocker(new Vector3(0.3f, -4f, 2f), 0.5f) });

            Assert.AreEqual(flat, tilted);
            Assert.AreEqual(0f, tilted.Y);
        }

        [Test]
        public void Settings_RejectInvalidValues()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new BlockSteeringSettings(0f, 0.5f, 0.2f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BlockSteeringSettings(float.NaN, 0.5f, 0.2f));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new BlockSteeringSettings(float.PositiveInfinity, 0.5f, 0.2f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BlockSteeringSettings(2f, -0.1f, 0.2f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BlockSteeringSettings(2f, float.NaN, 0.2f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new BlockSteeringSettings(2f, 0.5f, -0.1f));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new BlockSteeringSettings(2f, 0.5f, float.PositiveInfinity));
            Assert.DoesNotThrow(() => new BlockSteeringSettings(2f, 0f, 0f));
        }

        [Test]
        public void NullSettings_Throws()
        {
            Assert.Throws<ArgumentNullException>(() =>
                BlockSteering.Steer(Forward, SelfRadius, null, null, BlockSteeringState.None, Dt, false, out _));
        }

        [Test]
        public void Simulation_WalksAroundBlockerInPath_AndReachesTarget()
        {
            const float speed = 3f;
            const float blockerRadius = 0.5f;
            var settings = Settings();
            var target = new Vector3(0f, 0f, 8f);
            var blockerPosition = new Vector3(0f, 0f, 4f);
            var position = Vector3.Zero;
            var state = BlockSteeringState.None;
            var blockers = new Blocker[1];
            var minDistance = float.MaxValue;
            var maxSideOffset = 0f;
            var reached = false;

            for (var i = 0; i < 600; i++)
            {
                var toTarget = target - position;
                if (toTarget.Length() < 0.1f)
                {
                    reached = true;
                    break;
                }

                blockers[0] = new Blocker(blockerPosition - position, blockerRadius);
                var direction = BlockSteering.Steer(toTarget, SelfRadius, blockers, settings, state, Dt, true,
                    out state);
                var stepLength = MathF.Min(speed * Dt, toTarget.Length());
                position += direction * stepLength;

                minDistance = MathF.Min(minDistance, Vector3.Distance(position, blockerPosition));
                maxSideOffset = MathF.Max(maxSideOffset, MathF.Abs(position.X));
            }

            Assert.IsTrue(reached, $"목표에 닿지 못함. 마지막 위치 {position}");
            Assert.GreaterOrEqual(minDistance, SelfRadius + blockerRadius,
                "막는 것과 겹침");
            Assert.Greater(maxSideOffset, 0.5f, "옆으로 돌아가지 않음");
        }
    }
}
