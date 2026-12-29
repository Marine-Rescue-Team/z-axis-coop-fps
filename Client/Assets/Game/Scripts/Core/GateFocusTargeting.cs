using System;
using System.Collections.Generic;
using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 거점을 주 목표로 삼는 적(보스)이 지금 쫓을 플레이어를 정한다. 쫓을 플레이어가 없으면 거점이 목표다.
    /// <list type="bullet">
    /// <item>거점이 목표일 때: 보이는 플레이어가 시작 거리 안에 있으면 그 가운데 가장 가까운 쪽을 쫓기 시작한다.</item>
    /// <item>쫓는 중: 포기 거리 안의 플레이어를 RangedTargetTracker 규칙으로 붙잡아 둔다. 그 거리 안에 아무도 없거나,
    /// 대상을 잃었는데 남은 플레이어가 가려져 있거나, 대상이 오래 가려져 있으면 거점으로 돌아간다.</item>
    /// </list>
    /// 순수 C#이고, 시야 판정은 부르는 쪽이 넘긴다.
    /// </summary>
    public sealed class GateFocusTargeting
    {
        private readonly GateFocusSettings settings;
        private readonly RangedTargetTracker tracker = new RangedTargetTracker();
        private double hiddenTime;

        /// <summary>지금 쫓는 플레이어. null이면 거점이 목표다.</summary>
        public Unit Chased { get; private set; }

        public GateFocusTargeting(GateFocusSettings settings)
        {
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        /// <summary>거점을 목표로 되돌린다. 풀 반환, 새 두뇌, 기절하거나 붙잡혔을 때 부른다.</summary>
        public void Reset()
        {
            tracker.Reset();
            Chased = null;
            hiddenTime = 0d;
        }

        /// <summary>
        /// 쫓을 플레이어를 돌려준다(null이면 거점). visible은 그 플레이어가 보이는지, changed는 이번에 목표가 바뀌었는지다.
        /// dt가 0 이하, NaN, 무한대이면 가려진 시간이 흐르지 않는다. isVisible과 buffer는 RangedTargetTracker.Update와 같다.
        /// </summary>
        public Unit Update(float dt, UnitRegistry registry, Vector3 position, Func<Unit, bool> isVisible,
            List<Unit> buffer, out bool visible, out bool changed)
        {
            var previous = Chased;
            var chasing = previous != null;
            var limit = chasing ? settings.ChaseGiveUpDistance : settings.ChaseStartDistance;
            if (!chasing)
            {
                // 붙잡아 둔 대상 없이 매번 새로 골라, 먼 플레이어 때문에 시작 거리 안의 플레이어를 놓치지 않는다.
                tracker.Reset();
            }

            var player = tracker.Update(dt, registry, position, limit, isVisible, buffer, out visible, out _);
            if (player == null || !IsWithin(player, position, limit)
                || (!visible && !ReferenceEquals(player, previous)))
            {
                player = null;
            }
            else if (visible || !ReferenceEquals(player, previous))
            {
                hiddenTime = 0d;
            }
            else
            {
                hiddenTime += dt > 0f && !float.IsInfinity(dt) ? dt : 0d;
                if (hiddenTime >= settings.ChaseHiddenGiveUpTime)
                {
                    player = null;
                }
            }

            if (player == null)
            {
                Reset();
                visible = false;
            }

            Chased = player;
            changed = !ReferenceEquals(previous, player);
            return player;
        }

        private static bool IsWithin(Unit player, Vector3 position, float limit)
        {
            var x = (double)player.Position.X - position.X;
            var z = (double)player.Position.Z - position.Z;
            return x * x + z * z <= (double)limit * limit;
        }
    }
}
