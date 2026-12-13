using System;

namespace Game.Core
{
    /// <summary>
    /// 스킬이나 궁극기 하나의 시간 수치. 효과의 세부 수치는 캐릭터별 정의가 가진다. 만든 뒤에는 바뀌지 않는다.
    /// </summary>
    public sealed class AbilityDefinition
    {
        /// <summary>재사용 대기, 초. 효과가 끝난 순간부터 센다(지속 시간이 0이면 쓰는 순간부터). 0 이상.</summary>
        public float Cooldown { get; }

        /// <summary>지속 시간, 초. 0이면 쓰는 순간 시작하고 바로 끝난다. 0 이상.</summary>
        public float Duration { get; }

        public AbilityDefinition(float cooldown, float duration)
        {
            // 유한한 0 이상만 받는다. 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (!(cooldown >= 0f) || float.IsInfinity(cooldown))
            {
                throw new ArgumentOutOfRangeException(nameof(cooldown));
            }

            if (!(duration >= 0f) || float.IsInfinity(duration))
            {
                throw new ArgumentOutOfRangeException(nameof(duration));
            }

            Cooldown = cooldown;
            Duration = duration;
        }
    }
}
