using System;

namespace Game.Core
{
    /// <summary>
    /// 플레이어 캐릭터 하나의 전투 묶음(유닛, 무기, 궁극기 게이지, 스킬). 아군 버프가 대상을 고를 때도 이 단위로 본다.
    /// </summary>
    public sealed class Hero
    {
        public Unit Unit { get; }
        public Attack Attack { get; }
        public UltimateGauge Gauge { get; }
        public AbilitySet Abilities { get; }

        /// <summary>
        /// 이동 속도 배율. 기본 1, 0 초과. 이동(#24)이 들어오면 UnitMotorDriver.SpeedMultiplier에 이 값을 넘긴다.
        /// </summary>
        public float MoveSpeedMultiplier
        {
            get => moveSpeedMultiplier;
            set
            {
                // 유한한 양수만 받는다. 조건을 뒤집어 써서 NaN도 걸러낸다.
                if (!(value > 0f) || float.IsInfinity(value))
                {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }

                moveSpeedMultiplier = value;
            }
        }

        private float moveSpeedMultiplier = 1f;

        public Hero(Unit unit, Attack attack, UltimateGauge gauge, AbilitySet abilities)
        {
            Unit = unit ?? throw new ArgumentNullException(nameof(unit));
            Attack = attack ?? throw new ArgumentNullException(nameof(attack));
            Gauge = gauge ?? throw new ArgumentNullException(nameof(gauge));
            Abilities = abilities ?? throw new ArgumentNullException(nameof(abilities));
            if (attack.Owner != unit)
            {
                throw new ArgumentException("무기의 주인이 다르다.", nameof(attack));
            }

            if (gauge.Owner != unit)
            {
                throw new ArgumentException("게이지의 주인이 다르다.", nameof(gauge));
            }

            if (abilities.Owner != unit || abilities.Gauge != gauge)
            {
                throw new ArgumentException("스킬 묶음의 주인이나 게이지가 다르다.", nameof(abilities));
            }
        }
    }
}
