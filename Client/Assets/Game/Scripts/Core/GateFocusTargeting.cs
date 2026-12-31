using System;
using System.Collections.Generic;
using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 거점을 주 목표로 삼는 적(보스)이 지금 쫓을 플레이어를 정한다. 쫓을 플레이어가 없으면 거점이 목표다.
    /// <list type="bullet">
    /// <item>새로 쫓기 시작하는 것은 언제나 시작 거리 안의 보이는 플레이어뿐이고, 그 가운데 가장 가까운 쪽이다.</item>
    /// <item>쫓던 플레이어는 포기 거리 안에 있는 동안 붙잡아 둔다. 쓰러지거나, 멀어지거나, 오래 가려지면 놓는다.
    /// 놓았을 때 새로 쫓을 플레이어가 없으면 거점으로 돌아간다.</item>
    /// <item>쫓는 중에 다른 플레이어로 바꾸는 것은 그쪽이 CloserSwitchMargin 이상 가깝거나, 쫓던 쪽이 SwitchVisibleDelay 이상 가려졌을 때다.</item>
    /// </list>
    /// 순수 C#이고, 시야 판정은 부르는 쪽이 넘긴다.
    /// </summary>
    public sealed class GateFocusTargeting
    {
        private readonly GateFocusSettings settings;
        private double hiddenTime;

        /// <summary>지금 쫓는 플레이어. null이면 거점이 목표다.</summary>
        public Unit Chased { get; private set; }

        public GateFocusTargeting(GateFocusSettings settings)
        {
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        /// <summary>거점을 목표로 되돌린다. 기절하거나 붙잡혔을 때 부른다.</summary>
        public void Reset()
        {
            Chased = null;
            hiddenTime = 0d;
        }

        /// <summary>
        /// 쫓을 플레이어를 돌려준다(null이면 거점). visible은 그 플레이어가 보이는지, changed는 이번에 목표가 바뀌었는지다.
        /// dt가 0 이하, NaN, 무한대이면 가려진 시간이 흐르지 않는다. buffer는 후보 목록으로 다시 채운다.
        /// </summary>
        public Unit Update(float dt, UnitRegistry registry, Vector3 position, Func<Unit, bool> isVisible,
            List<Unit> buffer, out bool visible, out bool changed)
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

            var previous = Chased;
            registry.GetUnits(Team.Player, UnitLifeState.Alive, buffer);
            Unit newcomer = null;
            var newcomerDistance = double.PositiveInfinity;
            var kept = false;
            var keptVisible = false;
            var keptDistance = double.PositiveInfinity;
            for (var i = 0; i < buffer.Count; i++)
            {
                var player = buffer[i];
                if (player.IsRemoved)
                {
                    continue;
                }

                var x = (double)player.Position.X - position.X;
                var z = (double)player.Position.Z - position.Z;
                var distance = Math.Sqrt(x * x + z * z);
                if (ReferenceEquals(player, previous))
                {
                    kept = distance <= settings.ChaseGiveUpDistance;
                    keptVisible = kept && isVisible(player);
                    keptDistance = distance;
                }
                else if (distance <= settings.ChaseStartDistance && distance < newcomerDistance && isVisible(player))
                {
                    newcomer = player;
                    newcomerDistance = distance;
                }
            }

            if (kept)
            {
                hiddenTime = keptVisible ? 0d : hiddenTime + (dt > 0f && !float.IsInfinity(dt) ? dt : 0d);
                kept = hiddenTime < settings.ChaseHiddenGiveUpTime;
            }

            var switches = newcomer != null && (!kept
                || (keptVisible
                    ? newcomerDistance + RangedTargetTracker.CloserSwitchMargin <= keptDistance
                    : hiddenTime >= RangedTargetTracker.SwitchVisibleDelay));
            if (switches || !kept)
            {
                Chased = newcomer;
                hiddenTime = 0d;
                visible = newcomer != null;
            }
            else
            {
                visible = keptVisible;
            }

            changed = !ReferenceEquals(previous, Chased);
            return Chased;
        }
    }
}
