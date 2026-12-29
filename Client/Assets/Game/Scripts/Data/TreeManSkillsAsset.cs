using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Data
{
    /// <summary>트리 맨의 전구 장식 그랩(스킬)과 별 장식(궁극기) 수치(#355).</summary>
    [CreateAssetMenu(fileName = "TreeManSkills", menuName = "Game/Boss Skills/Tree Man")]
    public sealed class TreeManSkillsAsset : BossSkillsAsset
    {
        [Header("전구 장식 그랩")]
        [Tooltip("던지기 전에 겨누는 선을 보이는 시간, 초.")]
        [SerializeField, Min(0.01f)] private float aimTime = 0.8f;

        [Tooltip("전구가 날아가는 가장 먼 거리, m.")]
        [SerializeField, Min(0.01f)] private float range = 20f;

        [Tooltip("전구가 날아가고 플레이어를 끌고 오는 속도, 초당 m.")]
        [SerializeField, Min(0.01f)] private float speed = 25f;

        [Tooltip("맞은 플레이어와 부딪힌 상자가 받는 피해.")]
        [SerializeField, Min(1)] private int damage = 30;

        [Tooltip("끌려온 플레이어가 멈추는 자리. 보스 가운데에서 수평 거리, m. 보스와 플레이어의 반지름을 더한 것보다 커야 한다.")]
        [SerializeField, Min(0.01f)] private float pullStopDistance = 2f;

        [Header("별 장식")]
        [Tooltip("머리 위에 띄울 별의 적 종류. 프리팹 최상위에 StarOrnament가 있어야 한다. 체력은 보스처럼 인원별로 줄어든다.")]
        [SerializeField] private EnemyTypeAsset star;

        [Tooltip("별을 부술 수 있는 시간, 초. 지나면 모두가 별로 보인다.")]
        [SerializeField, Min(0.01f)] private float starDuration = 10f;

        [Tooltip("모두가 별로 보이는 시간, 초.")]
        [SerializeField, Min(0.01f)] private float disguiseDuration = 10f;

        public EnemyTypeAsset Star => star;
        public float StarDuration => starDuration;
        public float DisguiseDuration => disguiseDuration;

        public override IEnumerable<EnemyTypeAsset> SummonedTypes => new[] { star };

        public BulbGrabSettings ToGrabSettings()
        {
            return new BulbGrabSettings(aimTime, range, speed, damage, pullStopDistance);
        }
    }
}
