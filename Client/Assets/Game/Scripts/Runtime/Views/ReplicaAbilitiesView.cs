using System;
using Game.Core;
using Game.Data;

namespace Game.Runtime
{
    /// <summary>
    /// 판이 없는 PC에서 서버가 보낸 값으로 채우는 IAbilitiesView(#194, #195). EmberKit을 돌리지 않는다.
    /// 게이지는 PlayerSnapshot에서, 켜짐과 재사용 대기는 스킬 상태(EmberKitSnapshot)에서 온다. 스킬 상태를 아직 받지 않았으면
    /// 스킬 1과 스킬 2는 비어 있는 자리로 두고(HUD에 보이지 않는다), 궁극기 칸은 게이지를 보이기 위해 채운다.
    /// 내 캐릭터가 방금 쓴 스킬은 답이 오기 전부터 사용 중과 대기로 보인다(#298, ReplicaEmberKitView의 예측).
    /// CanUse는 HUD와, 내 PC가 요청을 보내고 바로 시작해도 되는지(EmberKitDriver)에 쓴다. 실제로 쓸 수 있는지는 서버가 정한다.
    /// </summary>
    public sealed class ReplicaAbilitiesView : IAbilitiesView
    {
        private readonly Unit owner;
        private readonly AbilitySlotNames names;
        private ReplicaEmberKitView skills;
        private int gauge;

        public ReplicaAbilitiesView(Unit owner, AbilitySlotNames names)
        {
            this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
            this.names = names;
        }

        /// <summary>궁극기를 쓰는 동안은 0이다. 서버는 쓰는 순간 비우고 끝날 때까지 채우지 않지만, 비운 값이 스킬 값보다 늦게 올 수 있다.</summary>
        public int GaugeCurrent => skills != null && skills.IsFrenzyActive ? 0 : gauge;

        public int GaugeMax { get; private set; }

        /// <summary>받은 게이지 값을 넣는다.</summary>
        public void SetGauge(int current, int max)
        {
            gauge = current;
            GaugeMax = max;
        }

        /// <summary>받은 스킬 상태를 잇는다. 남은 시간은 그 뷰가 줄인다.</summary>
        public void SetSkills(ReplicaEmberKitView view)
        {
            skills = view;
        }

        public AbilitySlotState Get(AbilitySlot slot)
        {
            var canUse = owner.State == UnitLifeState.Alive && !owner.IsRemoved && !owner.IsStunned
                && (slot != AbilitySlot.Ultimate || (GaugeMax > 0 && GaugeCurrent >= GaugeMax));
            if (skills == null)
            {
                return slot == AbilitySlot.Ultimate && GaugeMax > 0
                    ? new AbilitySlotState(names.Of(slot), false, 0f, 0f, 0f, 0f, canUse)
                    : default;
            }

            var ability = skills.AbilityOf(slot);
            var full = skills.DefinitionOf(slot);
            canUse = canUse && !ability.Active && ability.CooldownRemaining <= 0f && skills.SharedGapRemaining <= 0f;
            return new AbilitySlotState(names.Of(slot), ability.Active, ability.ActiveRemaining, full.Duration,
                ability.CooldownRemaining, full.Cooldown, canUse);
        }
    }
}
