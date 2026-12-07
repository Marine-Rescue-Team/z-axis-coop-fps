using System;

namespace Game.Core
{
    /// <summary>
    /// 거리별 피해 감소의 수치. 만든 뒤에는 바뀌지 않는다.
    /// StartDistance까지 1배, StartDistance부터 EndDistance까지 MinMultiplier로 곧게 줄고, EndDistance부터는 MinMultiplier를 유지한다
    /// (사거리 안이면 끝까지 MinMultiplier. 사거리 밖은 Attack이 피해를 주지 않는다).
    /// </summary>
    public sealed class DamageFalloff
    {
        /// <summary>피해 배율이 4자리까지만 의미가 있으므로(Attack의 반올림) 최소 배율도 그 아래는 받지 않는다.</summary>
        public const float SmallestMultiplier = 0.0001f;

        /// <summary>줄기 시작하는 거리, m. 0 이상.</summary>
        public float StartDistance { get; }

        /// <summary>최소 배율에 닿는 거리, m. StartDistance 초과.</summary>
        public float EndDistance { get; }

        /// <summary>EndDistance부터의 배율. SmallestMultiplier 이상 1 이하.</summary>
        public float MinMultiplier { get; }

        public DamageFalloff(float startDistance, float endDistance, float minMultiplier)
        {
            // 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (!(startDistance >= 0f) || float.IsInfinity(startDistance))
            {
                throw new ArgumentOutOfRangeException(nameof(startDistance));
            }

            if (!(endDistance > startDistance) || float.IsInfinity(endDistance))
            {
                throw new ArgumentOutOfRangeException(nameof(endDistance));
            }

            if (!(minMultiplier >= SmallestMultiplier && minMultiplier <= 1f))
            {
                throw new ArgumentOutOfRangeException(nameof(minMultiplier));
            }

            StartDistance = startDistance;
            EndDistance = endDistance;
            MinMultiplier = minMultiplier;
        }

        /// <summary>distance(m)에서의 피해 배율. MinMultiplier 이상 1 이하. NaN이면 1(거리 검사는 Attack이 먼저 한다).</summary>
        public float MultiplierAt(float distance)
        {
            if (!(distance > StartDistance))
            {
                return 1f;
            }

            if (distance >= EndDistance)
            {
                return MinMultiplier;
            }

            // double로 계산한다. 그래도 남는 오차는 Attack이 배율을 소수 넷째 자리로 반올림할 때 없어진다.
            var t = ((double)distance - StartDistance) / ((double)EndDistance - StartDistance);
            return (float)(1.0 - (1.0 - MinMultiplier) * t);
        }
    }
}
