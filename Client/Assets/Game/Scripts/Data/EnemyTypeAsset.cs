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

        [Tooltip("켜면(가짜 산타) 최종전에서 이 보스를 처치하는 순간 승리한다. 다른 보스와 일반 적이 남아 있어도 된다. " +
            "최종전의 보스 목록에 있을 때만 쓴다. 최종전에 켜진 보스가 없으면 보스를 모두 처치해야 승리한다.")]
        [SerializeField] private bool winsMatchOnDefeat;

        [Header("거점 공격형")]
        [Tooltip("거점이 공격 사거리 안에 들어온 뒤 첫 공격까지 기다리는 시간, 초.")]
        [SerializeField, Min(0f)] private float gateArrivalDelay = 1.5f;

        [Header("원거리 견제형")]
        [Tooltip("플레이어와 유지하려는 수평 거리, m.")]
        [SerializeField, Min(0.01f)] private float preferredDistance = 12f;

        [Tooltip("선호 거리 앞뒤로 좌우 이동을 하는 폭, m.")]
        [SerializeField, Min(0f)] private float distanceTolerance = 1.5f;

        [Tooltip("켜면(키다리) 선호 거리 범위 안에서 좌우로 움직이고 너무 가까우면 물러난다. " +
            "끄면(보스) 선호 거리 + 범위보다 멀 때만 다가가고 그 안에서는 그 자리에 선다(멈추는 거리).")]
        [SerializeField] private bool strafe = true;

        [Tooltip("좌우 이동 방향을 바꾸는 간격, 초.")]
        [SerializeField, Min(0.01f)] private float strafeSwitchInterval = 2f;

        [Tooltip("투척물이 목표 지점까지 날아가는 시간, 초.")]
        [SerializeField, Min(0.01f)] private float projectileFlightTime = 0.8f;

        [Tooltip("폭발 피해를 판정할 반경, m.")]
        [SerializeField, Min(0.01f)] private float blastRadius = 2f;

        [Tooltip("켜면(트리 맨의 전구) 범위 피해 없이 하나만 맞힌다. 떨어진 곳에서 폭발 반경(맞는 판정 여유) 안의 " +
            "플레이어나 상자 가운데 가장 가까운 하나이고, 거점과 다른 적은 맞히지 않는다. 끄면(키다리) 반경 안 모두에게 폭발 피해.")]
        [SerializeField] private bool singleTarget;

        [Tooltip("폭발에 맞은 유닛을 밀어내는 거리, m.")]
        [SerializeField, Min(0f)] private float knockbackDistance = 1.5f;

        [Tooltip("밀어내는 시간, 초. 0이면 한 번에 민다.")]
        [SerializeField, Min(0f)] private float knockbackDuration = 0.2f;

        [Tooltip("풀에서 꺼낼 투척물 프리팹. 루트에 EnemyProjectile이 있어야 한다. 즉시 명중(hitscan)이면 쓰지 않는다.")]
        [SerializeField] private GameObject projectilePrefab;

        [Tooltip("켜면 투척물 없이 쏘는 순간 대상에게 바로 맞는다(총. 보스의 샷건과 돌격 소총). " +
            "쏠지는 투척과 같이 던지는 손 높이에서 대상이 보일 때만 정한다. 투척물·폭발·넉백 수치는 쓰지 않는다.")]
        [SerializeField] private bool hitscan;

        [Header("거점 우선형 (보스)")]
        [Tooltip("켜면(보스) 거점을 주 목표로 공격하고, 가까운 플레이어만 쫓는다. 끄면(키다리) 플레이어만 노린다.")]
        [SerializeField] private bool gateFocus;

        [Tooltip("보이는 플레이어가 이 수평 거리 안에 들어오면 쫓기 시작한다, m.")]
        [SerializeField, Min(0.01f)] private float chaseStartDistance = 12f;

        [Tooltip("쫓던 플레이어가 이 수평 거리보다 멀어지면 포기하고 거점으로 돌아간다, m. 시작 거리보다 커야 한다.")]
        [SerializeField, Min(0.01f)] private float chaseGiveUpDistance = 18f;

        [Tooltip("쫓던 플레이어가 이만큼 이어서 벽에 가려져 있으면 포기한다, 초.")]
        [SerializeField, Min(0.01f)] private float chaseHiddenGiveUpTime = 5f;

        [Tooltip("한 번 맞힐 때 거점이 받는 피해. 플레이어가 받는 피해(공격 데이터)와 따로다.")]
        [SerializeField, Min(1)] private int gateDamage = 15;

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

        /// <summary>최종전에서 이 보스를 처치하면 다른 보스가 남아 있어도 승리한다(BossSpawn.WinsMatchOnDefeat로 넘어간다).</summary>
        public bool WinsMatchOnDefeat => winsMatchOnDefeat;

        public float GateArrivalDelay => gateArrivalDelay;
        public GameObject ProjectilePrefab => projectilePrefab;

        /// <summary>true이면 원거리 공격이 투척물 없이 쏘는 순간 대상에게 맞는다(RangedHarasserDriver의 즉시 명중).</summary>
        public bool Hitscan => hitscan;

        /// <summary>직렬화 값으로 원거리 견제형의 이동, 투척, 넉백 수치를 만든다.</summary>
        public RangedHarasserSettings ToRangedHarasserSettings()
        {
            return new RangedHarasserSettings(preferredDistance, distanceTolerance, strafeSwitchInterval,
                projectileFlightTime, blastRadius, knockbackDistance, knockbackDuration, strafe, singleTarget);
        }

        /// <summary>거점을 주 목표로 삼는 수치. 거점 우선형이 아니면 null.</summary>
        public GateFocusSettings ToGateFocusSettings()
        {
            return gateFocus
                ? new GateFocusSettings(chaseStartDistance, chaseGiveUpDistance, chaseHiddenGiveUpTime, gateDamage)
                : null;
        }
    }
}
