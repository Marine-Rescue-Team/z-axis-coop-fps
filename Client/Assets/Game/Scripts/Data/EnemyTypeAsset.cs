using UnityEngine;

namespace Game.Data
{
    /// <summary>웨이브가 내보내는 적 종류. 유닛 수치와 씬에서 꺼낼 프리팹을 함께 지정한다.</summary>
    [CreateAssetMenu(fileName = "EnemyType", menuName = "Game/Enemy Type")]
    public sealed class EnemyTypeAsset : ScriptableObject
    {
        [Tooltip("웨이브에서 이 적 종류를 찾는 키. 다른 적 종류와 겹치면 안 된다.")]
        [SerializeField] private string id;

        [Tooltip("기획 도구와 화면에 표시할 이름.")]
        [SerializeField] private string displayName;

        [Tooltip("적의 체력과 이동 수치. 쓰러지면 제거되도록 설정한다.")]
        [SerializeField] private UnitDefinitionAsset unit;

        [Tooltip("스폰할 적 프리팹. 루트에 UnitLink가 있어야 한다.")]
        [SerializeField] private GameObject prefab;

        [Tooltip("이 적의 기본 공격 수치(피해, 간격, 사거리). 근접 공격이면 탄창 0.")]
        [SerializeField] private AttackDefinitionAsset attack;

        [Header("거점 공격형")]
        [Tooltip("거점이 공격 사거리 안에 들어온 뒤 첫 공격까지 기다리는 시간, 초.")]
        [SerializeField, Min(0f)] private float gateArrivalDelay = 1.5f;

        public string Id => id;
        public string DisplayName => displayName;
        public UnitDefinitionAsset Unit => unit;
        public GameObject Prefab => prefab;
        public AttackDefinitionAsset Attack => attack;
        public float GateArrivalDelay => gateArrivalDelay;
    }
}
