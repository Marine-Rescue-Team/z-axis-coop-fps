using Game.Core;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 플레이어 무기 사건(PlayerWeapon.Shot, PlayerWeapon.View의 IsReloading)을 임시 표시 프리팹으로 보인다. 규칙은 바꾸지 않는다.
    /// PlayerWeapon.AttackChanged(새 판, SetAttack)마다 띄운 것을 모두 지우고 새 무기 상태를 따라간다.
    /// 컴포넌트가 꺼지거나 파괴될 때도 모두 지운다. 판이 끝나도 따로 하지 않는다.
    /// <para>
    /// 권한 쪽의 결과를 기다리는 발(PlayerShot.IsPending, #193)은 총구 섬광과 궤적을 바로 띄우고, 맞은 자리와 명중 표시는
    /// 결과(PlayerWeapon.ShotResolved)가 온 뒤에 띄운다. 남의 캐릭터(PlayerLocality)는 1인칭 보기가 꺼져 있으므로 3인칭 몸의
    /// 총구(thirdPersonMuzzle)에서 띄우고, 화면에 붙는 명중 표시는 띄우지 않는다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerWeapon))]
    public sealed class PlayerWeaponFeedback : MonoBehaviour
    {
        [Tooltip("총구. 1인칭 무기(WeaponModel)의 Muzzle. 비우면 이 오브젝트.")]
        [SerializeField] private Transform muzzle;

        [Tooltip("남의 캐릭터의 총구. 3인칭 몸의 손에 든 무기(WeaponSocket 아래 Ember_Rifle)의 Muzzle. 비우면 muzzle.")]
        [SerializeField] private Transform thirdPersonMuzzle;

        [Tooltip("무기. 재장전 표시를 붙인다. 비우면 muzzle.")]
        [SerializeField] private Transform weaponAnchor;

        [Tooltip("화면. 명중 표시를 붙인다(조준 카메라). 비우면 명중 표시를 띄우지 않는다.")]
        [SerializeField] private Transform screenAnchor;

        [Tooltip("빗나간 탄의 궤적 길이, m. 레이 원점 + 방향 × 이 길이가 궤적 끝이다.")]
        [SerializeField, Min(0f)] private float missTracerLength = 100f;

        [Tooltip("1회. Shot마다 muzzle 위치·회전에 띄워 muzzle에 붙인다(+Z가 총구 앞).")]
        [SerializeField] private GameObject muzzleFlashPrefab;

        [Tooltip("1회. Shot마다 muzzle 위치에 월드로 띄운다(붙이지 않음, +Z가 궤적 방향). " +
                 "IFeedbackLine.SetLine(muzzle 위치, 맞은 지점 또는 원점 + 방향 × missTracerLength). 카메라가 없어 방향이 0이고 빗나가면 띄우지 않는다.")]
        [SerializeField] private GameObject tracerPrefab;

        [Tooltip("1회. 피해 대상이 아닌 것(벽 등)을 맞힌 지점에 월드로 띄운다. +Z가 맞은 면의 법선(못 구하면 레이 반대 방향).")]
        [SerializeField] private GameObject impactPrefab;

        [Tooltip("1회. 피해를 준(Result == Applied) 지점에 월드로 띄운다. 방향은 impactPrefab과 같다.")]
        [SerializeField] private GameObject impactDamagePrefab;

        [Tooltip("1회. 피해 대상이지만 피해를 주지 못한(SameTeam, OutOfRange, TargetCannotBeDamaged) 지점에 월드로 띄운다. 방향은 impactPrefab과 같다.")]
        [SerializeField] private GameObject impactNoDamagePrefab;

        [Tooltip("1회. Applied일 때 screenAnchor 위치·회전에 띄워 붙인다(프리팹 안에서 카메라 앞 화면 중앙에 둔다).")]
        [SerializeField] private GameObject hitMarkerPrefab;

        [Tooltip("지속(FeedbackLifetime 0). 재장전 중(IsReloading)인 동안 weaponAnchor 위치·회전에 붙어 있다.")]
        [SerializeField] private GameObject reloadingPrefab;

        private readonly FeedbackInstances instances = new FeedbackInstances();

        private PlayerWeapon weapon;
        private PlayerLocality locality;
        private FeedbackSlot reloading;

        /// <summary>남은 표시 인스턴스 수. 테스트용.</summary>
        internal int InstanceCount => instances.Count;

        /// <summary>재장전 표시 인스턴스. 없으면 null. 테스트용.</summary>
        internal GameObject ReloadingInstance => reloading.Instance;

        private Transform Muzzle => IsOtherPlayer && thirdPersonMuzzle != null ? thirdPersonMuzzle
            : muzzle != null ? muzzle : transform;

        private Transform WeaponAnchor => weaponAnchor != null && !IsOtherPlayer ? weaponAnchor : Muzzle;

        private bool IsOtherPlayer => locality != null && !locality.IsLocalPlayer;

        private void Awake()
        {
            Initialize();
        }

        /// <summary>
        /// PlayerWeapon을 듣기 시작한다. 두 번째부터는 아무 일도 하지 않는다.
        /// 씬에서는 Awake가 부른다(Awake가 불리지 않는 EditMode 테스트용으로 연다).
        /// </summary>
        internal void Initialize()
        {
            if (weapon != null)
            {
                return;
            }

            weapon = GetComponent<PlayerWeapon>();
            locality = GetComponent<PlayerLocality>();
            weapon.AttackChanged += OnAttackChanged;
            weapon.Shot += OnShot;
            weapon.ShotResolved += OnShotResolved;
        }

        private void OnDestroy()
        {
            if (weapon != null)
            {
                weapon.AttackChanged -= OnAttackChanged;
                weapon.Shot -= OnShot;
                weapon.ShotResolved -= OnShotResolved;
            }

            ClearAll();
        }

        private void OnDisable()
        {
            ClearAll();
        }

        private void LateUpdate()
        {
            UpdatePersistent();
        }

        /// <summary>지속 표시(재장전)를 지금 상태에 맞춘다. 씬에서는 LateUpdate가 매 프레임 부른다.</summary>
        internal void UpdatePersistent()
        {
            var view = weapon != null ? weapon.View : null;
            var show = CanSpawn && view != null && view.IsReloading;
            if (instances.Toggle(ref reloading, show))
            {
                var anchor = WeaponAnchor;
                reloading.Instance = instances.Spawn(reloadingPrefab, anchor.position, anchor.rotation, anchor, this);
            }
        }

        /// <summary>한 발의 표시를 띄운다. 씬에서는 PlayerWeapon.Shot이 부른다(EditMode 테스트용으로 연다).</summary>
        internal void OnShot(PlayerWeapon shooter, PlayerShot shot)
        {
            if (!CanSpawn)
            {
                return;
            }

            var muzzleTransform = Muzzle;
            var from = muzzleTransform.position;
            instances.Spawn(muzzleFlashPrefab, from, muzzleTransform.rotation, muzzleTransform, this);

            Vector3? to = shot.HitPoint;
            if (!to.HasValue && shot.Direction != Vector3.zero)
            {
                to = shot.Origin + shot.Direction * missTracerLength;
            }

            if (to.HasValue)
            {
                var path = to.Value - from;
                var tracerRotation = path != Vector3.zero ? Quaternion.LookRotation(path) : muzzleTransform.rotation;
                var tracer = instances.Spawn(tracerPrefab, from, tracerRotation, null, this);
                FeedbackInstances.SetLine(tracer, from, to.Value);
            }

            if (!shot.IsPending)
            {
                SpawnImpact(shot);
            }
        }

        /// <summary>기다리던 결과가 온 발의 맞은 자리와 명중 표시를 띄운다. 거절됐거나 대상이 없어졌으면 아무것도 띄우지 않는다.</summary>
        internal void OnShotResolved(PlayerWeapon shooter, PlayerShot shot, WeaponVerdict verdict)
        {
            if (CanSpawn && shot.Result.HasValue)
            {
                SpawnImpact(shot);
            }
        }

        private void SpawnImpact(PlayerShot shot)
        {
            if (!shot.HitPoint.HasValue)
            {
                return;
            }

            var point = shot.HitPoint.Value;
            var rotation = ImpactRotation(shot);
            if (!shot.Result.HasValue)
            {
                instances.Spawn(impactPrefab, point, rotation, null, this);
            }
            else if (shot.Result.Value == AttackHitResult.Applied)
            {
                instances.Spawn(impactDamagePrefab, point, rotation, null, this);
                if (screenAnchor != null && !IsOtherPlayer)
                {
                    instances.Spawn(hitMarkerPrefab, screenAnchor.position, screenAnchor.rotation, screenAnchor, this);
                }
            }
            else
            {
                instances.Spawn(impactNoDamagePrefab, point, rotation, null, this);
            }
        }

        private bool CanSpawn => this != null && enabled && gameObject.activeInHierarchy;

        // 맞은 면을 향하게 한다. 맞은 콜라이더에 같은 레이를 다시 쏴 법선을 얻고, 못 얻으면 레이 반대 방향.
        // 유닛의 몸(CharacterController)은 사격 판정과 같은 선언된 캡슐(BodyHitShape)에서 법선을 얻는다(#237).
        private static Quaternion ImpactRotation(PlayerShot shot)
        {
            if (shot.Direction == Vector3.zero)
            {
                return Quaternion.identity;
            }

            var ray = new Ray(shot.Origin, shot.Direction);
            if (shot.Collider is CharacterController body && body.enabled
                && BodyHitShape.Raycast(body, ray, shot.Distance + 0.01f, out _, out var bodyNormal))
            {
                return Quaternion.LookRotation(bodyNormal);
            }

            if (shot.Collider != null
                && shot.Collider.Raycast(new Ray(shot.Origin, shot.Direction), out var hit, shot.Distance + 0.01f))
            {
                return Quaternion.LookRotation(hit.normal);
            }

            return Quaternion.LookRotation(-shot.Direction);
        }

        private void OnAttackChanged(PlayerWeapon changed)
        {
            ClearAll();
            UpdatePersistent();
        }

        private void ClearAll()
        {
            instances.Clear();
            reloading = default;
        }
    }
}
