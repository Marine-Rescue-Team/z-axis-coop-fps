using System;

namespace Game.Core
{
    /// <summary>고드름 기믹(#359)의 수치. 만든 뒤에는 바뀌지 않는다.</summary>
    public sealed class IcicleSettings
    {
        /// <summary>파괴 가능할 때의 체력.</summary>
        public int MaxHealth { get; }

        /// <summary>자라서 파괴할 수 있게 되기까지의 초.</summary>
        public float FormingTime { get; }

        /// <summary>파괴한 뒤 낙하 범위를 보이고 떨어지기까지의 초.</summary>
        public float WarningTime { get; }

        /// <summary>떨어진 뒤 다시 자라기 시작하기까지의 초.</summary>
        public float RegrowTime { get; }

        /// <summary>떨어진 자리의 플레이어, 일반 적, 보스가 똑같이 받는 피해.</summary>
        public int Damage { get; }

        /// <summary>낙하 범위의 반지름, m.</summary>
        public float Radius { get; }

        public IcicleSettings(int maxHealth, float formingTime, float warningTime, float regrowTime, int damage, float radius)
        {
            // 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (maxHealth < 1 || damage < 0 || !IsPositive(formingTime) || !IsPositive(warningTime) || !IsPositive(regrowTime)
                || !IsPositive(radius))
            {
                throw new ArgumentOutOfRangeException(nameof(maxHealth),
                    $"고드름 수치가 잘못됐다: 체력 {maxHealth}, 형성 {formingTime}, 경고 {warningTime}, 재생성 {regrowTime}, 피해 {damage}, 반지름 {radius}");
            }

            MaxHealth = maxHealth;
            FormingTime = formingTime;
            WarningTime = warningTime;
            RegrowTime = regrowTime;
            Damage = damage;
            Radius = radius;
        }

        private static bool IsPositive(float value) => value > 0f && !float.IsInfinity(value);
    }
}
