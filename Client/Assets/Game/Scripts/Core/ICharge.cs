using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 돌진기 하나. 바깥 계층의 "앞을 살펴 부수고 그 자리에서 멈추기(또는 잠깐 멈췄다 이어 가기)" 처리가 어느 돌진기든 같은 코드로 다루게 한다.
    /// 엠버의 뿔 들이받기(EmberKit)가 구현한다. 다른 캐릭터와 보스의 돌진기도 이걸 구현하면 같은 처리를 쓴다.
    /// </summary>
    public interface ICharge
    {
        bool IsCharging { get; }

        /// <summary>지금(또는 마지막) 돌진 방향. 길이 1인 수평 벡터.</summary>
        Vector3 ChargeDirection { get; }

        /// <summary>
        /// 마지막 Tick 동안의 돌진 변위, m. 바깥 계층은 Tick 직후 앞을 살펴 Breaker.TryBreak를 부른 뒤 이만큼 옮긴다.
        /// 움직이지 않았으면 0. 물체를 부수면 줄어들 수 있다(그 자리에서 멈추는 돌진기는 그 물체에 닿기까지의 거리로).
        /// </summary>
        Vector3 ChargeStep { get; }

        /// <summary>닿은 파괴 가능한 물체를 부수는 규칙. 부순 뒤 돌진을 끝낼지 이어 갈지는 돌진기가 정한다(부순 뒤의 IsCharging, ChargeStep).</summary>
        ChargeBreaker Breaker { get; }

        /// <summary>
        /// 바깥 계층이 이번 돌진 이동 앞에서 찾은 벽면의 법선을 넘긴다. 돌진 중이고 정면으로 막혔으면(ChargeWallRule) 돌진을 끝내고 true.
        /// 아니면 아무 일도 하지 않고 false. 유닛, 파괴 가능한 물체, 올라설 수 있는 턱은 넘기지 않는다(바깥 계층이 뺀다).
        /// </summary>
        bool TryStopAtWall(Vector3 surfaceNormal);
    }
}
