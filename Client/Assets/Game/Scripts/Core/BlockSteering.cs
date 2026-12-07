using System;
using System.Collections.Generic;
using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 몸으로 막기 조향. 다른 유닛이 가는 길을 막으면 옆으로 비켜 가는 방향을 계산한다.
    /// 벽은 다루지 않는다(길찾기가 맡는다). 다만 바깥 계층이 "이쪽은 벽이라 못 간다"는 힌트를 주면 반대쪽을 고른다.
    /// 위치 이동은 바깥 계층이 결과 방향으로 한다.
    /// <para>
    /// 좌표(Unity 좌표계, Y가 위): 수평면은 X-Z이고 Y 성분은 모두 무시한다.
    /// 원하는 방향을 f = (fx, 0, fz)라 하면 오른쪽은 (fz, 0, -fx), 왼쪽은 (-fz, 0, fx)이다.
    /// 예: f가 +Z면 오른쪽은 +X, 왼쪽은 -X. f가 +X면 오른쪽은 -Z, 왼쪽은 +Z.
    /// </para>
    /// <para>매 프레임 여러 유닛이 부르므로 할당하지 않는다.</para>
    /// </summary>
    public static class BlockSteering
    {
        /// <summary>경로 중심선에서 이 거리(m) 이하로 벗어난 막는 것은 정확히 정면으로 본다.</summary>
        public const float TieEpsilon = 1e-4f;

        /// <summary>
        /// 쪽 힌트 없이 조향한다. <see cref="Steer(Vector3, float, IReadOnlyList{Blocker}, BlockSteeringSettings, BlockSteeringState, float, bool, bool, bool, out BlockSteeringState)"/>에
        /// 양쪽 모두 열림을 넘긴 것과 같다.
        /// </summary>
        public static Vector3 Steer(Vector3 desiredDirection, float selfRadius, IReadOnlyList<Blocker> blockers,
            BlockSteeringSettings settings, BlockSteeringState state, float dt, bool preferLeftOnTie,
            out BlockSteeringState next)
        {
            return Steer(desiredDirection, selfRadius, blockers, settings, state, dt, preferLeftOnTie, false, false,
                out next);
        }

        /// <summary>
        /// 조향된 수평 단위 방향을 계산한다.
        /// <list type="bullet">
        /// <item>원하는 방향으로 잰 앞쪽 거리를 along, 중심선에서 옆으로 벗어난 거리를 lateral, 두 반지름의 합을 R이라 한다.
        /// 표면 사이 틈은 gap = along - R이다.</item>
        /// <item>막는 정도(가중치) = 거리 계수 × 옆 계수.
        /// 거리 계수는 gap이 0 이하면 1, <see cref="BlockSteeringSettings.LookAhead"/> 이상이면 0이고 그 사이는 비례한다.
        /// 옆 계수는 |lateral|이 0이면 1, 경로 폭(R + <see cref="BlockSteeringSettings.Clearance"/>) 이상이면 0이고
        /// 그 사이는 비례한다. 그래서 몸이 옆으로 겹치지 않는 것(|lateral| ≥ R)은 Clearance 몫만큼만 약하게 꺾고,
        /// 경계에서 값이 뛰지 않는다.</item>
        /// <item>앞쪽(along &gt; 0)에 있고 가중치가 0보다 큰 것만 막는 것이다. 그중 가중치가 가장 큰 것 기준으로 쪽을 고른다.
        /// 가중치가 같으면 gap이 작은 것, 그다음 |lateral|이 작은 것, 그다음 preferLeftOnTie 쪽으로 비키게 하는 것 순서다.
        /// 입력 순서에는 기대지 않는다.</item>
        /// <item>쪽: 상대가 중심선 왼쪽이면 오른쪽, 오른쪽이면 왼쪽, 정확히 정면(<see cref="TieEpsilon"/> 이하)이면
        /// preferLeftOnTie에 따라 고른다. 고른 쪽이 막혔다는 힌트가 있고 반대쪽 힌트가 없으면 반대쪽을 고른다.
        /// 양쪽 다 막혔으면 힌트를 무시한다.</item>
        /// <item>한번 고른 쪽은 <see cref="BlockSteeringSettings.SideHoldTime"/> 동안 막는 것이 어디로 옮겨도 유지한다.</item>
        /// <item>결과는 원하는 방향 × (1 - 가중치) + 고른 쪽 방향 × 가중치를 단위 벡터로 만든 것이다.
        /// 원하는 방향과의 내적은 음수가 되지 않는다. 앞 성분이 0이 되는 것은 정면(lateral = 0)에서 gap ≤ 0일 때뿐이다.</item>
        /// <item>막는 것이 없으면 원하는 방향 그대로다. 고른 쪽은 유지 시간이 끝날 때까지 상태에만 남는다.</item>
        /// </list>
        /// 잘못된 입력: 원하는 방향에 NaN·무한대가 있거나 길이가 0이면 0을 돌려준다. 자기 반지름이 NaN·무한대·음수면 0으로 본다.
        /// 위치나 반지름이 NaN·무한대이거나 반지름이 음수인 막는 것은 무시한다. blockers가 null이면 비어 있는 것으로 본다.
        /// dt가 0 이하·NaN·무한대면 방향만 계산하고 next는 state 그대로다.
        /// </summary>
        /// <param name="desiredDirection">가고 싶은 월드 방향. 길이는 상관없다.</param>
        /// <param name="selfRadius">자기 수평 반지름.</param>
        /// <param name="blockers">주변 유닛들. 자기 기준 상대 위치다. 자기 자신은 넣지 않는다.</param>
        /// <param name="settings">조향 수치.</param>
        /// <param name="state">이전 스텝의 상태.</param>
        /// <param name="dt">이번 스텝 시간(초).</param>
        /// <param name="preferLeftOnTie">정면으로 막혔을 때 왼쪽을 고를지. 유닛 id 홀짝처럼 유닛마다 정해진 값을 넣는다.</param>
        /// <param name="leftBlocked">왼쪽으로는 비켜 갈 수 없다는 힌트(벽 등).</param>
        /// <param name="rightBlocked">오른쪽으로는 비켜 갈 수 없다는 힌트(벽 등).</param>
        /// <param name="next">다음 스텝에 넘길 상태.</param>
        /// <returns>조향된 수평 단위 방향(Y = 0). 원하는 방향이 없으면 0.</returns>
        public static Vector3 Steer(Vector3 desiredDirection, float selfRadius, IReadOnlyList<Blocker> blockers,
            BlockSteeringSettings settings, BlockSteeringState state, float dt, bool preferLeftOnTie,
            bool leftBlocked, bool rightBlocked, out BlockSteeringState next)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            // 조건을 뒤집어 써서 NaN도 걸러낸다.
            var advance = dt > 0f && !float.IsInfinity(dt);

            // 망가진 상태는 "고른 쪽 없음"으로 본다.
            var side = state.Side == BlockSide.Left || state.Side == BlockSide.Right ? state.Side : BlockSide.None;
            var hold = IsFinite(state.HoldRemaining) ? MathF.Max(state.HoldRemaining, 0f) : 0f;
            if (side == BlockSide.None)
            {
                hold = 0f;
            }

            if (advance)
            {
                hold = MathF.Max(hold - dt, 0f);
            }

            if (!TryGetForward(desiredDirection, out var forward))
            {
                next = advance ? Idle(side, hold) : state;
                return Vector3.Zero;
            }

            if (!IsFinite(selfRadius) || selfRadius < 0f)
            {
                selfRadius = 0f;
            }

            // 오른쪽 = (fz, -fx). f = +Z면 +X다.
            var right = new Vector2(forward.Y, -forward.X);

            var found = false;
            var bestWeight = 0f;
            var bestGap = 0f;
            var bestLateral = 0f;
            var count = blockers?.Count ?? 0;
            for (var i = 0; i < count; i++)
            {
                var blocker = blockers[i];
                var radius = blocker.Radius;
                var position = blocker.RelativePosition;
                if (!IsFinite(radius) || radius < 0f || !IsFinite(position.X) || !IsFinite(position.Z))
                {
                    continue;
                }

                var flat = new Vector2(position.X, position.Z);
                var along = Vector2.Dot(flat, forward);
                var lateral = Vector2.Dot(flat, right);
                if (!IsFinite(along) || !IsFinite(lateral) || !(along > 0f))
                {
                    continue;
                }

                var weight = Weight(along, lateral, selfRadius + radius, settings);
                if (!(weight > 0f))
                {
                    continue;
                }

                var gap = along - selfRadius - radius;
                if (!found || IsBetter(weight, gap, lateral, bestWeight, bestGap, bestLateral, preferLeftOnTie))
                {
                    found = true;
                    bestWeight = weight;
                    bestGap = gap;
                    bestLateral = lateral;
                }
            }

            if (!found)
            {
                next = advance ? Idle(side, hold) : state;
                return new Vector3(forward.X, 0f, forward.Y);
            }

            if (side == BlockSide.None || !(hold > 0f))
            {
                side = ChooseSide(bestLateral, preferLeftOnTie, leftBlocked, rightBlocked);
                hold = settings.SideHoldTime;
            }

            next = advance ? new BlockSteeringState(side, hold) : state;

            var sideDirection = side == BlockSide.Right ? right : -right;
            var steered = forward * (1f - bestWeight) + sideDirection * bestWeight;

            // 두 단위 벡터가 수직이고 가중치가 [0, 1]이므로 길이는 1/√2 이상이다.
            steered /= steered.Length();
            return new Vector3(steered.X, 0f, steered.Y);
        }

        /// <summary>
        /// 막는 정도. 0이면 막지 않는다, 1이면 완전히 옆으로 비킨다. 거리 계수 × 옆 계수이고 [0, 1] 안이다.
        /// combinedRadius는 자기 반지름 + 상대 반지름이다.
        /// </summary>
        private static float Weight(float along, float lateral, float combinedRadius, BlockSteeringSettings settings)
        {
            var gap = along - combinedRadius;
            var distanceFactor = gap > 0f ? 1f - gap / settings.LookAhead : 1f;
            if (!(distanceFactor > 0f))
            {
                return 0f;
            }

            var pathHalfWidth = combinedRadius + settings.Clearance;
            var sideFactor = pathHalfWidth > 0f ? 1f - MathF.Abs(lateral) / pathHalfWidth : 0f;
            if (!(sideFactor > 0f))
            {
                return 0f;
            }

            return MathF.Min(distanceFactor, 1f) * MathF.Min(sideFactor, 1f);
        }

        /// <summary>후보가 지금 고른 막는 것보다 먼저인지. 입력 순서와 상관없이 정해진다.</summary>
        private static bool IsBetter(float weight, float gap, float lateral, float bestWeight, float bestGap,
            float bestLateral, bool preferLeftOnTie)
        {
            if (weight != bestWeight)
            {
                return weight > bestWeight;
            }

            if (gap != bestGap)
            {
                return gap < bestGap;
            }

            var absLateral = MathF.Abs(lateral);
            var bestAbsLateral = MathF.Abs(bestLateral);
            if (absLateral != bestAbsLateral)
            {
                return absLateral < bestAbsLateral;
            }

            // 좌우 대칭으로 똑같이 막으면 preferLeftOnTie 쪽으로 비키게 하는 것(반대편에 있는 것)을 고른다.
            return preferLeftOnTie ? lateral > bestLateral : lateral < bestLateral;
        }

        /// <summary>막는 것의 옆 위치와 힌트로 비켜 갈 쪽을 고른다.</summary>
        private static BlockSide ChooseSide(float lateral, bool preferLeftOnTie, bool leftBlocked, bool rightBlocked)
        {
            BlockSide side;
            if (MathF.Abs(lateral) <= TieEpsilon)
            {
                side = preferLeftOnTie ? BlockSide.Left : BlockSide.Right;
            }
            else
            {
                // 상대가 왼쪽(lateral < 0)이면 오른쪽으로 비켜 간다.
                side = lateral < 0f ? BlockSide.Right : BlockSide.Left;
            }

            // 고른 쪽만 막혔으면 반대쪽으로. 양쪽 다 막혔으면 힌트가 도움이 안 되므로 그대로 둔다.
            if (side == BlockSide.Left && leftBlocked && !rightBlocked)
            {
                return BlockSide.Right;
            }

            if (side == BlockSide.Right && rightBlocked && !leftBlocked)
            {
                return BlockSide.Left;
            }

            return side;
        }

        /// <summary>막는 것이 없을 때의 다음 상태. 유지 시간이 남아 있는 동안만 고른 쪽을 기억한다.</summary>
        private static BlockSteeringState Idle(BlockSide side, float hold)
        {
            return hold > 0f ? new BlockSteeringState(side, hold) : BlockSteeringState.None;
        }

        /// <summary>원하는 방향을 수평 단위 벡터(X, Z)로 만든다. 없거나 숫자가 아니면 false.</summary>
        private static bool TryGetForward(Vector3 direction, out Vector2 forward)
        {
            forward = new Vector2(direction.X, direction.Z);
            if (!IsFinite(forward.X) || !IsFinite(forward.Y))
            {
                forward = Vector2.Zero;
                return false;
            }

            // 아주 큰 값에서 길이 계산이 넘치지 않도록 먼저 가장 큰 성분으로 나눈다.
            var largest = MathF.Max(MathF.Abs(forward.X), MathF.Abs(forward.Y));
            if (largest == 0f)
            {
                forward = Vector2.Zero;
                return false;
            }

            forward /= largest;
            forward /= forward.Length();
            return true;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
