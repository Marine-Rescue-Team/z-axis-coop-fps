using System;

namespace Game.Core
{
    /// <summary>키다리(와 같은 방식으로 다가가 쏘는 보스)의 이동, 투척물, 넉백 수치. 만든 뒤에는 바뀌지 않는다.</summary>
    public sealed class RangedHarasserSettings
    {
        /// <summary>대상에게 다가가 서는 수평 거리, m. 0 초과.</summary>
        public float PreferredDistance { get; }

        /// <summary>선 뒤에 대상이 유지 거리보다 이만큼 더 멀어져야 다시 다가간다, m. 0 이상.</summary>
        public float DistanceTolerance { get; }

        /// <summary>투척물이 목표 지점까지 날아가는 시간, 초. 0 초과.</summary>
        public float ProjectileFlightTime { get; }

        /// <summary>폭발 피해를 판정할 반경, m. 0 초과.</summary>
        public float BlastRadius { get; }

        /// <summary>폭발에 맞은 유닛을 밀어내는 거리, m. 0 이상.</summary>
        public float KnockbackDistance { get; }

        /// <summary>밀어내는 시간, 초. 0이면 한 번에 민다.</summary>
        public float KnockbackDuration { get; }

        /// <summary>true(키다리)이면 서 있을 때만 공격한다. false(보스)이면 다가가면서도 사거리 안이면 공격한다.</summary>
        public bool StopsToAttack { get; }

        /// <summary>StopsToAttack일 때 선 뒤 첫 공격까지 겨누는 시간, 초. 0 이상.</summary>
        public float AimTime { get; }

        /// <summary>
        /// true(트리 맨의 전구)이면 투척물이 범위 피해 없이 하나만 맞힌다. 떨어진 곳에서 BlastRadius(맞는 판정 여유) 안의
        /// 플레이어나 상자 가운데 가장 가까운 하나다(SingleHitRule). 거점과 다른 적은 맞히지 않는다.
        /// false(키다리)이면 BlastRadius 안의 피해 대상 모두에게 폭발 피해를 준다.
        /// </summary>
        public bool SingleTarget { get; }

        public RangedHarasserSettings(float preferredDistance, float distanceTolerance, float projectileFlightTime,
            float blastRadius, float knockbackDistance, float knockbackDuration,
            bool stopsToAttack = true, bool singleTarget = false, float aimTime = 0f)
        {
            PreferredDistance = CheckPositive(preferredDistance, nameof(preferredDistance));
            DistanceTolerance = CheckNonNegative(distanceTolerance, nameof(distanceTolerance));
            ProjectileFlightTime = CheckPositive(projectileFlightTime, nameof(projectileFlightTime));
            BlastRadius = CheckPositive(blastRadius, nameof(blastRadius));
            KnockbackDistance = CheckNonNegative(knockbackDistance, nameof(knockbackDistance));
            KnockbackDuration = CheckNonNegative(knockbackDuration, nameof(knockbackDuration));
            StopsToAttack = stopsToAttack;
            AimTime = CheckNonNegative(aimTime, nameof(aimTime));
            SingleTarget = singleTarget;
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
