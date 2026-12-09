using Game.Core;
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

        [Tooltip("적의 체력과 이동 수치. 쓰러진 몸이 남도록 RemoveOnDowned를 끄고 자동 부활도 끈다.")]
        [SerializeField] private UnitDefinitionAsset unit;

        [Tooltip("쓰러진 몸이 남아 있다가 사라지기까지의 시간, 초. 그동안 이동과 공격에 영향이 없고 총알이 통과한다. " +
            "0(음수·NaN·무한대도 0으로 본다)이면 다음 프레임에 사라진다. 유닛 정의의 RemoveOnDowned가 켜져 있으면 이 값과 관계없이 쓰러진 순간 사라진다.")]
        [SerializeField, Min(0f)] private float corpseLingerTime = 5f;

        [Tooltip("스폰할 적 프리팹. 루트에 UnitLink가 있어야 한다.")]
        [SerializeField] private GameObject prefab;

        [Tooltip("이 적의 기본 공격 수치(피해, 간격, 사거리). 근접 공격이면 탄창 0.")]
        [SerializeField] private AttackDefinitionAsset attack;

        [Header("거점 공격형")]
        [Tooltip("거점이 공격 사거리 안에 들어온 뒤 첫 공격까지 기다리는 시간, 초.")]
        [SerializeField, Min(0f)] private float gateArrivalDelay = 1.5f;

        [Header("원거리 견제형")]
        [Tooltip("플레이어와 유지하려는 수평 거리, m.")]
        [SerializeField, Min(0.01f)] private float preferredDistance = 12f;

        [Tooltip("선호 거리 앞뒤로 좌우 이동을 하는 폭, m.")]
        [SerializeField, Min(0f)] private float distanceTolerance = 1.5f;

        [Tooltip("좌우 이동 방향을 바꾸는 간격, 초.")]
        [SerializeField, Min(0.01f)] private float strafeSwitchInterval = 2f;

        [Tooltip("투척물이 목표 지점까지 날아가는 시간, 초.")]
        [SerializeField, Min(0.01f)] private float projectileFlightTime = 0.8f;

        [Tooltip("폭발 피해를 판정할 반경, m.")]
        [SerializeField, Min(0.01f)] private float blastRadius = 2f;

        [Tooltip("폭발에 맞은 유닛을 밀어내는 거리, m.")]
        [SerializeField, Min(0f)] private float knockbackDistance = 1.5f;

        [Tooltip("밀어내는 시간, 초. 0이면 한 번에 민다.")]
        [SerializeField, Min(0f)] private float knockbackDuration = 0.2f;

        [Tooltip("풀에서 꺼낼 투척물 프리팹. 루트에 EnemyProjectile이 있어야 한다.")]
        [SerializeField] private GameObject projectilePrefab;

        public string Id => id;
        public string DisplayName => displayName;
        public UnitDefinitionAsset Unit => unit;

        /// <summary>
        /// 쓰러진 몸이 남는 시간, 초. 직렬화 값 그대로다. 웨이브 스포너가 이 시간 뒤에 유닛을 제거한다.
        /// 0 이하, NaN, 무한대는 스포너가 0(다음 Tick에 제거)으로 다룬다.
        /// </summary>
        public float CorpseLingerTime => corpseLingerTime;

        public GameObject Prefab => prefab;
        public AttackDefinitionAsset Attack => attack;
        public float GateArrivalDelay => gateArrivalDelay;
        public GameObject ProjectilePrefab => projectilePrefab;

        /// <summary>직렬화 값으로 원거리 견제형의 이동, 투척, 넉백 수치를 만든다.</summary>
        public RangedHarasserSettings ToRangedHarasserSettings()
        {
            return new RangedHarasserSettings(preferredDistance, distanceTolerance, strafeSwitchInterval,
                projectileFlightTime, blastRadius, knockbackDistance, knockbackDuration);
        }
    }
}
