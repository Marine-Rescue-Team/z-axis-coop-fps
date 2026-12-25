using Game.Core;

namespace Game.Runtime
{
    /// <summary>
    /// 표시 코드(HUD)가 보는 플레이어 캐릭터 하나의 스킬 1, 스킬 2, 궁극기와 궁극기 게이지(#212, network-boundary.md 3.6의 A안).
    /// 모든 캐릭터가 같은 세 자리를 가지므로 캐릭터마다 다른 것은 값과 이름뿐이다. 캐릭터 종류는 알리지 않는다.
    /// 지금은 코어 Hero를 감싼 CoreAbilitiesView가 채운다(MatchViews.LocalAbilities).
    /// 멀티플레이의 클라에서는 서버가 보낸 값(주인 전용, 3.5의 궁극기 게이지와 스킬 행)으로 ReplicaAbilitiesView가 채운다.
    /// </summary>
    public interface IAbilitiesView
    {
        /// <summary>그 자리의 지금 값. 비어 있는 자리면 default(IsAssigned false).</summary>
        AbilitySlotState Get(AbilitySlot slot);

        /// <summary>궁극기 게이지의 지금 값. 0과 GaugeMax 사이.</summary>
        int GaugeCurrent { get; }

        /// <summary>궁극기 게이지 최대치.</summary>
        int GaugeMax { get; }
    }
}
