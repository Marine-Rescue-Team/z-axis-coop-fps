using Game.Core;
using UnityEngine;

namespace Game.Data
{
    /// <summary>
    /// 인스펙터에서 편집하는 공격 데이터. 규칙 계층은 이 에셋이 아니라 ToDefinition()이 만든 AttackDefinition을 쓴다.
    /// 기본값은 엠버 돌격소총의 수치다(기획서 v0.9.1, 수치는 임시). 다만 탄 퍼짐과 거리별 피해 감소는 기본이 꺼짐이다.
    /// 이 둘이 생기기 전에 만든 에셋(다른 무기, 적 공격)을 열면 없던 필드는 기본값을 받는데, 그때 동작이 바뀌지 않게 하기 위해서다.
    /// 엠버 돌격소총 에셋(Data/Attacks/EmberRifle)에는 켠 값이 들어 있다.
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

        [Header("탄 퍼짐 (연사하면 벌어짐)")]
        [Tooltip("한 발마다 벌어지는 각도, 도. 0이면 퍼짐 없음. 엠버 돌격소총 임시 값 0.15.")]
        [SerializeField, Min(0f)] private float spreadPerShot;

        [Tooltip("최대 각도(조준선에서 벗어날 수 있는 최대 각도), 도. 0이면 퍼짐 없음. 90 미만. 엠버 돌격소총 임시 값 1.5.")]
        [SerializeField, Range(0f, 89f)] private float maxSpread;

        [Tooltip("마지막 발 뒤 이만큼 쏘지 않으면 회복을 시작한다, 초.")]
        [SerializeField, Min(0f)] private float spreadRecoveryDelay = 0.3f;

        [Tooltip("회복 속도, 도/초. 0보다 커야 한다. 3이면 최대 1.5도에서 0.5초 만에 0으로 돌아온다.")]
        [SerializeField, Min(0.001f)] private float spreadRecoveryRate = 3f;

        [Header("머리 피해")]
        [Tooltip("머리 판정(HeadHitbox)을 맞혔을 때 곱하는 배율. 1이면 몸과 같다. 범위 공격에는 걸리지 않는다.")]
        [SerializeField, Range(0.0001f, 100f)] private float headshotMultiplier = 1.5f;

        [Header("거리별 피해 감소")]
        [Tooltip("켜면 시작 거리부터 끝 거리까지 피해가 최소 배율로 곧게 줄고, 끝 거리부터 사거리까지는 최소 배율을 유지한다. 저격총처럼 따로 계산하는 무기는 끈다.")]
        [SerializeField] private bool useDistanceFalloff;

        [Tooltip("이 거리까지는 피해 100%, m.")]
        [SerializeField, Min(0f)] private float falloffStartDistance = 30f;

        [Tooltip("이 거리에서 최소 배율이 된다, m. 시작 거리보다 커야 한다.")]
        [SerializeField, Min(0f)] private float falloffEndDistance = 60f;

        [Tooltip("끝 거리부터의 피해 배율.")]
        [SerializeField, Range(0.0001f, 1f)] private float falloffMinMultiplier = 0.5f;

        /// <summary>지금 값으로 AttackDefinition을 새로 만든다. 값이 범위를 벗어나 있으면 예외가 난다.</summary>
        public AttackDefinition ToDefinition()
        {
            // 한 발 각도나 최대 각도가 0이면 퍼짐 없음으로 본다.
            var spread = spreadPerShot > 0f && maxSpread > 0f
                ? new AttackSpread(spreadPerShot, maxSpread, spreadRecoveryDelay, spreadRecoveryRate)
                : null;
            var falloff = useDistanceFalloff
                ? new DamageFalloff(falloffStartDistance, falloffEndDistance, falloffMinMultiplier)
                : null;
            return new AttackDefinition(damage, fireInterval, range, magazineSize, reloadTime, spread,
                headshotMultiplier, falloff);
        }

#if UNITY_EDITOR
        /// <summary>
        /// 에디터에서 이 에셋의 값이 바뀌었다(인스펙터 편집, 되돌리기 등 OnValidate가 불릴 때). 에디터 전용이다(#158).
        /// 플레이 중 수치 조정을 진행 중인 판에 바로 반영하려는 쪽이 듣는다. 값이 범위 안인지는 듣는 쪽이 ToDefinition으로 확인한다.
        /// </summary>
        public event System.Action Changed;

        private void OnValidate()
        {
            Changed?.Invoke();
        }
#endif
    }
}
