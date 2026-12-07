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

        // ---- 옆 겹침 반영 ----

        [Test]
        public void SideBySide_NotOverlapping_KeepsMostlyForward()
        {
            // 경로 폭 1.2, 몸 겹침 경계 1.0. 옆으로 1.0 이상 떨어진 것은 앞쪽 틈이 음수여도 거의 꺾지 않는다.
            foreach (var lateral in new[] { 1.0f, 1.1f, -1.0f, -1.15f })
            {
                var result = Steer(Forward, One(lateral, 0.1f), BlockSteeringState.None, Dt, out _);
                AssertUnitHorizontal(result);
                Assert.Greater(result.Z, 0.97f, $"lateral {lateral}");
            }
        }

        [Test]
        public void ForwardComponent_PositiveUnlessHeadOnContact()
        {
            // 정면이 아니면 겹쳐 있어도 앞 성분이 남는다. 정면에서 틈이 0 이하일 때만 완전히 옆이다.
            Assert.Greater(Steer(Forward, One(0.05f, 0.9f)).Z, 0f);
            Assert.Greater(Steer(Forward, One(0f, 1.01f)).Z, 0f);
            Assert.AreEqual(0f, Steer(Forward, One(0f, 1f)).Z, Tolerance);
        }

        [Test]
        public void TurnStrength_ContinuousAtPathWidthEdge()
        {
            // 경로 폭(1.2) 바로 안쪽에서는 거의 원하는 방향이고, 폭 밖에서는 정확히 원하는 방향이다.
            var inside = Steer(Forward, One(1.199f, 0.5f));
            Assert.AreEqual(0f, inside.X, 1e-2f);
            Assert.AreEqual(Forward, Steer(Forward, One(1.2f, 0.5f)));

            // 옆 거리가 줄수록 더 꺾는다.
            var previous = 0f;
            for (var lateral = 1.19f; lateral >= 0.01f; lateral -= 0.1f)
            {
                var turn = MathF.Abs(Steer(Forward, One(lateral, 1.2f)).X);
                Assert.GreaterOrEqual(turn, previous - Tolerance, $"lateral {lateral}");
                previous = turn;
            }
        }

        [Test]
        public void NoTurn_DoesNotLockSide()
        {
            // 틈이 정확히 LookAhead(2)면 가중치가 0이다. 꺾지 않는 것으로 쪽을 잠그지 않는다.
            var result = Steer(Forward, One(0f, 3f), BlockSteeringState.None, Dt, out var next);

            Assert.AreEqual(Forward, result);
            Assert.AreEqual(BlockSide.None, next.Side);

            // 경로 폭 경계에 있는 것도 같다.
            Steer(Forward, One(1.2f, 1f), BlockSteeringState.None, Dt, out next);
            Assert.AreEqual(BlockSide.None, next.Side);
        }

        [Test]
        public void FrontBlocker_ChosenOverFlankBlocker()
        {
            // 정면에서 조금 오른쪽(+X)에 있는 것은 왼쪽으로 비키게 한다. 왼쪽 옆구리에 붙은 것(앞쪽 틈은 더 작다)은
            // 몸이 겹치지 않으므로 기준이 되지 않는다. 둘 사이 빈 폭(약 1.5)은 자기 지름(1.3)보다 넓어 지나갈 수 있다.
            var blockers = new[]
            {
                new Blocker(new Vector3(-1.35f, 0f, 0.2f), 0.65f),
                new Blocker(new Vector3(0.1f, 0f, 2.6f), 0.65f),
            };

            foreach (var order in new[] { blockers, new[] { blockers[1], blockers[0] } })
            {
                var result = BlockSteering.Steer(Forward, 0.65f, order, Settings(), BlockSteeringState.None, Dt,
                    false, out var next);
                Assert.AreEqual(BlockSide.Left, next.Side);
                Assert.Less(result.X, 0f);
            }
        }

        [Test]
        public void FlankAndFrontWithNarrowGap_GoesAroundOutside()
        {
            // 위와 같지만 앞의 것이 가까워 옆구리의 것과의 빈 폭(약 0.72)이 자기 지름(1.3)보다 좁다.
            // 그 틈(왼쪽)으로 들어가지 않고 둘을 한 덩어리로 보아 덜 돌아도 되는 오른쪽 바깥으로 간다.
            var blockers = new[]
            {
                new Blocker(new Vector3(-1.35f, 0f, 0.2f), 0.65f),
                new Blocker(new Vector3(0.1f, 0f, 1.6f), 0.65f),
            };

            foreach (var order in new[] { blockers, new[] { blockers[1], blockers[0] } })
            {
                var result = BlockSteering.Steer(Forward, 0.65f, order, Settings(), BlockSteeringState.None, Dt,
                    false, out var next);
                Assert.AreEqual(BlockSide.Right, next.Side);
                Assert.Greater(result.X, 0f);
            }
        }

        [TestCase(-0.3f, BlockSide.Left)]
        [TestCase(0.3f, BlockSide.Right)]
        public void TwoUnitsWithNarrowGap_GoesToNearerOutside(float selfX, BlockSide expected)
        {
            // 중심 간격 2(빈 폭 0.7 < 지름 1.3)로 나란히 선 둘. 가운데보다 왼쪽에 있으면 왼쪽 바깥, 오른쪽이면 오른쪽 바깥.
            // 가까운 쪽의 막는 것만 보면 반대(틈 쪽)로 꺾었을 입력이다. 순서를 바꿔도 같다.
            var left = new Blocker(new Vector3(-1f - selfX, 0f, 1.5f), SimRadius);
            var right = new Blocker(new Vector3(1f - selfX, 0f, 1.5f), SimRadius);

            foreach (var preferLeft in new[] { true, false })
            {
                foreach (var order in new[] { new[] { left, right }, new[] { right, left } })
                {
                    BlockSteering.Steer(Forward, SimRadius, order, Settings(), BlockSteeringState.None, Dt, preferLeft,
                        out var next);
                    Assert.AreEqual(expected, next.Side, $"preferLeft {preferLeft}");
                }
            }
        }

        [Test]
        public void EqualBlockers_ChoiceDoesNotDependOnOrder()
        {
            // 좌우 대칭으로 똑같이 막으면 preferLeftOnTie 쪽으로 비킨다. 입력 순서를 바꿔도 같다.
            var left = new Blocker(new Vector3(-0.4f, 0f, 1.5f), 0.5f);
            var right = new Blocker(new Vector3(0.4f, 0f, 1.5f), 0.5f);

            foreach (var preferLeft in new[] { true, false })
            {
                var a = BlockSteering.Steer(Forward, SelfRadius, new[] { left, right }, Settings(),
                    BlockSteeringState.None, Dt, preferLeft, out var nextA);
                var b = BlockSteering.Steer(Forward, SelfRadius, new[] { right, left }, Settings(),
                    BlockSteeringState.None, Dt, preferLeft, out var nextB);

                Assert.AreEqual(a, b);
                Assert.AreEqual(nextA.Side, nextB.Side);
                Assert.AreEqual(preferLeft ? BlockSide.Left : BlockSide.Right, nextA.Side);
            }
        }

        [Test]
        public void HeldSideTowardBlocker_NeverGoesBackward()
        {
            // 오른쪽을 유지 중인데 막는 것이 오른쪽에 있어도 뒤로 가지 않는다.
            var held = new BlockSteeringState(BlockSide.Right, 0.4f);
            foreach (var position in new[] { new Vector3(0.5f, 0f, 1.2f), new Vector3(0.3f, 0f, 0.8f),
                         new Vector3(0.9f, 0f, 0.2f) })
            {
                var result = Steer(Forward, new[] { new Blocker(position, 0.5f) }, held, Dt, out var next);
                Assert.AreEqual(BlockSide.Right, next.Side);
                Assert.Greater(result.X, 0f);
                Assert.GreaterOrEqual(result.Z, 0f);
                AssertUnitHorizontal(result);
            }
        }

        // ---- 쪽 힌트 ----

        [Test]
        public void BlockedSideHint_PicksOtherSide()
        {
            // 막는 것이 살짝 왼쪽이라 원래는 오른쪽. 오른쪽이 막혔으면 왼쪽.
            var result = BlockSteering.Steer(Forward, SelfRadius, One(-0.2f, 2f), Settings(), BlockSteeringState.None,
                Dt, false, false, true, out var next);
            Assert.AreEqual(BlockSide.Left, next.Side);
            Assert.Less(result.X, 0f);

            // 정면이고 왼쪽을 선호해도 왼쪽이 막혔으면 오른쪽.
            BlockSteering.Steer(Forward, SelfRadius, One(0f, 2f), Settings(), BlockSteeringState.None, Dt, true, true,
                false, out next);
            Assert.AreEqual(BlockSide.Right, next.Side);
        }

        [Test]
        public void BlockedSideHint_IgnoredWhenOtherSideAlsoBlockedOrNotChosen()
        {
            BlockSteering.Steer(Forward, SelfRadius, One(-0.2f, 2f), Settings(), BlockSteeringState.None, Dt, false,
                true, true, out var next);
            Assert.AreEqual(BlockSide.Right, next.Side);

            // 고르려는 쪽이 열려 있으면 반대쪽 힌트는 상관없다.
            BlockSteering.Steer(Forward, SelfRadius, One(-0.2f, 2f), Settings(), BlockSteeringState.None, Dt, false,
                true, false, out next);
            Assert.AreEqual(BlockSide.Right, next.Side);
        }

        [Test]
        public void BlockedSideHint_SwitchesHeldSideToOpenSideImmediately()
        {
            // 오른쪽을 0.3초 더 유지해야 하지만 오른쪽에 벽이 새로 감지되고 왼쪽은 열려 있으면 바로 왼쪽으로 바꾼다.
            var state = new BlockSteeringState(BlockSide.Right, 0.3f);
            var result = BlockSteering.Steer(Forward, SelfRadius, One(-0.2f, 2f), Settings(), state, 0.1f, false,
                false, true, out state);
            Assert.AreEqual(BlockSide.Left, state.Side);
            Assert.AreEqual(0.5f, state.HoldRemaining, Tolerance);
            Assert.Less(result.X, 0f);

            // 바꾼 쪽은 막는 것이 옮겨도 유지 시간 동안 그대로다.
            BlockSteering.Steer(Forward, SelfRadius, One(0.2f, 2f), Settings(), state, 0.1f, false, false, false,
                out state);
            Assert.AreEqual(BlockSide.Left, state.Side);
        }

        [Test]
        public void BlockedSideHint_KeepsHeldSide_WhenBothBlockedOrHeldSideOpen()
        {
            // 양쪽 다 막혔으면 힌트가 도움이 안 되므로 유지한다.
            var state = new BlockSteeringState(BlockSide.Right, 0.3f);
            BlockSteering.Steer(Forward, SelfRadius, One(-0.2f, 2f), Settings(), state, 0.1f, false, true, true,
                out state);
            Assert.AreEqual(BlockSide.Right, state.Side);
            Assert.AreEqual(0.2f, state.HoldRemaining, Tolerance);

            // 반대쪽만 막혔으면 유지 중인 쪽은 그대로다.
            BlockSteering.Steer(Forward, SelfRadius, One(-0.2f, 2f), Settings(), state, 0.1f, false, true, false,
                out state);
            Assert.AreEqual(BlockSide.Right, state.Side);
            Assert.AreEqual(0.1f, state.HoldRemaining, Tolerance);
        }

        // ---- 시뮬레이션(원끼리 겹치지 않게 밀어내는 단순화) ----

        private const float SimRadius = 0.65f;
        private const float SimSpeed = 3.5f;

        /// <summary>mover를 각 원 밖으로 밀어낸다(수평). 몇 번 반복해 두 원 사이에 끼어도 수렴하게 한다.</summary>
        private static Vector3 PushOut(Vector3 mover, float moverRadius, Vector3[] others, float[] radii)
        {
            for (var iteration = 0; iteration < 4; iteration++)
            {
                for (var k = 0; k < others.Length; k++)
                {
                    var offset = mover - others[k];
                    offset.Y = 0f;
                    var distance = offset.Length();
                    var minimum = moverRadius + radii[k];
                    if (distance < minimum && distance > 1e-6f)
                    {
                        mover = others[k] + offset / distance * minimum;
                    }
                }
            }

            return mover;
        }

        [TestCase(2.6f, 0f, true)]
        [TestCase(2.6f, 0.3f, false)]
        [TestCase(2.6f, -0.6f, true)]
        [TestCase(2.8f, 0f, false)]
        [TestCase(2.8f, 0.6f, true)]
        [TestCase(2.95f, 0.2f, false)]
        [TestCase(2.95f, -0.35f, true)]
        [TestCase(3.1f, 0f, true)]
        [TestCase(3.1f, 0.6f, false)]
        public void Simulation_PassesBetweenTwoStandingUnits(float spacing, float startX, bool preferLeft)
        {
            // 중심 간격 spacing으로 선 두 유닛(반지름 0.65) 사이로 같은 크기의 유닛이 지나간다(몸 지름 1.3이라 들어간다).
            var others = new[] { new Vector3(-spacing / 2f, 0f, 0f), new Vector3(spacing / 2f, 0f, 0f) };
            var radii = new[] { SimRadius, SimRadius };
            var target = new Vector3(0f, 0f, 6f);
            var position = new Vector3(startX, 0f, -4f);
            var state = BlockSteeringState.None;
            var blockers = new Blocker[2];
            var passed = false;

            // 3초 = 직진으로 걸리는 시간(약 1.6초)의 두 배 가까이.
            for (var i = 0; i < 180; i++)
            {
                for (var k = 0; k < others.Length; k++)
                {
                    blockers[k] = new Blocker(others[k] - position, SimRadius);
                }

                var direction = BlockSteering.Steer(target - position, SimRadius, blockers, Settings(), state, Dt,
                    preferLeft, out state);
                Assert.GreaterOrEqual(Vector3.Dot(direction, Vector3.Normalize(target - position)), -Tolerance);
                position = PushOut(position + direction * SimSpeed * Dt, SimRadius, others, radii);
                if (position.Z > 1.5f)
                {
                    passed = true;
                    break;
                }
            }

            Assert.IsTrue(passed, $"사이를 지나가지 못함. 마지막 위치 {position}");
        }

        [TestCase(2f, 0f, true)]
        [TestCase(2f, 0f, false)]
        [TestCase(2f, 0.3f, true)]
        [TestCase(2f, -0.6f, false)]
        [TestCase(2.4f, 0.1f, true)]
        [TestCase(1.6f, -0.2f, false)]
        public void Simulation_GoesAroundOutside_WhenGapBetweenStandingUnitsTooNarrow(float spacing, float startX,
            bool preferLeft)
        {
            // 중심 간격 spacing으로 선 두 유닛(반지름 0.65) 사이 빈 폭이 같은 크기 유닛의 지름(1.3)보다 좁다.
            // 사이로 들어가 끼지 않고 바깥으로 돌아 지나간다.
            var others = new[] { new Vector3(-spacing / 2f, 0f, 0f), new Vector3(spacing / 2f, 0f, 0f) };
            var radii = new[] { SimRadius, SimRadius };
            var target = new Vector3(0f, 0f, 6f);
            var position = new Vector3(startX, 0f, -4f);
            var state = BlockSteeringState.None;
            var blockers = new Blocker[2];
            var passed = false;

            // 5초. 바깥으로 도는 길(약 7m)을 직진 속도로 가는 시간의 두 배 넘게.
            for (var i = 0; i < 300; i++)
            {
                for (var k = 0; k < others.Length; k++)
                {
                    blockers[k] = new Blocker(others[k] - position, SimRadius);
                }

                var direction = BlockSteering.Steer(target - position, SimRadius, blockers, Settings(), state, Dt,
                    preferLeft, out state);
                Assert.GreaterOrEqual(Vector3.Dot(direction, Vector3.Normalize(target - position)), -Tolerance);
                position = PushOut(position + direction * SimSpeed * Dt, SimRadius, others, radii);
                if (position.Z > 1.5f)
                {
                    passed = true;
                    break;
                }
            }

            Assert.IsTrue(passed, $"바깥으로 돌아 지나가지 못함. 마지막 위치 {position}");
        }

        [TestCase(0.2f, true)]
        [TestCase(0f, false)]
        [TestCase(-0.5f, true)]
        public void Simulation_CrowdInFrontOfGate_RearUnitReachesGateWithoutJitter(float startX, bool preferLeft)
        {
            // 거점(z = 1.5인 넓은 면) 앞에 세 유닛이 중심 간격 2로 붙어 섰다(틈은 지름보다 좁다).
            // 뒤에서 온 유닛은 거점의 가장 가까운 점(바로 앞)을 향하고, 사거리 1 안(z ≥ 0.5)에 들면 멈춘다.
            // 뒤로 밀려나지 않고, 쪽을 왔다 갔다 하지 않고 무리의 바깥으로 돌아 거점에 닿는다.
            const float gateZ = 1.5f;
            const float range = 1f;
            var others = new[] { new Vector3(-2f, 0f, 0f), new Vector3(0f, 0f, 0f), new Vector3(2f, 0f, 0f) };
            var radii = new[] { SimRadius, SimRadius, SimRadius };
            var position = new Vector3(startX, 0f, -4f);
            var state = BlockSteeringState.None;
            var blockers = new Blocker[others.Length];
            var reached = false;
            var switches = 0;
            var lastSide = BlockSide.None;

            for (var i = 0; i < 300; i++)
            {
                if (gateZ - position.Z <= range)
                {
                    reached = true;
                    break;
                }

                for (var k = 0; k < others.Length; k++)
                {
                    blockers[k] = new Blocker(others[k] - position, SimRadius);
                }

                var desired = new Vector3(0f, 0f, gateZ - position.Z);
                var direction = BlockSteering.Steer(desired, SimRadius, blockers, Settings(), state, Dt, preferLeft,
                    out state);
                Assert.GreaterOrEqual(direction.Z, -Tolerance, $"{i}번째 스텝에 뒤로 감");
                if (state.Side != BlockSide.None)
                {
                    if (lastSide != BlockSide.None && state.Side != lastSide)
                    {
                        switches++;
                    }

                    lastSide = state.Side;
                }

                var before = position.Z;
                position = PushOut(position + direction * SimSpeed * Dt, SimRadius, others, radii);
                Assert.GreaterOrEqual(position.Z, before - 1e-3f, $"{i}번째 스텝에 밀려남");
            }

            Assert.IsTrue(reached, $"거점에 닿지 못함. 마지막 위치 {position}");
            Assert.AreEqual(0, switches, "비켜 가는 쪽을 바꿈");
        }

        // 런타임(BlockAvoidance)이 막는 것을 훑는 거리를 흉내 낸다. 이보다 먼 유닛은 보이지 않는다.
        private const float SimScanRange = 4.65f;

        [TestCase(5, 1, 0f, true)]
        [TestCase(7, 1, 0.2f, false)]
        [TestCase(9, 1, 0f, false)]
        [TestCase(9, 1, -0.5f, true)]
        [TestCase(9, 2, 0f, true)]
        [TestCase(9, 2, 0.2f, false)]
        public void Simulation_WideCrowdInFrontOfGate_KeepsSide_AndReachesGate(int count, int ranks, float startX,
            bool preferLeft)
        {
            // 거점(z = 1.5) 앞에 중심 간격 2로 count명이 줄을 섰다(ranks = 2면 뒤에 어긋난 줄이 하나 더).
            // 줄이 훑는 거리보다 넓어 한 번에 일부만 보인다. 보이는 끝이 바뀌어도 쪽을 뒤집지 않고 끝까지 돌아 거점에 닿는다.
            const float gateZ = 1.5f;
            const float range = 1f;
            var list = new List<Vector3>();
            for (var k = 0; k < count; k++)
            {
                var x = (k - (count - 1) / 2f) * 2f;
                list.Add(new Vector3(x, 0f, 0f));
                if (ranks == 2 && k < count - 1)
                {
                    list.Add(new Vector3(x + 1f, 0f, -1.5f));
                }
            }

            var others = list.ToArray();
            var radii = new float[others.Length];
            Array.Fill(radii, SimRadius);
            var position = new Vector3(startX, 0f, -6f);
            var state = BlockSteeringState.None;
            var blockers = new List<Blocker>();
            var reached = false;
            var switches = 0;
            var lastSide = BlockSide.None;
            var travel = 0f;

            for (var i = 0; i < 1200; i++)
            {
                if (gateZ - position.Z <= range)
                {
                    reached = true;
                    break;
                }

                blockers.Clear();
                foreach (var other in others)
                {
                    if (Vector3.Distance(other, position) < SimScanRange)
                    {
                        blockers.Add(new Blocker(other - position, SimRadius));
                    }
                }

                var direction = BlockSteering.Steer(new Vector3(0f, 0f, 1f), SimRadius, blockers, Settings(), state,
                    Dt, preferLeft, out state);
                if (state.Side != BlockSide.None)
                {
                    if (lastSide != BlockSide.None && state.Side != lastSide)
                    {
                        switches++;
                    }

                    lastSide = state.Side;
                }

                var moved = PushOut(position + direction * SimSpeed * Dt, SimRadius, others, radii);
                travel += Vector3.Distance(moved, position);
                position = moved;
            }

            Assert.IsTrue(reached, $"거점에 닿지 못함. 마지막 위치 {position}, 이동 {travel}m, 쪽 바꿈 {switches}");
            Assert.AreEqual(0, switches, "비켜 가는 쪽을 바꿈");
            // 줄 끝까지 옆으로(최대 count m 남짓) + 앞으로(약 5.5m)보다 크게 더 걷지 않는다.
            Assert.Less(travel, count + 10f, "왔다 갔다 함");
        }

        [Test]
        public void HintsAlternatingEveryStep_SwitchAtMostTwicePerHoldTime()
        {
            // 좌우 벽 힌트가 매 스텝 번갈아 와도 매 스텝 뒤집히지 않는다. 힌트로 한 번 바꾸면 그 유지 시간(0.5초) 동안은
            // 힌트로 다시 바꾸지 않는다. 그래서 유지 시간마다 많아야 두 번(다시 고를 때 + 힌트) 바뀐다.
            var state = BlockSteeringState.None;
            var lastSide = BlockSide.None;
            var switches = 0;
            for (var i = 0; i < 60; i++)
            {
                var leftBlocked = i % 2 == 0;
                BlockSteering.Steer(Forward, SimRadius, One(-0.2f, 1.8f, SimRadius), Settings(), state, Dt, false,
                    leftBlocked, !leftBlocked, out state);
                if (lastSide != BlockSide.None && state.Side != lastSide)
                {
                    switches++;
                }

                lastSide = state.Side;
            }

            Assert.LessOrEqual(switches, 4, "힌트가 번갈아 올 때 쪽이 계속 뒤집힘");
        }

        [Test]
        public void HintSwitch_ClearedAfterHoldTimeAndByReset()
        {
            // 힌트로 바꾼 표시는 그 유지 시간 동안만 남는다. 상태를 처음으로 되돌리면 지워진다.
            var state = new BlockSteeringState(BlockSide.Right, 0.3f);
            BlockSteering.Steer(Forward, SimRadius, One(-0.2f, 1.8f, SimRadius), Settings(), state, 0.1f, false, false,
                true, out state);
            Assert.AreEqual(BlockSide.Left, state.Side);
            Assert.IsTrue(state.HintSwitched);

            // 유지 시간 안에는 반대쪽 힌트가 와도 그대로다.
            BlockSteering.Steer(Forward, SimRadius, One(-0.2f, 1.8f, SimRadius), Settings(), state, 0.1f, false, true,
                false, out state);
            Assert.AreEqual(BlockSide.Left, state.Side);

            // 유지 시간이 끝나면 표시가 지워지고 다시 고른다(왼쪽이 막혔으므로 오른쪽).
            BlockSteering.Steer(Forward, SimRadius, One(-0.2f, 1.8f, SimRadius), Settings(), state, 0.5f, false, true,
                false, out state);
            Assert.AreEqual(BlockSide.Right, state.Side);
            Assert.IsFalse(state.HintSwitched);

            Assert.IsFalse(BlockSteeringState.None.HintSwitched);
        }

        [TestCase(0f, true)]
        [TestCase(0.3f, false)]
        [TestCase(-0.5f, false)]
        [TestCase(1.2f, true)]
        public void Simulation_ImpassableCorridor_DoesNotShuttle(float startX, bool preferLeft)
        {
            // 벽 사이(중심이 갈 수 있는 x 범위 ±2.35) 통로를 세 유닛(x = -2, 0, 2)이 막았다. 어디로도 지나갈 수 없다.
            // 벽 힌트는 런타임처럼 막는 것 하나의 경로 폭과 덩어리 바깥까지 거리 중 큰 쪽으로 본다.
            // 벽에서 벽으로 왔다 갔다 하지 않고 한쪽에 선다.
            const float wall = 2.35f;
            var others = new[] { new Vector3(-2f, 0f, 0f), new Vector3(0f, 0f, 0f), new Vector3(2f, 0f, 0f) };
            var radii = new[] { SimRadius, SimRadius, SimRadius };
            var position = new Vector3(startX, 0f, -5f);
            var state = BlockSteeringState.None;
            var blockers = new List<Blocker>();
            var switches = 0;
            var lastSide = BlockSide.None;
            var travel = 0f;
            var settings = Settings();

            for (var i = 0; i < 1200; i++)
            {
                blockers.Clear();
                foreach (var other in others)
                {
                    if (Vector3.Distance(other, position) < SimScanRange)
                    {
                        blockers.Add(new Blocker(other - position, SimRadius));
                    }
                }

                WallHints(blockers, preferLeft, settings, position.X, wall, out var leftBlocked, out var rightBlocked);
                var direction = BlockSteering.Steer(Forward, SimRadius, blockers, settings, state, Dt, preferLeft,
                    leftBlocked, rightBlocked, out state);
                if (state.Side != BlockSide.None)
                {
                    if (lastSide != BlockSide.None && state.Side != lastSide)
                    {
                        switches++;
                    }

                    lastSide = state.Side;
                }

                var moved = PushOut(position + direction * SimSpeed * Dt, SimRadius, others, radii);
                moved.X = Math.Clamp(moved.X, -wall, wall);
                travel += Vector3.Distance(moved, position);
                position = moved;
            }

            Assert.LessOrEqual(switches, 1, "쪽을 계속 바꿈");
            Assert.Less(travel, 10f, "벽 사이를 왔다 갔다 함");
            Assert.Less(position.Z, 0f, "막힌 줄을 뚫음");
        }

        /// <summary>
        /// BlockAvoidance의 벽 힌트를 흉내 낸다(원하는 방향 +Z, 오른쪽 +X). 중심이 갈 수 있는 x 범위가 ±wall이다.
        /// </summary>
        private static void WallHints(List<Blocker> blockers, bool preferLeft, BlockSteeringSettings settings,
            float x, float wall, out bool leftBlocked, out bool rightBlocked)
        {
            var needLeft = 0f;
            var needRight = 0f;
            foreach (var blocker in blockers)
            {
                var along = blocker.RelativePosition.Z;
                var lateral = blocker.RelativePosition.X;
                var combined = SimRadius + blocker.Radius;
                var halfWidth = combined + settings.Clearance;
                if (!(along > 0f) || !(along - combined < settings.LookAhead) || !(MathF.Abs(lateral) < halfWidth))
                {
                    continue;
                }

                needRight = MathF.Max(needRight, halfWidth + lateral);
                needLeft = MathF.Max(needLeft, halfWidth - lateral);
            }

            if (BlockSteering.TryGetSideClearance(Forward, SimRadius, blockers, settings, preferLeft,
                    out var clusterLeft, out var clusterRight))
            {
                needLeft = MathF.Max(needLeft, clusterLeft + settings.Clearance);
                needRight = MathF.Max(needRight, clusterRight + settings.Clearance);
            }

            leftBlocked = needLeft > 0f && x - needLeft < -wall;
            rightBlocked = needRight > 0f && x + needRight > wall;
        }

        [Test]
        public void SideClearance_CoversWholeCluster()
        {
            // 중심 간격 2로 붙은 셋(x = -2, 0, 2)을 바로 뒤(x = 0)에서 보면 양쪽 바깥까지 2 + 1.3 = 3.3씩 가야 한다.
            var blockers = new[]
            {
                new Blocker(new Vector3(-2f, 0f, 1.5f), SimRadius),
                new Blocker(new Vector3(0f, 0f, 1.5f), SimRadius),
                new Blocker(new Vector3(2f, 0f, 1.5f), SimRadius),
            };

            Assert.IsTrue(BlockSteering.TryGetSideClearance(Forward, SimRadius, blockers, Settings(), false,
                out var left, out var right));
            Assert.AreEqual(3.3f, left, Tolerance);
            Assert.AreEqual(3.3f, right, Tolerance);

            // 막는 것이 하나면 그것만 비키는 거리다.
            Assert.IsTrue(BlockSteering.TryGetSideClearance(Forward, SimRadius, One(0.3f, 1.5f, SimRadius), Settings(),
                false, out left, out right));
            Assert.AreEqual(1.0f, left, Tolerance);
            Assert.AreEqual(1.6f, right, Tolerance);

            // 막는 것이 없으면 false.
            Assert.IsFalse(BlockSteering.TryGetSideClearance(Forward, SimRadius, One(0f, -2f), Settings(), false,
                out left, out right));
            Assert.AreEqual(0f, left);
            Assert.AreEqual(0f, right);
        }

        [Test]
        public void GapNearDiameter_DirectionChangesSmoothly()
        {
            // 두 유닛(반지름 0.65)의 빈 폭이 자기 지름(1.3) 근처를 지날 때 덩어리로 보는 정도가 연속으로 바뀌어 방향이 뛰지 않는다.
            // 자기 위치는 가운데보다 0.2 오른쪽이라 가까운 막는 것은 오른쪽 유닛이다.
            Vector3 SteerAt(float spacing, BlockSteeringState held)
            {
                var blockers = new[]
                {
                    new Blocker(new Vector3(-spacing / 2f - 0.2f, 0f, 1.5f), SimRadius),
                    new Blocker(new Vector3(spacing / 2f - 0.2f, 0f, 1.5f), SimRadius),
                };
                return BlockSteering.Steer(Forward, SimRadius, blockers, Settings(), held, Dt, false, out _);
            }

            // 검수에서 뛴 두 간격.
            Assert.Less(Vector3.Distance(SteerAt(2.5995f, BlockSteeringState.None),
                SteerAt(2.598f, BlockSteeringState.None)), 0.02f);

            // 경계 둘레를 촘촘히 훑는다. 새로 고를 때도, 쪽을 유지할 때도 이웃한 간격끼리 방향이 크게 다르지 않다.
            foreach (var state in new[]
                     {
                         BlockSteeringState.None, new BlockSteeringState(BlockSide.Left, 0.4f),
                         new BlockSteeringState(BlockSide.Right, 0.4f),
                     })
            {
                var previous = SteerAt(2.62f, state);
                for (var spacing = 2.619f; spacing >= 2.56f; spacing -= 0.001f)
                {
                    var current = SteerAt(spacing, state);
                    Assert.Less(Vector3.Distance(current, previous), 0.05f, $"간격 {spacing}, 쪽 {state.Side}");
                    previous = current;
                }
            }
        }

        [Test]
        public void PassableGap_AtExactlyDiameter_NotLinked()
        {
            // 빈 폭이 지름과 같으면(중심 간격 2.6) 이어지지 않는다. 덩어리 없이 가까운 막는 것 하나일 때와 결과가 같다.
            var pair = new[]
            {
                new Blocker(new Vector3(-1.4f, 0f, 1.5f), SimRadius),
                new Blocker(new Vector3(1.2f, 0f, 1.5f), SimRadius),
            };
            var single = new[] { pair[1] };

            var withPair = BlockSteering.Steer(Forward, SimRadius, pair, Settings(), BlockSteeringState.None, Dt, false,
                out _);
            var alone = BlockSteering.Steer(Forward, SimRadius, single, Settings(), BlockSteeringState.None, Dt, false,
                out _);
            Assert.AreEqual(alone.X, withPair.X, 1e-3f);
            Assert.AreEqual(alone.Z, withPair.Z, 1e-3f);
        }

        [TestCase(-0.2f)]
        [TestCase(0f)]
        public void Simulation_WallOnChosenSide_HintTurnsToOpenSide(float blockerX)
        {
            // 오른쪽 벽(x = 1.0)이 있는 통로. 막는 플레이어(반지름 0.4)를 원래대로라면 오른쪽(벽 쪽)으로 비킨다.
            // 오른쪽이 막혔다는 힌트를 주면 왼쪽으로 돌아 지나간다.
            const float wallX = 1f;
            const float playerRadius = 0.4f;
            var others = new[] { new Vector3(blockerX, 0f, 2f) };
            var radii = new[] { playerRadius };

            Assert.IsTrue(RunWallCorridor(true, others, radii, wallX, out var withHint), $"힌트로도 못 지나감 {withHint}");
            Assert.Less(withHint.X, blockerX, "왼쪽으로 돌지 않음");

            // 힌트가 없으면 벽 쪽에 막힌다(비교 기준).
            Assert.IsFalse(RunWallCorridor(false, others, radii, wallX, out _));
        }

        private static bool RunWallCorridor(bool hint, Vector3[] others, float[] radii, float wallX, out Vector3 position)
        {
            position = new Vector3(0f, 0f, -2f);
            var state = BlockSteeringState.None;
            var blockers = new Blocker[1];
            for (var i = 0; i < 180; i++)
            {
                blockers[0] = new Blocker(others[0] - position, radii[0]);
                var direction = BlockSteering.Steer(Forward, SimRadius, blockers, Settings(), state, Dt, false, false,
                    hint, out state);
                position = PushOut(position + direction * SimSpeed * Dt, SimRadius, others, radii);
                position.X = MathF.Min(position.X, wallX - SimRadius);
                if (position.Z > 3.5f)
                {
                    return true;
                }
            }

            return false;
        }

        [TestCase(1.45f, 0.3f)]
        [TestCase(1.35f, 0.5f)]
        [TestCase(-1.45f, 0.1f)]
        public void Simulation_SideBySideUnits_DoNotStopEachOther(float lateral, float lead)
        {
            // 나란히 같은 방향으로 가는 두 유닛(반지름 0.65, 몸이 겹치지 않음)은 서로 때문에 멈추거나 크게 꺾지 않는다.
            var a = Vector3.Zero;
            var b = new Vector3(lateral, 0f, lead);
            var stateA = BlockSteeringState.None;
            var stateB = BlockSteeringState.None;
            var one = new Blocker[1];

            for (var i = 0; i < 120; i++)
            {
                one[0] = new Blocker(b - a, SimRadius);
                var directionA = BlockSteering.Steer(Forward, SimRadius, one, Settings(), stateA, Dt, true, out stateA);
                one[0] = new Blocker(a - b, SimRadius);
                var directionB = BlockSteering.Steer(Forward, SimRadius, one, Settings(), stateB, Dt, false, out stateB);

                Assert.Greater(directionA.Z, 0.95f, $"{i}번째 스텝 a");
                Assert.Greater(directionB.Z, 0.95f, $"{i}번째 스텝 b");
                a += directionA * SimSpeed * Dt;
                b += directionB * SimSpeed * Dt;
            }

            Assert.Greater(a.Z, SimSpeed * 2f * 0.95f);
            Assert.Greater(b.Z - lead, SimSpeed * 2f * 0.95f);
        }
    }
}
