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

        /// <summary>방울 호령이 켜져 있는지.</summary>
        bool IsHornCallActive { get; }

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
