using System;
using System.Collections.Generic;
using System.Numerics;

namespace Game.Core
{
    public static class TargetSelector
    {
        /// <summary>
        /// 수평으로 가장 가까운 살아 있는 플레이어를 고른다. 무적 상태도 포함하며, 같은 거리면 먼저 만들어진 유닛을 고른다.
        /// 대상이 없으면 null. buffer는 후보 목록으로 다시 채우므로 미리 용량을 확보해 재사용할 수 있다.
        /// </summary>
        public static Unit NearestAlivePlayer(UnitRegistry registry, Vector3 position, List<Unit> buffer)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            if (buffer == null)
            {
                throw new ArgumentNullException(nameof(buffer));
            }

            registry.GetUnits(Team.Player, UnitLifeState.Alive, buffer);
            Unit nearest = null;
            var nearestDistanceSquared = double.PositiveInfinity;
            foreach (var player in buffer)
            {
                if (player.IsRemoved)
                {
                    continue;
                }

                var x = (double)player.Position.X - position.X;
                var z = (double)player.Position.Z - position.Z;
                var distanceSquared = x * x + z * z;
                // 유한한 거리만 비교한다. 후보는 생성 순서이므로 거리가 같으면 앞선 유닛을 그대로 둔다.
                if (distanceSquared < nearestDistanceSquared)
                {
                    nearest = player;
                    nearestDistanceSquared = distanceSquared;
                }
            }

            return nearest;
        }

        /// <summary>
        /// 원거리 적의 대상을 고른다. checkDistance(수평, m) 안의 살아 있는 플레이어마다 isVisible을 한 번씩 불러,
        /// 보이는 플레이어 가운데 수평으로 가장 가까운 쪽을 고르고 visible을 true로 둔다.
        /// 보이는 플레이어가 없으면 NearestAlivePlayer와 같은 플레이어를 고른다. 그 플레이어가 checkDistance 안이면 가려진 것이라
        /// visible은 false, 밖이면 검사하지 않았으므로 true다(어차피 다가가야 하는 거리라 가렸는지 볼 필요가 없다).
        /// 대상이 없으면 null, visible은 false. 거리가 같으면 먼저 만들어진 유닛을 고른다. 무적 상태도 포함한다.
        /// checkDistance는 0 이상(무한대 허용). isVisible은 할당을 피하려면 부르는 쪽이 캐시해 둔다.
        /// </summary>
        public static Unit NearestVisibleOrNearestPlayer(UnitRegistry registry, Vector3 position, float checkDistance,
            Func<Unit, bool> isVisible, List<Unit> buffer, out bool visible)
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

            registry.GetUnits(Team.Player, UnitLifeState.Alive, buffer);
            var checkDistanceSquared = (double)checkDistance * checkDistance;
            Unit nearest = null;
            var nearestDistanceSquared = double.PositiveInfinity;
            var nearestVisible = false;
            Unit nearestSeen = null;
            var nearestSeenDistanceSquared = double.PositiveInfinity;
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

                var seen = true;
                if (distanceSquared <= checkDistanceSquared)
                {
                    seen = isVisible(player);
                    if (seen && distanceSquared < nearestSeenDistanceSquared)
                    {
                        nearestSeen = player;
                        nearestSeenDistanceSquared = distanceSquared;
                    }
                }

                if (distanceSquared < nearestDistanceSquared)
                {
                    nearest = player;
                    nearestDistanceSquared = distanceSquared;
                    nearestVisible = seen;
                }
            }

            if (nearestSeen != null)
            {
                visible = true;
                return nearestSeen;
            }

            visible = nearest != null && nearestVisible;
            return nearest;
        }
    }
}
