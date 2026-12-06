using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 돌진기 하나. 바깥 계층의 "앞을 살펴 부수고 지나가기" 처리가 어느 돌진기든 같은 코드로 다루게 한다.
    /// 엠버의 뿔 들이받기(EmberKit)가 구현한다. 다른 캐릭터와 보스의 돌진기도 이걸 구현하면 같은 처리를 쓴다.
    /// </summary>
    public interface ICharge
    {
        bool IsCharging { get; }

        /// <summary>지금(또는 마지막) 돌진 방향. 길이 1인 수평 벡터.</summary>
        Vector3 ChargeDirection { get; }

        /// <summary>마지막 Tick 동안의 돌진 변위, m. 바깥 계층은 Tick 직후 이만큼 옮긴다. 움직이지 않았으면 0.</summary>
        Vector3 ChargeStep { get; }

        /// <summary>닿은 파괴 가능한 물체를 부수는 규칙.</summary>
        ChargeBreaker Breaker { get; }
    }
}
