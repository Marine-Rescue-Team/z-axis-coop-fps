using System;

namespace Game.Core
{
    /// <summary>
    /// 파괴 가능한 물체(상자 등). 유닛이 아닌 피해 대상이고 어느 편도 아니다(Team.Environment).
    /// 체력이 0이 되면 부서지고, 부서진 뒤에는 피해를 받지 않는다. 돌진은 체력과 상관없이 Break로 바로 부순다(ChargeBreaker).
    /// UnitRegistry를 거치지 않으므로 이 물체에 입힌 피해로는 궁극기 게이지가 차지 않는다.
    /// 위치와 크기는 모른다. 무엇이 닿았는지는 바깥 계층(콜라이더)이 정한다.
    /// </summary>
    public sealed class Destructible : IDamageable
    {
        public Team Team => Team.Environment;
        public int MaxHealth { get; }
        public int CurrentHealth { get; private set; }
        public bool IsBroken => CurrentHealth <= 0;
        public bool CanBeDamaged => !IsBroken;

        /// <summary>
        /// 피해를 받아 체력이 깎였다. 부순 피해에도 Broken보다 먼저 불리며, 그때 물체는 이미 부서진 상태다.
        /// Break로 부술 때는 불리지 않는다.
        /// </summary>
        public event Action<Destructible, DamageInfo> Damaged;

        /// <summary>부서졌다(피해로든 Break로든). 한 물체에 한 번만 올린다.</summary>
        public event Action<Destructible> Broken;

        public Destructible(int maxHealth)
        {
            if (maxHealth <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxHealth));
            }

            MaxHealth = maxHealth;
            CurrentHealth = maxHealth;
        }

        public void TakeDamage(DamageInfo damage)
        {
            if (!CanBeDamaged || damage.Amount <= 0)
            {
                return;
            }

            // 이 피해가 부쉈는지를 이벤트보다 먼저 정한다(Gate와 같다).
            // Damaged를 듣는 쪽이 다시 피해를 주거나 Break해도 Broken은 그 호출에서 한 번만 불린다.
            CurrentHealth = Math.Max(0, CurrentHealth - damage.Amount);
            var broken = IsBroken;
            try
            {
                Damaged?.Invoke(this, damage);
            }
            finally
            {
                // Damaged를 듣는 쪽이 예외를 던져도 Broken은 올린다. 예외는 그대로 호출자에게 간다.
                if (broken)
                {
                    Broken?.Invoke(this);
                }
            }
        }

        /// <summary>체력과 상관없이 바로 부순다. 체력은 0이 되고 Broken을 올린다. 이미 부서졌으면 아무 일도 하지 않고 false.</summary>
        public bool Break()
        {
            if (IsBroken)
            {
                return false;
            }

            CurrentHealth = 0;
            Broken?.Invoke(this);
            return true;
        }
    }
}
