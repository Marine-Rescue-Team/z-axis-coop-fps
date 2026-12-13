using System;

namespace Game.Core
{
    /// <summary>
    /// 돌진 공통 규칙: 돌진 중에 닿은 파괴 가능한 물체는 체력과 상관없이 바로 부순다. 부순 뒤 돌진이 어떻게 되는지는
    /// 돌진기가 정한다(stopAt): 닿은 자리에서 끝나거나(기획서 v0.9.1), 엠버의 뿔 들이받기처럼 닿은 자리에서 잠깐 멈췄다가 이어 간다(#127).
    /// 돌진기 하나가 하나씩 가진다(엠버의 뿔 들이받기는 EmberKit.Breaker).
    /// 무엇이 닿았는지는 바깥 계층이 이동 전에 앞을 살펴(sweep) TryBreak로 알려 준다. 같은 살핌에서 여러 개가 닿으면
    /// 모두 부수고(멈춘 뒤에도 그 프레임의 이동이 남아 있는 동안은 부술 수 있다), 가장 가까운 것에 닿은 자리가 기준이 된다.
    /// </summary>
    public sealed class ChargeBreaker
    {
        private readonly Func<bool> canBreak;
        private readonly Action<float> stopAt;

        /// <summary>돌진이 물체를 부쉈다. 표시를 붙일 때 듣는다.</summary>
        public event Action<Destructible> Broke;

        /// <param name="canBreak">지금 부술 수 있는지(돌진 중이거나 이번 프레임의 돌진 이동이 남았는지). 부를 때마다 묻는다.</param>
        /// <param name="stopAt">부순 뒤 부른다. 넘긴 거리(m)는 이번 프레임에 그 물체에 닿기까지 가는 거리다. 돌진기는 돌진을 끝내거나
        /// 잠깐 멈추고, 그에 맞게 이번 프레임의 돌진 이동을 줄인다.</param>
        public ChargeBreaker(Func<bool> canBreak, Action<float> stopAt)
        {
            this.canBreak = canBreak ?? throw new ArgumentNullException(nameof(canBreak));
            this.stopAt = stopAt ?? throw new ArgumentNullException(nameof(stopAt));
        }

        /// <summary>
        /// 부술 수 있고 대상이 아직 부서지지 않았으면 부수고, 돌진기에 distance(이번 프레임에 그 물체에 닿기까지 가는 거리, m)를
        /// 알린 뒤(stopAt) true. 아니면 아무 일도 하지 않고 false. distance가 0 미만이거나 숫자가 아니면 0으로 본다.
        /// </summary>
        public bool TryBreak(Destructible target, float distance)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (!canBreak() || !target.Break())
            {
                return false;
            }

            stopAt(distance >= 0f ? distance : 0f);
            Broke?.Invoke(target);
            return true;
        }
    }
}
