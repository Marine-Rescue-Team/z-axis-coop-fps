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
    /// 쏠 수 있는지와 피해량은 코어의 Attack이 정하고, 여기서는 화면 중앙 레이캐스트로 누구를 맞혔는지만 정한다.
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

        // 한 레이에 겹쳐 맞는 콜라이더 수의 상한. 자기 콜라이더를 건너뛰고 남는 만큼만 있으면 된다.
        private readonly RaycastHit[] hitBuffer = new RaycastHit[16];

        private UnitLink link;
        private InputAction fireAction;
        private InputAction reloadAction;

        // 커서가 풀린 동안 누르기 시작한 발사는 버튼을 뗄 때까지 막는다(잠금을 되돌리는 클릭이 쏘지 않게).
        private bool triggerBlocked;

        // 지난 Update 끝에 커서가 잠겨 있었는지. 보기(PlayerLook)는 버튼을 뗄 때 다시 잠그므로,
        // 한 프레임 안에 눌렀다 뗀 빠른 클릭이면 이번 프레임에는 이미 잠긴 것으로 보인다. 그 클릭이 쏘지 않게 함께 본다.
        private bool wasLockedLastFrame;

        /// <summary>지금 무기의 공격 상태. 연결 전·해제 후 null.</summary>
        public Attack Attack { get; private set; }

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

        private void Shoot(Attack attack)
        {
            if (viewCamera == null)
            {
                Shot?.Invoke(this, new PlayerShot(Vector3.zero, Vector3.zero, null, null, 0f, null));
                return;
            }

            var ray = viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            var count = Physics.RaycastNonAlloc(ray, hitBuffer, rayLength, hitLayers, QueryTriggerInteraction.Ignore);

            // 결과는 거리순이 아니다. 자기 몸(CharacterController 등)을 뺀 가장 가까운 것을 고른다.
            var nearest = -1;
            for (var i = 0; i < count; i++)
            {
                if (hitBuffer[i].collider.transform.IsChildOf(transform))
                {
                    continue;
                }

                if (nearest < 0 || hitBuffer[i].distance < hitBuffer[nearest].distance)
                {
                    nearest = i;
                }
            }

            if (nearest < 0)
            {
                Shot?.Invoke(this, new PlayerShot(ray.origin, ray.direction, null, null, 0f, null));
                return;
            }

            var hit = hitBuffer[nearest];
            AttackHitResult? result = null;
            if (UnitLink.TryGetDamageable(hit.collider, out var damageable))
            {
                result = attack.ApplyHit(damageable, hit.distance);
            }

            Shot?.Invoke(this, new PlayerShot(ray.origin, ray.direction, hit.point, hit.collider, hit.distance, result));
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
