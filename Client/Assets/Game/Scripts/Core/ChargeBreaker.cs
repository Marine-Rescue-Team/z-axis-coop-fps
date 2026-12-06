using System;

namespace Game.Core
{
    /// <summary>
    /// 돌진 공통 규칙: 돌진 중에 닿은 파괴 가능한 물체는 체력과 상관없이 바로 부수고, 돌진은 막히지 않고 이어진다.
    /// 돌진기 하나가 하나씩 가진다(엠버의 뿔 들이받기는 EmberKit.Breaker). 한 번의 돌진에 여러 개를 부술 수 있다.
    /// 무엇이 닿았는지는 바깥 계층이 이동 전에 앞을 살펴(sweep) TryBreak로 알려 준다. 그래서 같은 프레임의 이동에 막히지 않는다.
    /// </summary>
    public sealed class ChargeBreaker
    {
        private readonly Func<bool> isCharging;

        /// <summary>돌진이 물체를 부쉈다. 표시를 붙일 때 듣는다.</summary>
        public event Action<Destructible> Broke;

        /// <param name="isCharging">지금 부술 수 있는지(돌진 중인지). 부를 때마다 묻는다.</param>
        public ChargeBreaker(Func<bool> isCharging)
        {
            this.isCharging = isCharging ?? throw new ArgumentNullException(nameof(isCharging));
        }

        /// <summary>돌진 중이고 대상이 아직 부서지지 않았으면 부수고 true. 아니면 아무 일도 하지 않고 false.</summary>
        public bool TryBreak(Destructible target)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (!isCharging() || !target.Break())
            {
                return false;
            }

            Broke?.Invoke(target);
            return true;
        }
    }
}
