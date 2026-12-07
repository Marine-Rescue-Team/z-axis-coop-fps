using System;

namespace Game.Core
{
    /// <summary>
    /// 몸으로 막기 조향 수치. 만든 뒤에는 바뀌지 않는다.
    /// </summary>
    public sealed class BlockSteeringSettings
    {
        /// <summary>근접형 적(배불뚝이) 기준 임시 수치.</summary>
        public static BlockSteeringSettings Default { get; } =
            new BlockSteeringSettings(lookAhead: 2f, sideHoldTime: 0.5f, clearance: 0.2f);

        /// <summary>
        /// 앞을 보는 거리(m). 원하는 방향으로 잰 자기 표면과 상대 표면 사이의 틈이 이 값 이하인 것만 막는 것으로 본다.
        /// 0보다 크다.
        /// </summary>
        public float LookAhead { get; }

        /// <summary>한번 고른 쪽을 유지하는 시간(초). 0 이상이다. 0이면 매 스텝 다시 고른다.</summary>
        public float SideHoldTime { get; }

        /// <summary>경로 폭에 더하는 여유(m). 경로 폭 = 자기 반지름 + 상대 반지름 + 이 값. 0 이상이다.</summary>
        public float Clearance { get; }

        public BlockSteeringSettings(float lookAhead, float sideHoldTime, float clearance)
        {
            // 조건을 뒤집어 써서 NaN도 걸러낸다. 무한대는 따로 막는다.
            if (!(lookAhead > 0f) || float.IsInfinity(lookAhead))
            {
                throw new ArgumentOutOfRangeException(nameof(lookAhead));
            }

            if (!(sideHoldTime >= 0f) || float.IsInfinity(sideHoldTime))
            {
                throw new ArgumentOutOfRangeException(nameof(sideHoldTime));
            }

            if (!(clearance >= 0f) || float.IsInfinity(clearance))
            {
                throw new ArgumentOutOfRangeException(nameof(clearance));
            }

            LookAhead = lookAhead;
            SideHoldTime = sideHoldTime;
            Clearance = clearance;
        }
    }
}
