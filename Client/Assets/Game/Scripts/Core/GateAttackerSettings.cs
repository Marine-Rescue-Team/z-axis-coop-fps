using System;

namespace Game.Core
{
    /// <summary>
    /// 거점만 공격하는 적(심술궂은 배불뚝이)의 행동 수치. 공격 수치(피해, 간격, 사거리)는 AttackDefinition에 있다.
    /// 만든 뒤에는 바뀌지 않는다.
    /// </summary>
    public sealed class GateAttackerSettings
    {
        /// <summary>기획의 임시 수치: 거점 도착 약 1.5초 뒤부터 공격.</summary>
        public const float DefaultArrivalDelay = 1.5f;

        /// <summary>거점이 사거리 안에 들어온 뒤 첫 공격까지 기다리는 시간, 초. 0 이상, 유한.</summary>
        public float ArrivalDelay { get; }

        public GateAttackerSettings(float arrivalDelay = DefaultArrivalDelay)
        {
            // 조건을 뒤집어 써서 NaN도 걸러낸다. 무한대는 따로 막는다.
            if (!(arrivalDelay >= 0f) || float.IsInfinity(arrivalDelay))
            {
                throw new ArgumentOutOfRangeException(nameof(arrivalDelay));
            }

            ArrivalDelay = arrivalDelay;
        }
    }
}
