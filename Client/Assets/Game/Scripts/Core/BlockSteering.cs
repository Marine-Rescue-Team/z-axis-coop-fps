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
        /// 두 막는 것이 이어진 정도를 섞는 폭(m). 두 몸 사이 빈 폭이 자기 지름 이상이면 이어지지 않고(지나갈 수 있다),
        /// 지름 - 이 값 이하면 완전히 이어진다(지나갈 수 없다). 그 사이는 비례한다. 그래서 빈 폭이 지름 근처에서 조금 바뀌어도
        /// 결과 방향이 뛰지 않는다.
        /// </summary>
        public const float LinkBlendWidth = 0.2f;

        // 덩어리 계산용 임시 칸을 스택에 잡는 최대 막는 것 수. 넘으면 그때만 배열을 만든다.
        private const int MaxStackBlockers = 256;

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
        /// <item>앞쪽(along &gt; 0)에 있고 가중치가 0보다 큰 것만 막는 것이다. 그중 가중치가 가장 큰 것을 기준으로 삼는다.
        /// 가중치가 같으면 gap이 작은 것, 그다음 |lateral|이 작은 것, 그다음 preferLeftOnTie 쪽으로 비키게 하는 것 순서다.
        /// 입력 순서에는 기대지 않는다.</item>
        /// <item>덩어리: 두 막는 것이 이어진 정도는 두 몸 사이 빈 폭이 자기 지름 이상이면 0, 지름 - <see cref="LinkBlendWidth"/>
        /// 이하면 1이고 사이는 비례한다. 기준 막는 것에서 이어진 것을 따라(이어진 것의 이어진 것도) 가며, 각 막는 것의
        /// 이어진 정도는 길 위에서 가장 약한 연결로 정한다(여러 길이면 가장 강한 길). 완전히 뒤에 있는 것(along + R ≤ 0)은 넣지 않는다.
        /// 덩어리의 오른쪽 바깥으로 지나가려면 옆으로 max(lateral + R)만큼, 왼쪽 바깥으로는 max(R - lateral)만큼 가야 한다.
        /// 이 최대에 각 막는 것은 기준 막는 것의 값과 이어진 정도만큼 섞어 넣는다. 둘의 차의 절반을 덩어리의 옆 위치로 본다
        /// (막는 것이 하나면 그 옆 위치와 같다). 그래서 지나갈 수 없는 틈으로 들어가지 않고 덩어리의 덜 가도 되는 바깥으로 돈다.</item>
        /// <item>쪽: 덩어리 옆 위치(양쪽이 같으면 기준 막는 것의 옆 위치)가 중심선 왼쪽이면 오른쪽, 오른쪽이면 왼쪽,
        /// 정확히 정면(<see cref="TieEpsilon"/> 이하)이면 preferLeftOnTie에 따라 고른다.</item>
        /// <item>힌트: 고른 쪽이 막혔다는 힌트가 있고 반대쪽 힌트가 없으면 반대쪽으로 바꾼다. 양쪽 다 막혔으면 힌트를 무시한다.</item>
        /// <item>한번 고른 쪽은 <see cref="BlockSteeringSettings.SideHoldTime"/> 동안 막는 것이 어디로 옮겨도 유지한다.
        /// 다만 유지 중인 쪽이 막혔다는 힌트가 새로 오고 반대쪽 힌트가 없으면 바로 반대쪽으로 바꾸고 유지 시간을 새로 센다.
        /// 힌트로 한 번 바꾼 유지 시간 동안에는 힌트로 다시 바꾸지 않는다(힌트가 번갈아 와도 매 스텝 뒤집히지 않는다).</item>
        /// <item>유지 시간이 끝났을 때 덩어리를 도는 중(이어진 막는 것이 있음)이면 고른 쪽을 이어 간다. 덩어리 일부만 보이는
        /// 넓은 무리를 따라 옆으로 걸을 때 보이는 끝이 바뀌어 쪽이 뒤집히지 않게 한다. 반대쪽 바깥이 R × 2보다 더 가까우면
        /// 바꾼다. 이어 갈 때도 힌트 규칙은 같다.</item>
        /// <item>덩어리면 가중치를 고른 막는 것의 거리 계수 × 덩어리 옆 계수 쪽으로 이어진 정도만큼 키운다(작아지지는 않는다).
        /// 덩어리 옆 계수는 (고른 쪽 바깥까지 옆으로 가야 하는 거리 + Clearance) / (R + Clearance)를 [0, 1]로 자른 것이다.</item>
        /// <item>결과는 원하는 방향 × (1 - 가중치) + 고른 쪽 방향 × 가중치를 단위 벡터로 만든 것이다.
        /// 원하는 방향과의 내적은 음수가 되지 않는다. 막는 것이 하나면 앞 성분이 0이 되는 것은 정면(lateral = 0)에서
        /// gap ≤ 0일 때뿐이다. 덩어리면 고른 막는 것과 맞닿고 바깥까지 R 이상 남았을 때도 0이 된다.</item>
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

            // 힌트로 바꾼 표시는 그 유지 시간 동안만 남는다.
            var hintSwitched = state.HintSwitched && hold > 0f;

            if (!TryGetForward(desiredDirection, out var forward))
            {
                next = advance ? Idle(side, hold, hintSwitched) : state;
                return Vector3.Zero;
            }

            if (!IsFinite(selfRadius) || selfRadius < 0f)
            {
                selfRadius = 0f;
            }

            // 오른쪽 = (fz, -fx). f = +Z면 +X다.
            var right = new Vector2(forward.Y, -forward.X);

            if (!TryMeasure(blockers, forward, right, selfRadius, settings, preferLeftOnTie, out var measure))
            {
                next = advance ? Idle(side, hold, hintSwitched) : state;
                return new Vector3(forward.X, 0f, forward.Y);
            }

            if (side == BlockSide.None || !(hold > 0f))
            {
                BlockSide planned;
                if (side != BlockSide.None && measure.Linked > 0f && !OtherSideClearlyNearer(side, measure))
                {
                    // 덩어리를 도는 중이면 보이는 끝이 바뀌어도 고른 쪽을 이어 간다.
                    planned = side;
                }
                else
                {
                    var sideLateral = measure.BestLateral;
                    var clusterLateral = (measure.NeedRight - measure.NeedLeft) * 0.5f;
                    if (measure.Linked > 0f && MathF.Abs(clusterLateral) > TieEpsilon)
                    {
                        sideLateral = clusterLateral;
                    }

                    planned = NaturalSide(sideLateral, preferLeftOnTie);
                }

                side = ApplyHints(planned, leftBlocked, rightBlocked);
                hintSwitched = side != planned;
                hold = settings.SideHoldTime;
            }
            else if (!hintSwitched && ApplyHints(side, leftBlocked, rightBlocked) != side)
            {
                // 유지 중인 쪽에 벽이 새로 나타났고 반대쪽은 열려 있다. 벽 쪽으로 계속 꺾지 않고 바로 바꾼다.
                side = ApplyHints(side, leftBlocked, rightBlocked);
                hold = settings.SideHoldTime;
                hintSwitched = true;
            }

            next = advance ? new BlockSteeringState(side, hold, hintSwitched) : state;

            var steerWeight = measure.BestWeight;
            if (measure.Linked > 0f)
            {
                // 덩어리면 옆 계수를 고른 쪽 바깥까지 남은 거리로 잰다. 막는 것 하나의 옆 계수
                // 1 - |lateral| / (R + Clearance)를 (그쪽으로 가야 할 거리 + Clearance) / (R + Clearance)로 넓힌 것이다.
                // 그래서 두 막는 것 사이 오목한 곳에 다가가도 꺾임이 약해지지 않아 그 사이로 끼어들지 않는다.
                var pathHalfWidth = measure.BestCombinedRadius + settings.Clearance;
                var need = side == BlockSide.Right ? measure.NeedRight : measure.NeedLeft;
                var distanceFactor = measure.BestGap > 0f ? 1f - measure.BestGap / settings.LookAhead : 1f;
                var sideFactor = pathHalfWidth > 0f ? (need + settings.Clearance) / pathHalfWidth : 0f;
                var clusterWeight = Clamp01(distanceFactor) * Clamp01(sideFactor);
                steerWeight += measure.Linked * MathF.Max(clusterWeight - steerWeight, 0f);
            }

            var sideDirection = side == BlockSide.Right ? right : -right;
            var steered = forward * (1f - steerWeight) + sideDirection * steerWeight;

            // 두 단위 벡터가 수직이고 가중치가 [0, 1]이므로 길이는 1/√2 이상이다.
            steered /= steered.Length();
            return new Vector3(steered.X, 0f, steered.Y);
        }

        /// <summary>
        /// 기준 막는 것(덩어리 포함)을 왼쪽·오른쪽 바깥으로 지나가려면 옆으로 가야 하는 거리(m)를 구한다.
        /// <see cref="Steer(Vector3, float, IReadOnlyList{Blocker}, BlockSteeringSettings, BlockSteeringState, float, bool, bool, bool, out BlockSteeringState)"/>와
        /// 같은 규칙으로 잰다. 바깥 계층이 벽 힌트를 만들 때 어디까지 볼지 정하는 데 쓴다.
        /// 기준 막는 것이 없거나 원하는 방향이 없으면 false이고 둘 다 0이다.
        /// </summary>
        public static bool TryGetSideClearance(Vector3 desiredDirection, float selfRadius,
            IReadOnlyList<Blocker> blockers, BlockSteeringSettings settings, bool preferLeftOnTie, out float needLeft,
            out float needRight)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            needLeft = 0f;
            needRight = 0f;
            if (!TryGetForward(desiredDirection, out var forward))
            {
                return false;
            }

            if (!IsFinite(selfRadius) || selfRadius < 0f)
            {
                selfRadius = 0f;
            }

            var right = new Vector2(forward.Y, -forward.X);
            if (!TryMeasure(blockers, forward, right, selfRadius, settings, preferLeftOnTie, out var measure))
            {
                return false;
            }

            needLeft = measure.NeedLeft;
            needRight = measure.NeedRight;
            return true;
        }

        /// <summary>기준 막는 것과 덩어리를 잰 값.</summary>
        private readonly struct Measure
        {
            public readonly float BestWeight;
            public readonly float BestGap;
            public readonly float BestLateral;
            public readonly float BestCombinedRadius;

            /// <summary>기준 막는 것 말고 덩어리에 든 것 중 가장 강하게 이어진 정도. 0이면 막는 것이 하나다.</summary>
            public readonly float Linked;

            public readonly float NeedRight;
            public readonly float NeedLeft;

            public Measure(float bestWeight, float bestGap, float bestLateral, float bestCombinedRadius, float linked,
                float needRight, float needLeft)
            {
                BestWeight = bestWeight;
                BestGap = bestGap;
                BestLateral = bestLateral;
                BestCombinedRadius = bestCombinedRadius;
                Linked = linked;
                NeedRight = needRight;
                NeedLeft = needLeft;
            }
        }

        /// <summary>기준 막는 것을 고르고 덩어리를 잰다. 기준 막는 것이 없으면 false.</summary>
        private static bool TryMeasure(IReadOnlyList<Blocker> blockers, Vector2 forward, Vector2 right,
            float selfRadius, BlockSteeringSettings settings, bool preferLeftOnTie, out Measure measure)
        {
            measure = default;
            var found = false;
            var bestIndex = -1;
            var bestWeight = 0f;
            var bestGap = 0f;
            var bestLateral = 0f;
            var bestRadius = 0f;
            var count = blockers?.Count ?? 0;
            for (var i = 0; i < count; i++)
            {
                if (!TryProject(blockers[i], forward, right, out var along, out var lateral, out var radius)
                    || !(along > 0f))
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
                    bestIndex = i;
                    bestWeight = weight;
                    bestGap = gap;
                    bestLateral = lateral;
                    bestRadius = radius;
                }
            }

            if (!found)
            {
                return false;
            }

            var combined = selfRadius + bestRadius;
            var bestNeedRight = bestLateral + combined;
            var bestNeedLeft = combined - bestLateral;
            var linked = 0f;
            var needRight = bestNeedRight;
            var needLeft = bestNeedLeft;

            Span<float> strength = count <= MaxStackBlockers ? stackalloc float[count] : new float[count];
            strength.Clear();
            strength[bestIndex] = 1f;
            var diameter = selfRadius * 2f;

            // 이어진 정도를 더 늘릴 수 없을 때까지 넓힌다. 값은 연결 값 중 하나로만 커지므로 끝난다.
            var changed = true;
            while (changed)
            {
                changed = false;
                for (var i = 0; i < count; i++)
                {
                    if (i == bestIndex
                        || !TryProject(blockers[i], forward, right, out var along, out var lateral, out var radius)
                        || !(along + selfRadius + radius > 0f))
                    {
                        continue;
                    }

                    for (var j = 0; j < count; j++)
                    {
                        if (j == i || !(strength[j] > strength[i]))
                        {
                            continue;
                        }

                        TryProject(blockers[j], forward, right, out var alongJ, out var lateralJ, out var radiusJ);
                        var candidate = MathF.Min(strength[j],
                            Link(along - alongJ, lateral - lateralJ, radius + radiusJ, diameter));
                        if (candidate > strength[i])
                        {
                            strength[i] = candidate;
                            changed = true;
                        }
                    }
                }
            }

            for (var i = 0; i < count; i++)
            {
                var s = strength[i];
                if (i == bestIndex || !(s > 0f))
                {
                    continue;
                }

                TryProject(blockers[i], forward, right, out _, out var lateral, out var radius);
                linked = MathF.Max(linked, s);
                needRight = MathF.Max(needRight, Lerp(bestNeedRight, lateral + selfRadius + radius, s));
                needLeft = MathF.Max(needLeft, Lerp(bestNeedLeft, selfRadius + radius - lateral, s));
            }

            measure = new Measure(bestWeight, bestGap, bestLateral, combined, linked, needRight, needLeft);
            return true;
        }

        /// <summary>
        /// 두 막는 것이 이어진 정도 [0, 1]. 빈 폭(중심 거리 - 두 반지름)이 자기 지름 이상이면 0,
        /// 지름 - <see cref="LinkBlendWidth"/> 이하면 1, 사이는 비례한다.
        /// </summary>
        private static float Link(float dAlong, float dLateral, float radiusSum, float diameter)
        {
            var distance = MathF.Sqrt(dAlong * dAlong + dLateral * dLateral);
            var free = distance - radiusSum;
            return IsFinite(free) ? Clamp01((diameter - free) / LinkBlendWidth) : 0f;
        }

        /// <summary>
        /// 고른 쪽과 반대쪽 바깥이 R × 2(R = 자기 반지름 + 기준 막는 것 반지름)보다 더 가까운지.
        /// 넓은 무리가 일부만 보일 때 생기는 흔들림(막는 것 하나 간격 정도)으로는 바꾸지 않는다.
        /// </summary>
        private static bool OtherSideClearlyNearer(BlockSide side, in Measure measure)
        {
            var current = side == BlockSide.Right ? measure.NeedRight : measure.NeedLeft;
            var other = side == BlockSide.Right ? measure.NeedLeft : measure.NeedRight;
            return other + measure.BestCombinedRadius * 2f < current;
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

        /// <summary>
        /// 막는 것의 앞쪽 거리(along), 옆 거리(lateral), 반지름을 구한다. 위치나 반지름이 숫자가 아니거나 반지름이 음수면 false.
        /// </summary>
        private static bool TryProject(Blocker blocker, Vector2 forward, Vector2 right, out float along,
            out float lateral, out float radius)
        {
            radius = blocker.Radius;
            var position = blocker.RelativePosition;
            along = 0f;
            lateral = 0f;
            if (!IsFinite(radius) || radius < 0f || !IsFinite(position.X) || !IsFinite(position.Z))
            {
                return false;
            }

            var flat = new Vector2(position.X, position.Z);
            along = Vector2.Dot(flat, forward);
            lateral = Vector2.Dot(flat, right);
            return IsFinite(along) && IsFinite(lateral);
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

        /// <summary>막는 것의 옆 위치로 비켜 갈 쪽을 고른다(힌트 전).</summary>
        private static BlockSide NaturalSide(float lateral, bool preferLeftOnTie)
        {
            if (MathF.Abs(lateral) <= TieEpsilon)
            {
                return preferLeftOnTie ? BlockSide.Left : BlockSide.Right;
            }

            // 상대가 왼쪽(lateral < 0)이면 오른쪽으로 비켜 간다.
            return lateral < 0f ? BlockSide.Right : BlockSide.Left;
        }

        /// <summary>고른 쪽만 막혔으면 반대쪽으로. 양쪽 다 막혔으면 힌트가 도움이 안 되므로 그대로 둔다.</summary>
        private static BlockSide ApplyHints(BlockSide side, bool leftBlocked, bool rightBlocked)
        {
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
        private static BlockSteeringState Idle(BlockSide side, float hold, bool hintSwitched)
        {
            return hold > 0f ? new BlockSteeringState(side, hold, hintSwitched) : BlockSteeringState.None;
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

        private static float Lerp(float from, float to, float t)
        {
            return from + (to - from) * t;
        }

        private static float Clamp01(float value)
        {
            return MathF.Min(MathF.Max(value, 0f), 1f);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
