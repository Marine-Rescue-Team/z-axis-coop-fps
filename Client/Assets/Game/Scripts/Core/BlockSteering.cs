using System;
using System.Collections.Generic;
using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 몸으로 막기 조향. 다른 유닛이 가는 길을 막으면 옆으로 비켜 가는 방향을 계산한다.
    /// 벽은 다루지 않는다(길찾기가 맡는다). 위치 이동은 바깥 계층이 결과 방향으로 한다.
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
        /// 조향된 수평 단위 방향을 계산한다.
        /// <list type="bullet">
        /// <item>원하는 방향 앞쪽(내적 &gt; 0)에서, 원하는 방향으로 잰 표면 사이 틈(앞쪽 거리 - 자기 반지름 - 상대 반지름)이
        /// <see cref="BlockSteeringSettings.LookAhead"/> 이하이고, 중심선에서 옆으로 벗어난 거리가
        /// 경로 폭(자기 반지름 + 상대 반지름 + <see cref="BlockSteeringSettings.Clearance"/>)보다 작은 것만 막는 것으로 본다.</item>
        /// <item>그중 틈이 가장 작은 것 기준으로 쪽을 고른다. 상대가 중심선 왼쪽이면 오른쪽, 오른쪽이면 왼쪽,
        /// 정확히 정면(<see cref="TieEpsilon"/> 이하)이면 preferLeftOnTie에 따라 고른다.</item>
        /// <item>한번 고른 쪽은 <see cref="BlockSteeringSettings.SideHoldTime"/> 동안 막는 것이 어디로 옮겨도 유지한다.</item>
        /// <item>결과는 원하는 방향과 고른 쪽 방향을 섞은 단위 벡터다. 틈이 0이면 완전히 옆, LookAhead면 원하는 방향 그대로이고
        /// 그 사이는 비례한다. 원하는 방향과의 내적은 음수가 되지 않는다.</item>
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
        /// <param name="next">다음 스텝에 넘길 상태.</param>
        /// <returns>조향된 수평 단위 방향(Y = 0). 원하는 방향이 없으면 0.</returns>
        public static Vector3 Steer(Vector3 desiredDirection, float selfRadius, IReadOnlyList<Blocker> blockers,
            BlockSteeringSettings settings, BlockSteeringState state, float dt, bool preferLeftOnTie,
            out BlockSteeringState next)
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
            var closestGap = 0f;
            var closestLateral = 0f;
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

                var gap = along - selfRadius - radius;
                if (gap > settings.LookAhead)
                {
                    continue;
                }

                var halfWidth = selfRadius + radius + settings.Clearance;
                if (!(MathF.Abs(lateral) < halfWidth))
                {
                    continue;
                }

                if (!found || gap < closestGap)
                {
                    found = true;
                    closestGap = gap;
                    closestLateral = lateral;
                }
            }

            if (!found)
            {
                next = advance ? Idle(side, hold) : state;
                return new Vector3(forward.X, 0f, forward.Y);
            }

            if (side == BlockSide.None || !(hold > 0f))
            {
                if (MathF.Abs(closestLateral) <= TieEpsilon)
                {
                    side = preferLeftOnTie ? BlockSide.Left : BlockSide.Right;
                }
                else
                {
                    // 상대가 왼쪽(lateral < 0)이면 오른쪽으로 비켜 간다.
                    side = closestLateral < 0f ? BlockSide.Right : BlockSide.Left;
                }

                hold = settings.SideHoldTime;
            }

            next = advance ? new BlockSteeringState(side, hold) : state;

            // 가까울수록(틈이 작을수록) 옆으로 더 꺾는다. 겹쳐 있으면(틈 < 0) 완전히 옆이다.
            var weight = 1f - MathF.Max(closestGap, 0f) / settings.LookAhead;
            weight = MathF.Min(MathF.Max(weight, 0f), 1f);

            var sideDirection = side == BlockSide.Right ? right : -right;
            var steered = forward * (1f - weight) + sideDirection * weight;

            // 두 단위 벡터가 수직이므로 길이는 1/√2 이상이다.
            steered /= steered.Length();
            return new Vector3(steered.X, 0f, steered.Y);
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
