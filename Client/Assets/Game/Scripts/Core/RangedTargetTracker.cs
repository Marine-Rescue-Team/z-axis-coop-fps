using System;
using System.Collections.Generic;
using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 원거리 적이 노리는 플레이어를 고르고 붙잡아 둔다. 시야가 깜박일 때 대상이 프레임마다 바뀌지 않게 하기 위해서다.
    /// <para>
    /// 처음(또는 지금 대상을 놓았을 때)에는 검사 거리 안에서 보이는 플레이어 가운데 수평으로 가장 가까운 쪽을 고르고,
    /// 보이는 플레이어가 없으면 수평으로 가장 가까운 플레이어를 고른다.
    /// 지금 대상이 살아 있고 검사 거리 안이면 붙잡아 두고, 다음 가운데 하나일 때만 다른 플레이어로 바꾼다.
    /// </para>
    /// <list type="bullet">
    /// <item>지금 대상이 쓰러지거나 제거됐거나 판의 유닛 목록에서 사라졌다, 또는 검사 거리 밖으로 나갔다.</item>
    /// <item>지금 대상은 가려져 있고, 다른 플레이어가 SwitchVisibleDelay 이상 이어서 보였다(보이는 가장 가까운 플레이어 기준).</item>
    /// <item>지금 대상도 보이는데, 다른 보이는 플레이어가 CloserSwitchMargin 이상 더 가깝다.</item>
    /// </list>
    /// 검사 거리 안의 플레이어마다 시야를 한 번씩 본다(그보다 먼 플레이어에는 부르지 않는다). 순수 C#이고, 시야 판정은 부르는 쪽이 넘긴다.
    /// </summary>
    public sealed class RangedTargetTracker
    {
        /// <summary>가려진 대상을 두고 다른 플레이어로 바꾸려면 그 플레이어가 이만큼(초) 이어서 보여야 한다. 두뇌의 가려짐 유예와 같다.</summary>
        public const float SwitchVisibleDelay = RangedHarasserBrain.HiddenApproachDelay;

        /// <summary>둘 다 보일 때 다른 플레이어로 바꾸려면 수평으로 이만큼(m) 이상 더 가까워야 한다.</summary>
        public const float CloserSwitchMargin = 2f;

        private Unit candidate;
        private double candidateVisibleTime;

        /// <summary>지금 대상. 없으면 null.</summary>
        public Unit Current { get; private set; }

        /// <summary>지금 대상과 후보를 버린다. 풀 반환, 새 두뇌, 새 판에서 부른다.</summary>
        public void Reset()
        {
            Current = null;
            candidate = null;
            candidateVisibleTime = 0d;
        }

        /// <summary>
        /// 대상을 고르고 돌려준다. visible은 대상이 보이는지다. 대상이 검사 거리 밖이면 검사하지 않았으므로 true다
        /// (어차피 다가가야 하는 거리라 가렸는지 볼 필요가 없다). 대상이 없으면 null, visible은 false.
        /// changed는 이번에 대상이 바뀌었는지(처음 고름, 없어짐 포함)다. 바뀌면 부르는 쪽이 이전 대상 기준의 상태를 지운다.
        /// dt는 후보가 보인 시간을 세는 데만 쓴다(0 이하, NaN, 무한대는 0). checkDistance는 0 이상(무한대 허용).
        /// isVisible은 할당을 피하려면 부르는 쪽이 캐시해 둔다. buffer는 후보 목록으로 다시 채운다.
        /// </summary>
        public Unit Update(float dt, UnitRegistry registry, Vector3 position, float checkDistance,
            Func<Unit, bool> isVisible, List<Unit> buffer, out bool visible, out bool changed)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            if (isVisible == null)
            {
                throw new ArgumentNullException(nameof(isVisible));
            }

            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            if (!(checkDistance >= 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(checkDistance));
            }

            if (!(dt > 0f) || float.IsInfinity(dt))
            {
                dt = 0f;
            }

            registry.GetUnits(Team.Player, UnitLifeState.Alive, buffer);
            var checkDistanceSquared = (double)checkDistance * checkDistance;
            Unit nearest = null;
            var nearestDistanceSquared = double.PositiveInfinity;
            var nearestVisible = false;
            Unit nearestSeen = null;
            var nearestSeenDistanceSquared = double.PositiveInfinity;
            var currentFound = false;
            var currentVisible = false;
            var currentDistanceSquared = double.PositiveInfinity;
            for (var i = 0; i < buffer.Count; i++)
            {
                var player = buffer[i];
                if (player.IsRemoved)
                {
                    continue;
                }

                var x = (double)player.Position.X - position.X;
                var z = (double)player.Position.Z - position.Z;
                var distanceSquared = x * x + z * z;
                // 유한한 거리만 비교한다(NaN과 무한대는 어느 비교도 통과하지 못한다).
                if (!(distanceSquared < double.PositiveInfinity))
                {
                    continue;
                }

                var withinCheck = distanceSquared <= checkDistanceSquared;
                var seen = !withinCheck || isVisible(player);
                if (withinCheck && seen && distanceSquared < nearestSeenDistanceSquared)
                {
                    nearestSeen = player;
                    nearestSeenDistanceSquared = distanceSquared;
                }

                if (distanceSquared < nearestDistanceSquared)
                {
                    nearest = player;
                    nearestDistanceSquared = distanceSquared;
                    nearestVisible = seen;
                }

                if (ReferenceEquals(player, Current) && withinCheck)
                {
                    currentFound = true;
                    currentVisible = seen;
                    currentDistanceSquared = distanceSquared;
                }
            }

            var previous = Current;
            if (!currentFound)
            {
                // 처음이거나 지금 대상을 놓았다. 보이는 가장 가까운 플레이어, 없으면 가장 가까운 플레이어.
                ClearCandidate();
                if (nearestSeen != null)
                {
                    Current = nearestSeen;
                    visible = true;
                }
                else
                {
                    Current = nearest;
                    visible = nearest != null && nearestVisible;
                }

                changed = !ReferenceEquals(previous, Current);
                return Current;
            }

            if (currentVisible)
            {
                ClearCandidate();
                if (nearestSeen != null && !ReferenceEquals(nearestSeen, Current)
                    && Math.Sqrt(nearestSeenDistanceSquared) + CloserSwitchMargin <= Math.Sqrt(currentDistanceSquared))
                {
                    Current = nearestSeen;
                }

                visible = true;
                changed = !ReferenceEquals(previous, Current);
                return Current;
            }

            // 지금 대상이 가려졌다. 보이는 다른 플레이어가 유예만큼 이어서 보여야 바꾼다.
            if (nearestSeen == null)
            {
                ClearCandidate();
            }
            else
            {
                if (!ReferenceEquals(candidate, nearestSeen))
                {
                    candidate = nearestSeen;
                    candidateVisibleTime = 0d;
                }

                candidateVisibleTime += dt;
                if (candidateVisibleTime >= SwitchVisibleDelay)
                {
                    Current = nearestSeen;
                    ClearCandidate();
                    visible = true;
                    changed = true;
                    return Current;
                }
            }

            visible = false;
            changed = false;
            return Current;
        }

        private void ClearCandidate()
        {
            candidate = null;
            candidateVisibleTime = 0d;
        }
    }
}
