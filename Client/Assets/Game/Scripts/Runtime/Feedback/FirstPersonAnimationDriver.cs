using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 1인칭 팔과 무기(카메라 아래 WeaponModel)의 애니메이터를 움직인다(#245). 값 계산은 FirstPersonAnimationState에 있고,
    /// 여기서는 입력을 모아 넣고 결과를 애니메이터에 옮긴다. 표시 코드라 코어 객체는 보지 않는다(#192). 보는 것:
    /// <list type="bullet">
    /// <item>이동: 이 오브젝트의 위치 변화로 잰 평면 속도(한 프레임에 maxTrackedSpeed보다 빠른 이동은 버린다)와
    /// 같은 오브젝트 UnitMotorDriver의 IsGrounded(없으면 땅 위로 본다).</item>
    /// <item>쏘기: PlayerWeapon.View(IWeaponView)의 ShotCount가 는 만큼. 뷰가 바뀐 프레임은 세지 않는다.</item>
    /// <item>재장전: 같은 뷰의 IsReloading과 ReloadProgress. 재장전 동작은 재생 속도가 아니라 진행 값으로 위치를 정한다
    /// (애니메이터 상태의 Motion Time 파라미터 ReloadTime). 그래서 클립 길이(2.1초)와 실제 재장전 시간(2초 ÷ 배율)이 달라도
    /// 탄창이 차는 순간에 동작이 끝난다.</item>
    /// <item>돌진과 방울 호령(#261): 같은 오브젝트 EmberKitDriver.View(IEmberKitView)의 IsCharging, IsHornCallCasting, IsHornCallActive.
    /// 엠버가 아니면(없으면) 꺼진 것으로 본다.</item>
    /// </list>
    /// 애니메이터: Base 층의 대기·이동 블렌드(파라미터 Move), 쏘기 층(fireLayer, 무게를 이 컴포넌트가 맞춘다)의 FireA·FireB를
    /// 쏜 프레임마다 번갈아 kickBlendTime 동안 섞어 처음부터 다시 튼다(CharacterAnimationDriver와 같은 방식),
    /// 재장전 층(reloadLayer)의 Reload 상태 위치(파라미터 ReloadTime)와 그 층의 무게,
    /// 호령 층(hornCallLayer, 맨 위)의 HornCall 상태를 호령을 쓸 때 처음부터 한 번 틀고 그 층의 무게를 맞춘다.
    /// 호령 클립의 내리치는 순간 이벤트(HornCallRelease)는 이 애니메이터 오브젝트의 EmberAnimationEvents가 받는다.
    /// 이동·무기가 이번 프레임을 진행한 뒤에 읽도록 늦게 돈다.
    /// </summary>
    [DefaultExecutionOrder(20)]
    [DisallowMultipleComponent]
    public sealed class FirstPersonAnimationDriver : MonoBehaviour
    {
        private static readonly int MoveId = Animator.StringToHash("Move");
        private static readonly int ReloadTimeId = Animator.StringToHash("ReloadTime");
        private static readonly int FireStateAId = Animator.StringToHash("FireA");
        private static readonly int FireStateBId = Animator.StringToHash("FireB");
        private static readonly int HornCallStateId = Animator.StringToHash("HornCall");

        [Tooltip("1인칭 팔과 무기 모델의 애니메이터.")]
        [SerializeField] private Animator animator;

        [Tooltip("쏘기 층의 이름. 무게를 이 컴포넌트가 맞춘다.")]
        [SerializeField] private string fireLayer = "Fire";

        [Tooltip("재장전 층의 이름. 무게를 이 컴포넌트가 맞춘다.")]
        [SerializeField] private string reloadLayer = "Reload";

        [Tooltip("방울 호령 층의 이름. 무게를 이 컴포넌트가 맞춘다.")]
        [SerializeField] private string hornCallLayer = "HornCall";

        [Tooltip("반동을 다시 틀 때 앞 반동에서 넘어가는 시간, 초. 연사 간격(0.125초)보다 짧게 둔다.")]
        [SerializeField, Min(0f)] private float kickBlendTime = 0.03f;

        [Tooltip("한 프레임 이동을 속도로 볼 상한, m/s. 이보다 빠른 이동(순간 이동)은 버린다.")]
        [SerializeField, Min(0.01f)] private float maxTrackedSpeed = 40f;

        [SerializeField] private FirstPersonAnimationSettings settings = FirstPersonAnimationSettings.Default;

        private FirstPersonAnimationState state;
        private PlayerWeapon weapon;
        private UnitMotorDriver motor;
        private EmberKitDriver kitDriver;
        private bool layersFound;
        private int fireLayerIndex = -1;
        private int reloadLayerIndex = -1;
        private int hornCallLayerIndex = -1;
        private Vector3 lastPosition;
        private bool hasLastPosition;
        private IWeaponView seenWeapon;
        private IEmberKitView seenKit;
        private bool kickOnB;

        /// <summary>계산 상태. 테스트와 확인용.</summary>
        internal FirstPersonAnimationState State => state ??= new FirstPersonAnimationState(settings);

        /// <summary>1인칭 모델의 애니메이터.</summary>
        public Animator Animator => animator;

        /// <summary>쏘기 층의 이름.</summary>
        public string FireLayer => fireLayer;

        /// <summary>재장전 층의 이름.</summary>
        public string ReloadLayer => reloadLayer;

        /// <summary>방울 호령 층의 이름.</summary>
        public string HornCallLayer => hornCallLayer;

        /// <summary>마지막으로 튼 호령 동작이 끊기지 않고 이어지고 있는지(FirstPersonAnimationState.HornCallGesturePlaying).</summary>
        public bool IsHornCallGesturePlaying => State.HornCallGesturePlaying;

        private void Awake()
        {
            weapon = GetComponent<PlayerWeapon>();
            motor = GetComponent<UnitMotorDriver>();
            kitDriver = GetComponent<EmberKitDriver>();
            if (animator != null)
            {
                animator.applyRootMotion = false;
            }
        }

        private void OnEnable()
        {
            hasLastPosition = false;
            State.Reset();
            // 다시 켜면 지금 뷰를 처음 보는 것으로 친다(이미 켜져 있는 호령의 동작을 다시 틀지 않는다).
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
            var speed = 0f;
            if (hasLastPosition)
            {
                var moved = position - lastPosition;
                moved.y = 0f;
                if (moved.magnitude <= maxTrackedSpeed * dt)
                {
                    speed = moved.magnitude / dt;
                }
            }

            lastPosition = position;
            hasLastPosition = true;

            var view = weapon != null ? weapon.View : null;
            var kit = kitDriver != null ? kitDriver.View : null;
            var input = new FirstPersonAnimationInput
            {
                PlanarSpeed = speed,
                Grounded = motor == null || motor.IsGrounded,
                ShotCount = view != null ? view.ShotCount : 0,
                ShotSourceChanged = !ReferenceEquals(view, seenWeapon),
                Reloading = view != null && view.IsReloading,
                ReloadProgress = view != null ? view.ReloadProgress : 0f,
                Charging = kit != null && kit.IsCharging,
                HornCallActive = kit != null && (kit.IsHornCallCasting || kit.IsHornCallActive),
                HornCallCasting = kit != null && kit.IsHornCallCasting,
                KitSourceChanged = !ReferenceEquals(kit, seenKit),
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

            // 프리팹을 생성해 놓은 캐릭터의 Awake에서는 애니메이터가 아직 준비되지 않아 층을 찾지 못한다(-1). 처음 쓸 때 찾는다(#195).
            if (!layersFound)
            {
                layersFound = true;
                fireLayerIndex = animator.GetLayerIndex(fireLayer);
                reloadLayerIndex = animator.GetLayerIndex(reloadLayer);
                hornCallLayerIndex = animator.GetLayerIndex(hornCallLayer);
            }

            animator.SetFloat(MoveId, State.MoveWeight);
            if (fireLayerIndex >= 0)
            {
                animator.SetLayerWeight(fireLayerIndex, State.FireWeight);
                if (State.KicksThisFrame > 0)
                {
                    kickOnB = !kickOnB;
                    animator.CrossFadeInFixedTime(kickOnB ? FireStateBId : FireStateAId, kickBlendTime, fireLayerIndex, 0f);
                }
            }

            if (reloadLayerIndex >= 0)
            {
                animator.SetLayerWeight(reloadLayerIndex, State.ReloadWeight);
                animator.SetFloat(ReloadTimeId, State.ReloadTime);
            }

            if (hornCallLayerIndex >= 0)
            {
                animator.SetLayerWeight(hornCallLayerIndex, State.HornCallWeight);
                if (State.HornCallStarted)
                {
                    animator.Play(HornCallStateId, hornCallLayerIndex, 0f);
                }
            }
        }
    }
}
