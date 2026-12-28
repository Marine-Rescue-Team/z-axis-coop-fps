using System;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 표시 코드(EmberKitFeedback)가 보는 엠버 스킬 상태(network-boundary.md 3.6의 A안). 지금은 코어 EmberKit을 감싼
    /// CoreEmberKitView가 채운다(EmberKitDriver.View). 멀티플레이의 클라에서는 서버가 보낸 값으로 채운다.
    /// </summary>
    public interface IEmberKitView
    {
        /// <summary>뿔 들이받기 돌진 중인지.</summary>
        bool IsCharging { get; }

        /// <summary>지금(또는 마지막) 돌진 방향. 길이 1인 수평 벡터.</summary>
        Vector3 ChargeDirection { get; }

        /// <summary>
        /// 방울 호령을 시전하는 중인지. 누른 순간부터 효과가 걸릴 때(호령 동작에서 팔이 내려오는 순간)까지. 몸의 호령 동작은
        /// 이것이나 IsHornCallActive가 켜지는 순간 시작한다.
        /// </summary>
        bool IsHornCallCasting { get; }

        /// <summary>방울 호령 효과가 걸려 있는지. 시전이 끝나 효과가 걸린 순간부터 지속 시간 동안이다(누른 순간이 아니다).</summary>
        bool IsHornCallActive { get; }

        /// <summary>방울 호령 효과가 걸린 횟수. 걸릴 때마다 1 는다(앞 효과가 남아 있는 채로 다시 걸려도 는다).</summary>
        int HornCallApplyCount { get; }

        /// <summary>방울 호령이 엠버 자신에게 걸려 있는지.</summary>
        bool IsHornCallOnSelf { get; }

        /// <summary>붉은 코 폭주가 켜져 있는지.</summary>
        bool IsFrenzyActive { get; }

        /// <summary>방울 호령 범위의 반경, m.</summary>
        float HornCallRadius { get; }

        /// <summary>돌진이 끝나 민 대상의 오브젝트. 오브젝트를 찾지 못한 대상은 알리지 않는다.</summary>
        event Action<Transform> ChargePushed;

        /// <summary>돌진으로 몸이 벽에 부딪혔다. (지점(월드), 면 법선(벽에서 바깥쪽, 길이 1)).</summary>
        event Action<Vector3, Vector3> ChargeWallHit;
    }
}
