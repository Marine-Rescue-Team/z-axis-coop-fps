using System;

namespace Game.Runtime
{
    /// <summary>
    /// 표시 코드가 보는 거점(창고 문) 하나의 읽기 전용 상태(network-boundary.md 3.6의 A안). 지금은 코어 Gate를 감싼 CoreGateView가 채운다
    /// (GateLink.View, MatchViews.Base). 멀티플레이의 클라에서는 서버가 보낸 값으로 채운다.
    /// </summary>
    public interface IGateView
    {
        int CurrentDurability { get; }

        int MaxDurability { get; }

        bool IsDestroyed { get; }

        /// <summary>피해를 받았다(파괴시킨 피해 포함).</summary>
        event Action Damaged;

        event Action Destroyed;
    }
}
