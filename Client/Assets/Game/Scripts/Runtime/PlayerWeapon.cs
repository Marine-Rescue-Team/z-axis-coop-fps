using System;
using Game.Core;
using Game.Data;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Runtime
{
    /// <summary>
    /// 플레이어 무기. UnitLink가 연결되면 그 유닛의 Attack을 만들고, Fire·Reload 입력으로 쏘고 재장전한다.
    /// 스킬이 있는 캐릭터는 스킬 묶음이 가진 Attack(Hero.Attack)을 SetAttack으로 넘겨 그걸 쓴다. 그래야 스킬 배율이 실제 사격에 걸린다.
    /// 쏠 수 있는지, 탄 퍼짐의 크기, 피해량은 코어의 Attack이 정하고, 여기서는 화면 중앙에서 그 퍼짐 안으로 흩뜨린 레이로
    /// 누구를(FindHit: 유닛의 몸은 선언된 캡슐) 어느 부위(머리 판정 HeadHitbox)에 맞혔는지만 정한다.
    /// 시간: 이 컴포넌트의 Update가 지금 Attack의 Tick을 부르는 유일한 곳이다. 다른 곳에서 같은 Attack을 Tick하지 않는다.
    /// 이동 드라이버(실행 순서 0)가 몸을 옮긴 뒤에 조준하도록 늦게 돈다.
    /// </summary>
    [DefaultExecutionOrder(10)]
    [RequireComponent(typeof(UnitLink))]
    public sealed class PlayerWeapon : MonoBehaviour
    {
        [Tooltip("무기 수치. 엠버 돌격소총은 Data/Attacks/EmberRifle.")]
        [SerializeField] private AttackDefinitionAsset definition;

        [Tooltip("조준 카메라. 화면 중앙으로 레이캐스트한다.")]
        [SerializeField] private Camera viewCamera;

        [Tooltip("커서가 잠겨 있을 때만 쏜다. 비우면 같은 오브젝트에서 찾고, 그래도 없으면 늘 쏠 수 있다고 본다.")]
        [SerializeField] private PlayerLook look;

        [Tooltip("레이캐스트 최대 거리, m. 사거리보다 길게 둬서 사거리 밖 명중도 코어가 거르게 한다.")]
        [SerializeField, Min(0.01f)] private float rayLength = 200f;

        [Tooltip("레이캐스트가 볼 레이어.")]
        [SerializeField] private LayerMask hitLayers = Physics.DefaultRaycastLayers;

        [Tooltip("PlayerControls의 Player/Fire (버튼, 누르고 있으면 연사).")]
        [SerializeField] private InputActionReference fire;

        [Tooltip("PlayerControls의 Player/Reload (버튼).")]
        [SerializeField] private InputActionReference reload;

        // 한 레이에 겹쳐 맞는 콜라이더 수의 상한. 자기 콜라이더를 건너뛰고 남는 만큼만 있으면 된다(유닛의 몸은 FindHit이 따로 본다).
        private readonly RaycastHit[] hitBuffer = new RaycastHit[16];

        private UnitLink link;
        private InputAction fireAction;
        private InputAction reloadAction;

        // 커서가 풀린 동안 누르기 시작한 발사는 버튼을 뗄 때까지 막는다(잠금을 되돌리는 클릭이 쏘지 않게).
        private bool triggerBlocked;

        // 지난 Update 끝에 커서가 잠겨 있었는지. 보기(PlayerLook)는 버튼을 뗄 때 다시 잠그므로,
        // 한 프레임 안에 눌렀다 뗀 빠른 클릭이면 이번 프레임에는 이미 잠긴 것으로 보인다. 그 클릭이 쏘지 않게 함께 본다.
        private bool wasLockedLastFrame;

        private Attack currentAttack;

        /// <summary>지금 무기의 공격 상태. 연결 전·해제 후 null.</summary>
        public Attack Attack
        {
            get => currentAttack;
            private set
            {
                currentAttack = value;
                View = value != null ? new CoreWeaponView(value) : null;
            }
        }

        /// <summary>표시 코드(PlayerWeaponFeedback, PlayerCrosshair)가 보는 지금 Attack의 읽기 전용 상태. Attack이 없으면 null.</summary>
        public IWeaponView View { get; private set; }

        /// <summary>Attack이 새로 만들어지거나, SetAttack으로 바뀌거나, 없어졌다.</summary>
        public event Action<PlayerWeapon> AttackChanged;

        /// <summary>한 발을 쏘고 판정까지 끝났다. 빗나가도 올린다.</summary>
        public event Action<PlayerWeapon, PlayerShot> Shot;

        /// <summary>
        /// 바깥(예: EmberKit의 Hero.Attack)이 만든 Attack으로 바꾸고 AttackChanged를 올린다. 이미 그 Attack이면 아무 일도 하지 않는다.
        /// attack의 주인은 지금 UnitLink에 연결된 유닛이어야 한다(아니면 예외). 연결이 풀리거나 다른 유닛이 연결되면
        /// 넘긴 Attack은 버려지고(해제 시 null, 새 연결 시 이 컴포넌트가 만든 Attack), 필요하면 바깥이 다시 넘긴다.
        /// </summary>
        public void SetAttack(Attack attack)
        {
            if (attack == null)
            {
                throw new ArgumentNullException(nameof(attack));
            }

            var unit = Link.Unit;
            if (unit == null || attack.Owner != unit)
            {
                throw new ArgumentException("무기의 주인이 연결된 유닛과 다르다.", nameof(attack));
            }

            if (ReferenceEquals(attack, Attack))
            {
                return;
            }

            Attack = attack;
            triggerBlocked = false;
            AttackChanged?.Invoke(this);
        }

        // Awake가 불리지 않는 경우(에디트 모드 테스트)에도 쓸 수 있게 처음 쓸 때 찾는다.
        private UnitLink Link => link != null ? link : link = GetComponent<UnitLink>();

        private void Awake()
        {
            link = GetComponent<UnitLink>();
            if (look == null)
            {
                look = GetComponent<PlayerLook>();
            }

            // 꺼져 있는 동안의 연결도 따라가도록 켜기·끄기가 아니라 수명 동안 듣는다.
            link.Bound += OnLinkBound;
            link.Unbound += OnLinkUnbound;
            if (link.Unit != null)
            {
                OnLinkBound(link);
            }
        }

        private void OnDestroy()
        {
            if (link != null)
            {
                link.Bound -= OnLinkBound;
                link.Unbound -= OnLinkUnbound;
            }
        }

        private void OnEnable()
        {
            fireAction = fire.ActionOrNull();
            reloadAction = reload.ActionOrNull();
            fireAction?.Enable();
            reloadAction?.Enable();
        }

        private void OnDisable()
        {
            fireAction?.Disable();
            reloadAction?.Disable();

            // 꺼진 동안 커서가 풀렸다 잠겨도(예: 결과 화면 뒤 재시작) 다시 켜진 첫 프레임을 "방금 잠김"으로 보게 한다.
            // 그러지 않으면 켜지기 전의 잠김이 남아 다시 켜진 첫 프레임의 클릭이 바로 쏜다(#202).
            wasLockedLastFrame = false;
        }

        private void Update()
        {
            var cursorLocked = look == null || look.IsCursorLocked;
            var lockedSinceLastFrame = cursorLocked && wasLockedLastFrame;
            wasLockedLastFrame = cursorLocked;

            var attack = Attack;
            if (attack == null)
            {
                return;
            }

            attack.Tick(Time.deltaTime);

            if (reloadAction != null && reloadAction.WasPressedThisFrame())
            {
                attack.StartReload();
            }

            // 한 입력 업데이트 안에 눌렀다 뗀 빠른 클릭도 이번 프레임에 누른 것으로 친다.
            var fireHeld = fireAction != null && (fireAction.IsPressed() || fireAction.WasPressedThisFrame());
            if (!fireHeld)
            {
                triggerBlocked = false;
            }
            else if (!lockedSinceLastFrame)
            {
                triggerBlocked = true;
            }

            // Attack 안내대로 누르고 있는 동안 프레임마다 한 번만 부른다. 연사 속도는 Attack이 맞춘다.
            if (fireHeld && !triggerBlocked && attack.TryFire())
            {
                Shoot(attack);
            }
        }

        internal void Shoot(Attack attack)
        {
            if (viewCamera == null)
            {
                Shot?.Invoke(this, new PlayerShot(Vector3.zero, Vector3.zero, null, null, 0f, null));
                return;
            }

            var center = viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            var direction = SpreadDirection(center.direction, viewCamera.transform.up, attack.LastShotSpread,
                UnityEngine.Random.value, UnityEngine.Random.value);
            var ray = new Ray(center.origin, direction);
            if (!FindHit(ray, rayLength, hitLayers, transform, hitBuffer, out var hitCollider, out var hitPoint,
                    out var hitDistance))
            {
                Shot?.Invoke(this, new PlayerShot(ray.origin, ray.direction, null, null, 0f, null));
                return;
            }

            AttackHitResult? result = null;
            var zone = HitZone.Body;
            if (UnitLink.TryGetDamageable(hitCollider, out var damageable))
            {
                zone = ResolveZone(ray, hitCollider, hitDistance);
                // 총알이 날아온 방향(사격 방향)으로 민다(#267, 쓰러지는 방향 표시).
                result = attack.ApplyHit(damageable, hitDistance, zone, ray.direction.ToNumerics());
            }

            Shot?.Invoke(this, new PlayerShot(ray.origin, ray.direction, hitPoint, hitCollider, hitDistance, result,
                zone));
        }

        /// <summary>
        /// forward(길이 1)에서 spreadDegrees 안으로 흩뜨린 방향(길이 1). spreadDegrees가 0 이하면 forward 그대로다.
        /// u, v는 0~1 난수. 벗어난 각도는 spreadDegrees × √u라 퍼짐 원 안에 고르게 흩어지고, v는 어느 쪽으로 벗어날지(0~360도)다.
        /// up은 forward와 나란하지 않은 아무 방향(카메라 위쪽).
        /// </summary>
        internal static Vector3 SpreadDirection(Vector3 forward, Vector3 up, float spreadDegrees, float u, float v)
        {
            if (!(spreadDegrees > 0f))
            {
                return forward;
            }

            var axis = Vector3.Cross(forward, up);
            if (axis.sqrMagnitude < 1e-8f)
            {
                axis = Vector3.Cross(forward, Vector3.right);
            }

            var tilted = Quaternion.AngleAxis(spreadDegrees * Mathf.Sqrt(Mathf.Clamp01(u)), axis.normalized) * forward;
            return (Quaternion.AngleAxis(Mathf.Clamp01(v) * 360f, forward) * tilted).normalized;
        }

        /// <summary>
        /// 사격 레이(원점에서 maxDistance 안, layers)가 처음 맞히는 것. 자기(owner와 자식)는 맞지 않는다. 아무것도 없으면 false.
        /// 유닛의 몸(UsesDeclaredBody인 CharacterController)은 물리 모양이 아니라 선언된 캡슐(BodyHitShape)로 판정한다(#237).
        /// 물리 레이캐스트는 그 밖의 것(지형, 상자, 거점, 유닛의 다른 콜라이더)까지의 거리를 정하고, 레이가 그보다 가까이에서
        /// 선언된 캡슐에 들어가는 유닛이 있으면 그 가운데 가장 가까운 것이 맞는다. 그래서 엄폐물 뒤의 적은 맞지 않고,
        /// 겹친 적은 가까운 쪽이 맞으며, 쓰러진 적(몸 콜라이더가 꺼짐, DownedBodyColliders)은 지금처럼 맞지 않는다.
        /// 몸 후보는 연결된 유닛 전체(UnitLink.Linked)와 레이가 물리로 맞힌 몸이다. 맞은 지점은 캡슐에 들어간 곳이고,
        /// 원점이 캡슐 안이면(붙어서 쏠 때) 거리 0이다. hits는 물리 결과를 담을 버퍼다(가득 차면 넘친 것은 보지 않는다).
        /// 무기 밖에서 같은 판정으로 쏘는 곳(시험 씬)도 이걸 부른다.
        /// </summary>
        public static bool FindHit(Ray ray, float maxDistance, LayerMask layers, Transform owner, RaycastHit[] hits,
            out Collider collider, out Vector3 point, out float distance)
        {
            collider = null;
            point = default;
            distance = maxDistance;
            var found = false;
            var count = Physics.RaycastNonAlloc(ray, hits, maxDistance, layers, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var hit = hits[i];
                hits[i] = default;
                if (hit.collider == null || hit.collider.transform.IsChildOf(owner))
                {
                    continue;
                }

                if (UsesDeclaredBody(hit.collider, layers))
                {
                    // 물리 모양은 선언된 캡슐보다 작다. 몸은 아래에서 선언된 캡슐로 본다.
                    TryBody((CharacterController)hit.collider, ref collider, ref point, ref distance, ref found);
                    continue;
                }

                if (!found || hit.distance < distance)
                {
                    found = true;
                    collider = hit.collider;
                    point = hit.point;
                    distance = hit.distance;
                }
            }

            foreach (var link in UnitLink.Linked)
            {
                if (link != null && link.TryGetComponent<CharacterController>(out var body)
                    && UsesDeclaredBody(body, layers) && !link.transform.IsChildOf(owner))
                {
                    TryBody(body, ref collider, ref point, ref distance, ref found);
                }
            }

            return found;

            void TryBody(CharacterController body, ref Collider nearest, ref Vector3 nearestPoint,
                ref float nearestDistance, ref bool any)
            {
                if (BodyHitShape.Raycast(body, ray, nearestDistance, out var entry, out _)
                    && (!any || entry < nearestDistance))
                {
                    any = true;
                    nearest = body;
                    nearestDistance = entry;
                    nearestPoint = ray.origin + ray.direction.normalized * entry;
                }
            }
        }

        /// <summary>
        /// 사격이 선언된 캡슐로 판정하는 몸인지: 켜져 있고 활성인 CharacterController로, 사격 레이어에 들고,
        /// 같은 오브젝트의 UnitLink가 유닛에 연결돼 있다. 그 밖의 콜라이더는 물리 모양 그대로 맞는다.
        /// </summary>
        internal static bool UsesDeclaredBody(Collider collider, LayerMask layers)
        {
            return collider is CharacterController && collider.enabled && collider.gameObject.activeInHierarchy
                && (layers.value & (1 << collider.gameObject.layer)) != 0
                && collider.TryGetComponent<UnitLink>(out var link) && link.Unit != null;
        }

        /// <summary>
        /// 레이가 맞힌 콜라이더(hitCollider, 거리 hitDistance)가 유닛(UnitLink)의 것일 때, 그 유닛의 어느 부위를 맞혔는지.
        /// 같은 레이가 그 유닛의 머리 구(HeadHitbox)를 지나면 Head, 아니면 Body. 유닛이 아니면(거점, 상자 등) Body.
        /// 머리 구는 몸(CharacterController면 선언된 캡슐, FindHit) 안에 두므로 머리를 지나는 레이는 늘 몸에 먼저 맞는다.
        /// 그래서 몸에 들어간 곳에서 몸 크기만큼 더 간 곳까지만 본다(몸을 지나 뒤에 있는 다른 것의 머리는 보지 않는다).
        /// 머리 구는 쏘는 순간의 transform으로 계산하므로 같은 프레임에 움직인 적도 지금 자리로 판정한다.
        /// </summary>
        internal static HitZone ResolveZone(Ray ray, Collider hitCollider, float hitDistance)
        {
            if (hitCollider == null)
            {
                return HitZone.Body;
            }

            var owner = hitCollider.GetComponentInParent<UnitLink>();
            // 맞힌 몸에서 이만큼 더 들어간 곳까지 머리를 본다. 몸 안의 머리라면 몸 표면 뒤 몸 지름 안에 있다.
            var reach = hitDistance + (hitCollider is CharacterController body
                ? BodyHitShape.Extent(body)
                : hitCollider.bounds.size.magnitude);
            return HeadHitbox.RayHitsHeadOf(owner, ray, reach) ? HitZone.Head : HitZone.Body;
        }

        private void OnLinkBound(UnitLink boundLink)
        {
            Attack = null;
            if (definition == null)
            {
                Debug.LogError("PlayerWeapon: definition(AttackDefinitionAsset)이 비어 있다.", this);
            }
            else
            {
                try
                {
                    Attack = new Attack(boundLink.Unit, definition.ToDefinition());
                }
                catch (ArgumentException exception)
                {
                    Debug.LogError("PlayerWeapon: definition 값이 범위를 벗어났다. " + exception.Message, this);
                }
            }

            triggerBlocked = false;
            AttackChanged?.Invoke(this);
        }

        private void OnLinkUnbound(UnitLink unboundLink)
        {
            Attack = null;
            AttackChanged?.Invoke(this);
        }
    }
}
