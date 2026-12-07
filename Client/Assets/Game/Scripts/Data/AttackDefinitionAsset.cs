using Game.Core;
using UnityEngine;

namespace Game.Data
{
    /// <summary>
    /// 인스펙터에서 편집하는 공격 데이터. 규칙 계층은 이 에셋이 아니라 ToDefinition()이 만든 AttackDefinition을 쓴다.
    /// 기본값은 엠버 돌격소총의 수치다(기획서 v0.9.1, 수치는 임시).
    /// </summary>
    [CreateAssetMenu(fileName = "AttackDefinition", menuName = "Game/Attack Definition")]
    public class AttackDefinitionAsset : ScriptableObject
    {
        [Tooltip("한 번 맞힐 때의 피해량.")]
        [SerializeField, Min(1)] private int damage = 15;

        [Tooltip("공격 사이 최소 간격, 초.")]
        [SerializeField, Min(0.001f)] private float fireInterval = 0.125f;

        [Tooltip("사거리, m. 이보다 먼 명중은 피해를 주지 않는다.")]
        [SerializeField, Min(0.01f)] private float range = 60f;

        [Header("탄창")]
        [Tooltip("탄창 크기. 0이면 탄창 없음(탄이 줄지 않는다. 예: 도끼).")]
        [SerializeField, Min(0)] private int magazineSize = 30;

        [Tooltip("재장전 시간, 초. 탄창이 있을 때만 쓴다.")]
        [SerializeField, Min(0f)] private float reloadTime = 2f;

        /// <summary>지금 값으로 AttackDefinition을 새로 만든다. 값이 범위를 벗어나 있으면 예외가 난다.</summary>
        public AttackDefinition ToDefinition()
        {
            return new AttackDefinition(damage, fireInterval, range, magazineSize, reloadTime);
        }
    }
}
