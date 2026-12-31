using System;

namespace Game.Core
{
    /// <summary>가짜 산타의 썰매(#356) 수치. 만든 뒤에는 바뀌지 않는다.</summary>
    public sealed class SantaSledSettings
    {
        /// <summary>바닥에 경로를 알린 뒤 떠날 때까지의 시간, 초.</summary>
        public float WarningTime { get; }

        /// <summary>썰매가 가는 가장 먼 거리, m.</summary>
        public float Distance { get; }

        /// <summary>썰매의 속도, 초당 m.</summary>
        public float Speed { get; }

        /// <summary>처음 부딪힌 플레이어가 받는 피해.</summary>
        public int Damage { get; }

        /// <summary>끌려가다 벽, 상자, 얼음 기둥에 부딪히면 더 받는 피해.</summary>
        public int CrashDamage { get; }

        /// <summary>끌려가다 벽, 상자, 얼음 기둥에 부딪히면 기절하는 시간, 초.</summary>
        public float CrashStun { get; }

        public SantaSledSettings(float warningTime, float distance, float speed, int damage, int crashDamage, float crashStun)
        {
            WarningTime = Check(warningTime, nameof(warningTime));
            Distance = Check(distance, nameof(distance));
            Speed = Check(speed, nameof(speed));
            Damage = damage >= 1 ? damage : throw new ArgumentOutOfRangeException(nameof(damage));
            CrashDamage = crashDamage >= 1 ? crashDamage : throw new ArgumentOutOfRangeException(nameof(crashDamage));
            CrashStun = Check(crashStun, nameof(crashStun));
        }

        private static float Check(float value, string name)
        {
            return value > 0f && !float.IsInfinity(value) ? value : throw new ArgumentOutOfRangeException(name);
        }
    }
}
