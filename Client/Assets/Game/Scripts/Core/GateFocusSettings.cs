using System;

namespace Game.Core
{
    /// <summary>거점을 주 목표로 삼는 적(보스)이 플레이어를 쫓고 포기하는 거리와 거점에 주는 피해. 만든 뒤에는 바뀌지 않는다.</summary>
    public sealed class GateFocusSettings
    {
        /// <summary>보이는 플레이어가 이 수평 거리(m) 안에 들어오면 쫓기 시작한다. 0 초과.</summary>
        public float ChaseStartDistance { get; }

        /// <summary>쫓던 플레이어가 이 수평 거리(m)보다 멀어지면 포기한다. 시작 거리보다 커야 경계에서 목표가 왔다 갔다 하지 않는다.</summary>
        public float ChaseGiveUpDistance { get; }

        /// <summary>쫓던 플레이어가 이만큼(초) 이어서 가려져 있으면 포기한다. 갈 수 없는 곳의 플레이어 앞에 서 있지 않게 한다. 0 초과.</summary>
        public float ChaseHiddenGiveUpTime { get; }

        /// <summary>한 번 맞힐 때 거점이 받는 피해. 플레이어가 받는 피해와 따로다. 1 이상.</summary>
        public int GateDamage { get; }

        public GateFocusSettings(float chaseStartDistance, float chaseGiveUpDistance, float chaseHiddenGiveUpTime,
            int gateDamage)
        {
            // 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (!(chaseStartDistance > 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(chaseStartDistance));
            }

            if (!(chaseGiveUpDistance > chaseStartDistance) || float.IsInfinity(chaseGiveUpDistance))
            {
                throw new ArgumentOutOfRangeException(nameof(chaseGiveUpDistance));
            }

            if (!(chaseHiddenGiveUpTime > 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(chaseHiddenGiveUpTime));
            }

            if (gateDamage < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(gateDamage));
            }

            ChaseStartDistance = chaseStartDistance;
            ChaseGiveUpDistance = chaseGiveUpDistance;
            ChaseHiddenGiveUpTime = chaseHiddenGiveUpTime;
            GateDamage = gateDamage;
        }
    }
}
