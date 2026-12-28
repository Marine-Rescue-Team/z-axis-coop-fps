using System;
using Game.Core;
using Game.Data;

namespace Game.Runtime
{
    /// <summary>
    /// 코어 Hero(스킬 묶음 AbilitySet과 궁극기 게이지)와 그 캐릭터의 스킬 이름으로 채우는 IAbilitiesView(#212).
    /// 값은 읽을 때마다 Hero에서 읽는다. 규칙은 바꾸지 않는다. 어느 캐릭터의 Hero든 같다.
    /// </summary>
    public sealed class CoreAbilitiesView : IAbilitiesView
    {
        private readonly Hero hero;
        private readonly AbilitySlotNames names;

        public CoreAbilitiesView(Hero hero, AbilitySlotNames names)
        {
            this.hero = hero ?? throw new ArgumentNullException(nameof(hero));
            this.names = names;
        }

        public AbilitySlotState Get(AbilitySlot slot)
        {
            var ability = hero.Abilities.Get(slot);
            if (ability == null)
            {
                return default;
            }

            return new AbilitySlotState(names.Of(slot), ability.IsActive, ability.ActiveRemaining,
                ability.Definition.Duration, ability.CooldownRemaining, ability.Definition.Cooldown,
                hero.Abilities.CanUse(slot));
        }

        public int GaugeCurrent => hero.Gauge.Current;

        public int GaugeMax => hero.Gauge.Max;
    }
}
