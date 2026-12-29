using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Data
{
    /// <summary>
    /// 보스 하나의 스킬과 궁극기 수치. 대기시간은 보스 셋이 함께 쓰고, 나머지는 보스마다 따로 둔다.
    /// 무엇을 하는지는 보스 프리팹에 붙은 기술 드라이버(BossSkillDriver)가 정한다.
    /// </summary>
    public abstract class BossSkillsAsset : ScriptableObject
    {
        [Tooltip("등장한 뒤 스킬을 처음 쓰기까지의 시간, 초.")]
        [SerializeField, Min(0f)] private float firstSkillDelay = 5f;

        [Tooltip("스킬 대기시간, 초.")]
        [SerializeField, Min(0.01f)] private float skillCooldown = 25f;

        [Tooltip("궁극기 대기시간, 초. 등장한 뒤 한 번 다 차야 처음 쓴다.")]
        [SerializeField, Min(0.01f)] private float ultimateCooldown = 45f;

        /// <summary>기술이 내보내는 적 종류. 클라가 받은 적 종류를 찾을 때 판 계획이 여기서도 찾는다.</summary>
        public abstract IEnumerable<EnemyTypeAsset> SummonedTypes { get; }

        public BossSkillClock CreateClock()
        {
            return new BossSkillClock(firstSkillDelay, skillCooldown, ultimateCooldown);
        }
    }
}
