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
    }
}
