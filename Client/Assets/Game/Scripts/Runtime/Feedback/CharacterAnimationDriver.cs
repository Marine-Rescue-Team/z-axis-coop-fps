using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 캐릭터 몸(3인칭 모델)의 애니메이터를 움직인다(#219). 값 계산은 CharacterAnimationState에 있고, 여기서는 입력을 모아 넣고 결과를 애니메이터에 옮긴다.
    /// 표시 코드라 코어 객체는 보지 않는다(#192). 보는 것:
    /// <list type="bullet">
    /// <item>이동: 이 오브젝트의 위치 변화로 잰 평면 속도와 이 오브젝트의 앞 방향. 원격 플레이어도 오브젝트가 옮겨지므로 그대로 쓴다.
    /// 한 프레임에 maxTrackedSpeed보다 빨리 움직인 것(부활 지점으로 옮기기 등)은 이동으로 보지 않는다.</item>
    /// <item>쏘기: PlayerWeapon.View(IWeaponView)의 ShotCount가 는 만큼 쏜 것으로 본다. 뷰가 바뀐 프레임은 세지 않는다.</item>
    /// <item>돌진과 방울 호령: EmberKitDriver.View(IEmberKitView)의 IsCharging, 그리고 IsHornCallCasting이나 IsHornCallActive(누른 순간
    /// 시전이 켜지고, 효과가 걸리는 순간 시전이 꺼지며 효과가 켜지므로 한 번의 호령에 한 번 이어서 켜져 있다). 엠버가 아니면(없으면) 둘 다 꺼진 것으로 본다.</item>
    /// <item>점프·낙하·착지와 앉기(#230): 위 속도는 이 오브젝트의 높이 변화로 잰다(순간 이동은 위와 같이 버린다). 땅에 닿았는지와 앉았는지는
    /// 오브젝트의 움직임으로 가릴 수 없어(경사를 내려가는 것과 떨어지는 것, 점프 꼭대기와 서 있는 것이 같아 보이고, 앉기는 움직임이 없다)
    /// 같은 오브젝트의 UnitMotorDriver가 내놓는 IsGrounded·IsCrouched(값만 읽는 속성)를 본다. 없거나 꺼져 있으면 땅 위에 서 있는 것으로 본다.
    /// 한 프레임의 3차원 이동이 maxTrackedSpeed를 넘으면 수평·위 속도를 모두 버린다(순간 이동).</item>
    /// </list>
    /// 애니메이터: 파라미터 MoveX·MoveY(이동 블렌드), MoveSpeed(이동 상태의 재생 속도 배율), Charging(돌진 상태),
    /// Crouched(앉은 이동 상태), AirPhase(공중 동작 단계, CharacterAirPhase의 정수 값)를 쓰고,
    /// 상체 쏘기 층(fireLayer 이름)의 무게를 맞춘다. 쏜 프레임마다 그 층의 반동 동작(한 번의 반동, 반복하지 않는다)을 처음부터 다시 튼다:
    /// 같은 클립을 든 두 상태(fireStateA, fireStateB)를 번갈아 kickBlendTime 동안 섞어 넘어가므로, 반동 도중에 다음 발이 와도 튀지 않는다.
    /// 한 프레임에 여러 발이면 그 프레임에 한 번만 다시 튼다(보이는 것은 한 번이다).
    /// 방울 호령을 쓰면 상체 호령 층(gestureLayer 이름, 쏘기 층 위)의 HornCall 상태를 처음부터 한 번 틀고 그 층의 무게를 맞춘다.
    /// 루트 모션은 쓰지 않는다(이동은 UnitMotorDriver가 한다).
    /// 이동·무기·스킬이 이번 프레임 몸을 옮긴 뒤에 읽도록 늦게 돈다.
    /// </summary>
    [DefaultExecutionOrder(20)]
    [DisallowMultipleComponent]
    public sealed class CharacterAnimationDriver : MonoBehaviour
    {
        private static readonly int MoveXId = Animator.StringToHash("MoveX");
        private static readonly int MoveYId = Animator.StringToHash("MoveY");
        private static readonly int MoveSpeedId = Animator.StringToHash("MoveSpeed");
        private static readonly int ChargingId = Animator.StringToHash("Charging");
        private static readonly int CrouchedId = Animator.StringToHash("Crouched");
        private static readonly int AirPhaseId = Animator.StringToHash("AirPhase");
        private static readonly int FireStateAId = Animator.StringToHash("FireA");
        private static readonly int FireStateBId = Animator.StringToHash("FireB");
        private static readonly int HornCallStateId = Animator.StringToHash("HornCall");

        [Tooltip("몸 모델의 애니메이터.")]
        [SerializeField] private Animator animator;

        [Tooltip("상체 쏘기 층의 이름. 무게를 이 컴포넌트가 맞춘다.")]
        [SerializeField] private string fireLayer = "UpperBodyFire";

        [Tooltip("상체 호령 층의 이름. 무게를 이 컴포넌트가 맞춘다.")]
        [SerializeField] private string gestureLayer = "UpperBodyGesture";

        [Tooltip("반동을 다시 틀 때 앞 반동에서 넘어가는 시간, 초. 연사 간격(0.083초)보다 짧게 둔다.")]
        [SerializeField, Min(0f)] private float kickBlendTime = 0.03f;

        [Tooltip("한 프레임 이동을 속도로 볼 상한, m/s. 이보다 빠른 이동(순간 이동)은 버린다. 엠버 돌진(20m/s)보다 크게 둔다.")]
        [SerializeField, Min(0.01f)] private float maxTrackedSpeed = 40f;

        [SerializeField] private CharacterAnimationSettings settings = CharacterAnimationSettings.Default;

        private CharacterAnimationState state;
        private PlayerWeapon weapon;
        private EmberKitDriver kitDriver;
        private UnitMotorDriver motor;
        private int fireLayerIndex = -1;
        private int gestureLayerIndex = -1;
        private Vector3 lastPosition;
        private bool hasLastPosition;
        private IWeaponView seenWeapon;
        private IEmberKitView seenKit;
        private bool kickOnB;

        /// <summary>계산 상태. 테스트와 확인용.</summary>
        internal CharacterAnimationState State => state ??= new CharacterAnimationState(settings);

        /// <summary>몸 모델의 애니메이터.</summary>
        public Animator Animator => animator;

        /// <summary>상체 쏘기 층의 이름.</summary>
        public string FireLayer => fireLayer;

        /// <summary>상체 호령 층의 이름.</summary>
        public string GestureLayer => gestureLayer;

        /// <summary>켜진 뒤 다시 튼 반동 수(쏜 발 수와 같아야 한다). 확인용.</summary>
        public int KickCount => State.TotalKicks;

        /// <summary>켜진 뒤 튼 호령 동작 수. 확인용.</summary>
        public int HornCallCount => State.TotalHornCalls;

        /// <summary>마지막으로 튼 호령 동작이 끊기지 않고 이어지고 있는지(CharacterAnimationState.HornCallGesturePlaying).</summary>
        public bool IsHornCallGesturePlaying => State.HornCallGesturePlaying;

        private void Awake()
        {
            weapon = GetComponent<PlayerWeapon>();
            kitDriver = GetComponent<EmberKitDriver>();
            motor = GetComponent<UnitMotorDriver>();
            if (animator != null)
            {
                animator.applyRootMotion = false;
                fireLayerIndex = animator.GetLayerIndex(fireLayer);
                gestureLayerIndex = animator.GetLayerIndex(gestureLayer);
            }
        }

        private void OnEnable()
        {
            hasLastPosition = false;
            State.Reset();
            // 다시 켜면 지금 뷰를 처음 보는 것으로 친다. 그래야 꺼지기 전부터 쌓인 발 수를 반동으로 세지 않고,
            // 이미 켜져 있는 호령의 동작을 다시 틀지 않는다(첫 Step은 기준만 잡는다).
            seenWeapon = null;
            seenKit = null;
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>한 프레임을 진행한다. Update가 부르고, 테스트는 직접 부른다.</summary>
        internal void Tick(float dt)
        {
            if (!(dt > 0f))
            {
                return;
            }

            var position = transform.position;
            var velocity = Vector3.zero;
            var verticalSpeed = 0f;
            if (hasLastPosition)
            {
                // 순간 이동(부활·재시작 자리로 옮기기)은 3차원 거리로 한 번에 거른다. 수평으로 멀리 옮겨지며 높이가 조금 바뀐 것을
                // 위 속도로 읽으면, 옮길 때 접지가 풀린 몸(ResetMotion)이 가짜 점프 동작을 튼다.
                var moved = position - lastPosition;
                if (moved.magnitude <= maxTrackedSpeed * dt)
                {
                    verticalSpeed = moved.y / dt;
                    moved.y = 0f;
                    velocity = moved / dt;
                }
            }

            lastPosition = position;
            hasLastPosition = true;

            var kit = kitDriver != null ? kitDriver.View : null;
            var view = weapon != null ? weapon.View : null;
            // 꺼진 모터는 스텝을 돌지 않아 접지·앉기 값이 맞지 않는다(처음 값은 공중). 없는 것과 같이 땅 위에 서 있는 것으로 본다.
            var activeMotor = motor != null && motor.enabled ? motor : null;
            var input = new CharacterAnimationInput
            {
                Velocity = velocity,
                Forward = transform.forward,
                Charging = kit != null && kit.IsCharging,
                ShotCount = view != null ? view.ShotCount : 0,
                ShotSourceChanged = !ReferenceEquals(view, seenWeapon),
                HornCallActive = kit != null && (kit.IsHornCallCasting || kit.IsHornCallActive),
                HornCallCasting = kit != null && kit.IsHornCallCasting,
                KitSourceChanged = !ReferenceEquals(kit, seenKit),
                Airborne = activeMotor != null && !activeMotor.IsGrounded,
                VerticalSpeed = verticalSpeed,
                Crouched = activeMotor != null && activeMotor.IsCrouched,
            };
            seenWeapon = view;
            seenKit = kit;
            State.Step(dt, input);
            Apply();
        }

        private void Apply()
        {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null)
            {
                return;
            }

            animator.SetFloat(MoveXId, State.Blend.x);
            animator.SetFloat(MoveYId, State.Blend.y);
            animator.SetFloat(MoveSpeedId, State.PlaybackSpeed);
            animator.SetBool(ChargingId, State.Charging);
            animator.SetBool(CrouchedId, State.Crouched);
            animator.SetInteger(AirPhaseId, (int)State.AirPhase);
            if (fireLayerIndex >= 0)
            {
                animator.SetLayerWeight(fireLayerIndex, State.FireWeight);
                if (State.KicksThisFrame > 0)
                {
                    kickOnB = !kickOnB;
                    animator.CrossFadeInFixedTime(kickOnB ? FireStateBId : FireStateAId, kickBlendTime, fireLayerIndex, 0f);
                }
            }

            if (gestureLayerIndex >= 0)
            {
                animator.SetLayerWeight(gestureLayerIndex, State.HornCallWeight);
                if (State.HornCallStarted)
                {
                    animator.Play(HornCallStateId, gestureLayerIndex, 0f);
                }
            }
        }
    }
}
