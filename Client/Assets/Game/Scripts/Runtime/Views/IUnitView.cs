using System;
using Game.Core;

namespace Game.Runtime
{
    /// <summary>
    /// 표시 코드(피드백, HUD)가 보는 유닛 하나의 읽기 전용 상태(network-boundary.md 3.6의 A안). 표시는 이것만 보고 코어 Unit은 보지 않는다.
    /// 지금은 코어 Unit을 감싼 CoreUnitView가 채운다(UnitLink.View, MatchViews.LocalPlayer).
    /// 멀티플레이의 클라에는 판이 없으므로 서버가 보낸 값으로만 움직이는 복제 유닛(Unit.CreateReplica, #194)을 같은 CoreUnitView가 감싼다.
    /// </summary>
    public interface IUnitView
    {
        int CurrentHealth { get; }

        int MaxHealth { get; }

        UnitLifeState State { get; }

        /// <summary>게임에서 빠졌는지(코어 Unit.IsRemoved).</summary>
        bool IsRemoved { get; }

        /// <summary>부활 직후 무적인지.</summary>
        bool IsInvincible { get; }

        /// <summary>기절의 남은 초. 기절하지 않았으면 0.</summary>
        float StunRemaining { get; }

        /// <summary>붙잡혀 끌려가는 중인지.</summary>
        bool IsHeld { get; }

        /// <summary>
        /// 마지막으로 쓰러뜨린 피해가 민 방향(길이 1, #267). 방향 없는 피해였으면 0. Downed를 올리기 전에 정해지고 다음 쓰러짐까지 남는다.
        /// 표시(래그돌이 쓰러지는 쪽)에만 쓴다. 원격 유닛의 뷰는 쓰러짐과 함께 받은 값으로 채운다(받지 못하면 0).
        /// </summary>
        UnityEngine.Vector3 DownedDirection { get; }

        /// <summary>피해를 받았다(쓰러뜨린 피해 포함).</summary>
        event Action Damaged;

        event Action Downed;

        event Action Revived;
    }
}
