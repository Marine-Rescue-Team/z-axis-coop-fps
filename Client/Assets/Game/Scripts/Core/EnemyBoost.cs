using System;

namespace Game.Core
{
    /// <summary>적에게 보이는 강화 표시(#354). 서버가 그대로 클라에 보낸다.</summary>
    [Flags]
    public enum EnemyBoostFlags : byte
    {
        None = 0,

        /// <summary>이동 속도 강화. 발밑 하늘색 오오라.</summary>
        Speed = 1,

        /// <summary>공격력 강화. 몸통 붉은 오오라.</summary>
        Attack = 2,
    }

    /// <summary>장난감 병정의 북이 주는 강화의 수치. 만든 뒤에는 바뀌지 않는다.</summary>
    public sealed class EnemyBoostSettings
    {
        /// <summary>이동 속도에 곱하는 배율.</summary>
        public float SpeedMultiplier { get; }

        /// <summary>이동 속도 강화가 이어지는 시간, 초.</summary>
        public float SpeedDuration { get; }

        /// <summary>공격 피해에 곱하는 배율.</summary>
        public float DamageMultiplier { get; }

        /// <summary>공격력 강화가 이어지는 시간, 초.</summary>
        public float DamageDuration { get; }

        /// <summary>북이 남아 있는 동안 강화를 다시 거는 간격, 초.</summary>
        public float Interval { get; }

        public EnemyBoostSettings(float speedMultiplier, float speedDuration, float damageMultiplier, float damageDuration,
            float interval)
        {
            SpeedMultiplier = Check(speedMultiplier, nameof(speedMultiplier));
            SpeedDuration = Check(speedDuration, nameof(speedDuration));
            DamageMultiplier = Check(damageMultiplier, nameof(damageMultiplier));
            DamageDuration = Check(damageDuration, nameof(damageDuration));
            Interval = Check(interval, nameof(interval));
        }

        private static float Check(float value, string name)
        {
            return value > 0f && !float.IsInfinity(value) ? value : throw new ArgumentOutOfRangeException(name);
        }
    }

    /// <summary>
    /// 적 하나에 걸린 강화. 다시 걸면 배율은 겹치지 않고 남은 시간만 처음부터 센다.
    /// 건 쪽(북)이 사라져도 걸려 있던 시간은 채우고 끝난다.
    /// </summary>
    public sealed class EnemyBoost
    {
        private EnemyBoostSettings settings;
        private float speedRemaining;
        private float damageRemaining;

        public float SpeedMultiplier => speedRemaining > 0f ? settings.SpeedMultiplier : 1f;

        public float DamageMultiplier => damageRemaining > 0f ? settings.DamageMultiplier : 1f;

        public EnemyBoostFlags Flags => (speedRemaining > 0f ? EnemyBoostFlags.Speed : EnemyBoostFlags.None)
                                        | (damageRemaining > 0f ? EnemyBoostFlags.Attack : EnemyBoostFlags.None);

        public void Apply(EnemyBoostSettings boost)
        {
            settings = boost ?? throw new ArgumentNullException(nameof(boost));
            speedRemaining = boost.SpeedDuration;
            damageRemaining = boost.DamageDuration;
        }

        /// <summary>시간을 흘린다. 0 이하, NaN, 무한대는 무시한다.</summary>
        public void Tick(float deltaTime)
        {
            if (deltaTime > 0f && !float.IsInfinity(deltaTime))
            {
                speedRemaining = Math.Max(0f, speedRemaining - deltaTime);
                damageRemaining = Math.Max(0f, damageRemaining - deltaTime);
            }
        }

        public void Clear()
        {
            speedRemaining = 0f;
            damageRemaining = 0f;
        }
    }
}
