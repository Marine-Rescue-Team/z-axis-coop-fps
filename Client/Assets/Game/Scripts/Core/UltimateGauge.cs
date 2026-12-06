using System;

namespace Game.Core
{
    /// <summary>
    /// 캐릭터 하나의 궁극기 게이지. 주인이 일반 공격(DamageKind.NormalAttack)으로 입힌 피해 1당 1씩 찬다.
    /// 스킬, 지형 장치 피해로는 차지 않는다. 주인 유닛과 별개 객체라 쓰러지고 부활해도 값이 유지된다.
    /// 만들 때 UnitRegistry.UnitDamaged를 듣는다. 입힌 피해는 DamageInfo.Amount(요청한 피해량)로 센다.
    /// </summary>
    public sealed class UltimateGauge
    {
        public Unit Owner { get; }

        /// <summary>최대치. 1 이상.</summary>
        public int Max { get; }

        /// <summary>지금 값. 0과 Max 사이.</summary>
        public int Current { get; private set; }

        public bool IsFull => Current >= Max;

        /// <summary>true이면 차지 않는다. 궁극기 효과 중에 게이지를 막을 때 쓴다.</summary>
        public bool ChargeBlocked { get; set; }

        /// <summary>Current가 바뀌었다.</summary>
        public event Action<UltimateGauge> Changed;

        public UltimateGauge(UnitRegistry registry, Unit owner, int max)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            Owner = owner ?? throw new ArgumentNullException(nameof(owner));
            if (max < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(max));
            }

            Max = max;
            registry.UnitDamaged += (_, damage) => Charge(damage);
        }

        /// <summary>
        /// 피해 하나를 센다. 주인이 입힌 일반 공격 피해이고 막혀 있지 않을 때만 Amount만큼 차며, Max에서 멈춘다.
        /// 보통은 UnitRegistry.UnitDamaged가 부르므로 직접 부를 일은 없다.
        /// </summary>
        public void Charge(DamageInfo damage)
        {
            if (ChargeBlocked || damage.Attacker != Owner || damage.Kind != DamageKind.NormalAttack
                || damage.Amount <= 0 || IsFull)
            {
                return;
            }

            // Amount가 아주 커도 넘치지 않게 남은 양과 비교한다.
            Current = damage.Amount >= Max - Current ? Max : Current + damage.Amount;
            Changed?.Invoke(this);
        }

        /// <summary>가득 차 있으면 0으로 비우고 true. 아니면 아무 일도 하지 않고 false.</summary>
        public bool TryConsume()
        {
            if (!IsFull)
            {
                return false;
            }

            Current = 0;
            Changed?.Invoke(this);
            return true;
        }
    }
}
