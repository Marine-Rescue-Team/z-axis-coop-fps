using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Data
{
    /// <summary>장난감 병정의 북 소환(스킬)과 병정 집결(궁극기) 수치(#354).</summary>
    [CreateAssetMenu(fileName = "ToySoldierSkills", menuName = "Game/Boss Skills/Toy Soldier")]
    public sealed class ToySoldierSkillsAsset : BossSkillsAsset
    {
        [Header("북 소환")]
        [Tooltip("북으로 내보낼 적 종류. 프리팹 최상위에 BoostDrum이 있어야 한다. 체력은 보스처럼 인원별로 줄어든다.")]
        [SerializeField] private EnemyTypeAsset drum;

        [Tooltip("이동 속도 배율.")]
        [SerializeField, Min(0.01f)] private float speedMultiplier = 1.3f;

        [Tooltip("이동 속도 강화가 이어지는 시간, 초.")]
        [SerializeField, Min(0.01f)] private float speedDuration = 10f;

        [Tooltip("공격 피해 배율.")]
        [SerializeField, Min(0.01f)] private float damageMultiplier = 1.2f;

        [Tooltip("공격력 강화가 이어지는 시간, 초.")]
        [SerializeField, Min(0.01f)] private float damageDuration = 8f;

        [Tooltip("북이 남아 있는 동안 강화를 다시 거는 간격, 초.")]
        [SerializeField, Min(0.01f)] private float boostInterval = 10f;

        [Header("병정 집결")]
        [Tooltip("소환할 적 종류(병정 모자를 쓴 배불뚝이).")]
        [SerializeField] private EnemyTypeAsset soldier;

        [Tooltip("3명 기준 소환 수. 인원별로 줄어든다(싱글은 절반).")]
        [SerializeField, Min(1)] private int soldierCount = 10;

        [Tooltip("살아 있는 적의 동시 상한. 소환해도 이 수를 넘지 않는다. 자리가 없으면 자리가 날 때까지 기다린다.")]
        [SerializeField, Min(1)] private int maxAliveEnemies = 30;

        public EnemyTypeAsset Drum => drum;
        public EnemyTypeAsset Soldier => soldier;
        public int SoldierCount => soldierCount;
        public int MaxAliveEnemies => maxAliveEnemies;

        public override IEnumerable<EnemyTypeAsset> SummonedTypes => new[] { drum, soldier };

        public EnemyBoostSettings ToBoostSettings()
        {
            return new EnemyBoostSettings(speedMultiplier, speedDuration, damageMultiplier, damageDuration, boostInterval);
        }
    }
}
