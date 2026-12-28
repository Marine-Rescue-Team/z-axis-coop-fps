using System;

namespace Game.Runtime
{
    /// <summary>
    /// 표시 코드가 보는 파괴 가능한 물체 하나의 사건(network-boundary.md 3.6의 A안). 지금은 코어 Destructible을 감싼
    /// CoreDestructibleView가 채운다(DestructibleLink.View). 멀티플레이의 클라에서는 서버가 보낸 값으로 채운다.
    /// </summary>
    public interface IDestructibleView
    {
        /// <summary>피해를 받았다(부순 피해 포함).</summary>
        event Action Damaged;

        /// <summary>부서졌다(사격이든 돌진이든).</summary>
        event Action Broken;
    }
}
