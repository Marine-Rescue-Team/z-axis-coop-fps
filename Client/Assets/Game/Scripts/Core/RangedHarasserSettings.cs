using System;

namespace Game.Core
{
    /// <summary>키다리의 이동, 투척물, 넉백 수치. 만든 뒤에는 바뀌지 않는다.</summary>
    public sealed class RangedHarasserSettings
    {
        /// <summary>대상과 유지하려는 수평 거리, m. 0 초과.</summary>
        public float PreferredDistance { get; }

        /// <summary>선호 거리 양옆에서 좌우로 움직이는 범위, m. 0 이상.</summary>
        public float DistanceTolerance { get; }

        /// <summary>좌우로 움직이는 동안 방향을 바꾸는 간격, 초. 0 초과.</summary>
        public float StrafeSwitchInterval { get; }

        /// <summary>투척물이 목표 지점까지 날아가는 시간, 초. 0 초과.</summary>
        public float ProjectileFlightTime { get; }

        /// <summary>폭발 피해를 판정할 반경, m. 0 초과.</summary>
        public float BlastRadius { get; }

        /// <summary>폭발에 맞은 유닛을 밀어내는 거리, m. 0 이상.</summary>
        public float KnockbackDistance { get; }

        /// <summary>밀어내는 시간, 초. 0이면 한 번에 민다.</summary>
        public float KnockbackDuration { get; }

        public RangedHarasserSettings(float preferredDistance, float distanceTolerance, float strafeSwitchInterval,
            float projectileFlightTime, float blastRadius, float knockbackDistance, float knockbackDuration)
        {
            PreferredDistance = CheckPositive(preferredDistance, nameof(preferredDistance));
            DistanceTolerance = CheckNonNegative(distanceTolerance, nameof(distanceTolerance));
            StrafeSwitchInterval = CheckPositive(strafeSwitchInterval, nameof(strafeSwitchInterval));
            ProjectileFlightTime = CheckPositive(projectileFlightTime, nameof(projectileFlightTime));
            BlastRadius = CheckPositive(blastRadius, nameof(blastRadius));
            KnockbackDistance = CheckNonNegative(knockbackDistance, nameof(knockbackDistance));
            KnockbackDuration = CheckNonNegative(knockbackDuration, nameof(knockbackDuration));
        }

        private static float CheckPositive(float value, string name)
        {
            // 조건을 뒤집어서 NaN도 걸러낸다.
            if (!(value > 0f) || float.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(name);
            }

            return value;
        }

        private static float CheckNonNegative(float value, string name)
        {
            if (!(value >= 0f) || float.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(name);
            }

            return value;
        }
    }
}
