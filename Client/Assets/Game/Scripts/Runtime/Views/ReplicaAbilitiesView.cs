using System;
using Game.Core;
using Game.Data;

namespace Game.Runtime
{
    /// <summary>
    /// 판이 없는 PC에서 서버가 보낸 값으로 채우는 IAbilitiesView(#194). EmberKit을 돌리지 않는다.
    /// 지금은 궁극기 게이지만 받는다. 스킬 1과 스킬 2는 대기시간을 모르므로 비어 있는 자리로 두고(HUD에 보이지 않는다),
    /// 궁극기 칸은 게이지를 보이기 위해 채운다. 대기시간과 켜짐 여부는 #195가 여기에 더한다.
    /// </summary>
    public sealed class ReplicaAbilitiesView : IAbilitiesView
    {
        private readonly Unit owner;
        private readonly AbilitySlotNames names;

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

        public AbilitySlotState Get(AbilitySlot slot)
        {
            if (slot != AbilitySlot.Ultimate || GaugeMax <= 0)
            {
                return default;
            }

            var canUse = GaugeCurrent >= GaugeMax && owner.State == UnitLifeState.Alive && !owner.IsRemoved;
            return new AbilitySlotState(names.Of(slot), false, 0f, 0f, 0f, 0f, canUse);
        }
    }
}
