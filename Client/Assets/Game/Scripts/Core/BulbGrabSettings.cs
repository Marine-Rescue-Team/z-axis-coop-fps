using System;

namespace Game.Core
{
    /// <summary>트리 맨의 전구 장식 그랩(#355) 수치. 만든 뒤에는 바뀌지 않는다.</summary>
    public sealed class BulbGrabSettings
    {
        /// <summary>던지기 전에 겨누는 선을 보이는 시간, 초.</summary>
        public float AimTime { get; }

        /// <summary>전구가 날아가는 가장 먼 거리, m. 이 안에 보이는 플레이어가 있어야 쓴다.</summary>
        public float Range { get; }

        /// <summary>전구가 날아가고 플레이어를 끌고 오는 속도, 초당 m.</summary>
        public float Speed { get; }

        /// <summary>맞은 플레이어와 부딪힌 상자가 받는 피해.</summary>
        public int Damage { get; }

        /// <summary>끌려온 플레이어가 멈추는 자리. 보스 가운데에서 수평 거리, m.</summary>
        public float PullStopDistance { get; }

        public BulbGrabSettings(float aimTime, float range, float speed, int damage, float pullStopDistance)
        {
            AimTime = Check(aimTime, nameof(aimTime));
            Range = Check(range, nameof(range));
            Speed = Check(speed, nameof(speed));
            Damage = damage >= 1 ? damage : throw new ArgumentOutOfRangeException(nameof(damage));
            PullStopDistance = Check(pullStopDistance, nameof(pullStopDistance));
        }

        private static float Check(float value, string name)
        {
            return value > 0f && !float.IsInfinity(value) ? value : throw new ArgumentOutOfRangeException(name);
        }
    }
}
