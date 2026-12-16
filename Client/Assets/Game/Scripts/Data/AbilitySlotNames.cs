using System;
using Game.Core;
using UnityEngine;

namespace Game.Data
{
    /// <summary>
    /// 캐릭터 하나의 스킬 1, 스킬 2, 궁극기의 화면 이름(#212). 캐릭터 데이터 에셋이 하나씩 가진다(엠버는 EmberKitAsset).
    /// HUD는 이 이름을 그대로 보이므로 캐릭터가 늘어도 HUD 코드는 바뀌지 않는다. 아이콘이 생기면 여기에 더한다.
    /// </summary>
    [Serializable]
    public struct AbilitySlotNames
    {
        [Tooltip("스킬 1(Shift)의 이름.")]
        [SerializeField] private string skill1;

        [Tooltip("스킬 2(E)의 이름.")]
        [SerializeField] private string skill2;

        [Tooltip("궁극기(Q)의 이름.")]
        [SerializeField] private string ultimate;

        public AbilitySlotNames(string skill1, string skill2, string ultimate)
        {
            this.skill1 = skill1;
            this.skill2 = skill2;
            this.ultimate = ultimate;
        }

        /// <summary>그 자리의 이름. 비어 있으면 빈 문자열.</summary>
        public string Of(AbilitySlot slot)
        {
            switch (slot)
            {
                case AbilitySlot.Skill1:
                    return skill1 ?? string.Empty;
                case AbilitySlot.Skill2:
                    return skill2 ?? string.Empty;
                case AbilitySlot.Ultimate:
                    return ultimate ?? string.Empty;
                default:
                    throw new ArgumentOutOfRangeException(nameof(slot));
            }
        }
    }
}
