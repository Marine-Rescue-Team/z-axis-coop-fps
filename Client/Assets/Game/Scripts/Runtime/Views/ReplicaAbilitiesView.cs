using System;
using Game.Core;
using Game.Data;

namespace Game.Runtime
{
    /// <summary>
    /// 판이 없는 PC에서 서버가 보낸 값으로 채우는 IAbilitiesView(#194, #195). EmberKit을 돌리지 않는다.
    /// 게이지는 PlayerSnapshot에서, 켜짐과 재사용 대기는 스킬 상태(EmberKitSnapshot)에서 온다. 스킬 상태를 아직 받지 않았으면
    /// 스킬 1과 스킬 2는 비어 있는 자리로 두고(HUD에 보이지 않는다), 궁극기 칸은 게이지를 보이기 위해 채운다.
    /// CanUse는 HUD 표시용이다. 실제로 쓸 수 있는지는 서버가 정한다.
    /// </summary>
    public sealed class ReplicaAbilitiesView : IAbilitiesView
    {
        private readonly Unit owner;
        private readonly AbilitySlotNames names;
        private ReplicaEmberKitView skills;

        public ReplicaAbilitiesView(Unit owner, AbilitySlotNames names)
        {
            this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
            this.names = names;
        }

        public int GaugeCurrent { get; private set; }

        public int GaugeMax { get; private set; }

        /// <summary>받은 게이지 값을 넣는다.</summary>
        public void SetGauge(int current, int max)
        {
            GaugeCurrent = current;
            GaugeMax = max;
        }

        /// <summary>받은 스킬 상태를 잇는다. 남은 시간은 그 뷰가 줄인다.</summary>
        public void SetSkills(ReplicaEmberKitView view)
        {
            skills = view;
        }

        public AbilitySlotState Get(AbilitySlot slot)
        {
            var canUse = owner.State == UnitLifeState.Alive && !owner.IsRemoved
                && (slot != AbilitySlot.Ultimate || (GaugeMax > 0 && GaugeCurrent >= GaugeMax));
            if (skills == null)
            {
                return slot == AbilitySlot.Ultimate && GaugeMax > 0
                    ? new AbilitySlotState(names.Of(slot), false, 0f, 0f, 0f, 0f, canUse)
                    : default;
            }

            var state = skills.State;
            var definition = skills.Definition;
            var (ability, full) = slot switch
            {
                AbilitySlot.Skill1 => (state.Skill1, definition.Charge),
                AbilitySlot.Skill2 => (state.Skill2, definition.HornCall),
                AbilitySlot.Ultimate => (state.Ultimate, definition.Frenzy),
                _ => throw new ArgumentOutOfRangeException(nameof(slot)),
            };
            canUse = canUse && !ability.Active && ability.CooldownRemaining <= 0f && state.SharedGapRemaining <= 0f;
            return new AbilitySlotState(names.Of(slot), ability.Active, ability.ActiveRemaining, full.Duration,
                ability.CooldownRemaining, full.Cooldown, canUse);
        }
    }
}
