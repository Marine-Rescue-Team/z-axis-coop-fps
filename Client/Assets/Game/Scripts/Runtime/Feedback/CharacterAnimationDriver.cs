using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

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
    /// 이동 블렌드의 클립은 걸음 수가 같고(서기 3걸음 주기, 앉기 1주기) 같은 순간에 같은 발을 딛는다(#302). 대각선은 앞·뒤 클립과 옆 클립을 반씩 섞는데,
    /// 뒤쪽 대각선에는 반대편 옆 클립을 거꾸로 튼 것을 쓴다. 옆 클립은 가는 쪽으로 골반을 틀고 앞으로 걷는 동작이라, 뒷걸음과 섞으면 두 다리가 서로 지워진다.
    /// 애니메이터: 파라미터 MoveX·MoveY(이동 블렌드), MoveSpeed(이동 상태의 재생 속도 배율), Charging(돌진 상태),
    /// Crouched(앉은 이동 상태), AirPhase(공중 동작 단계, CharacterAirPhase의 정수 값)를 쓰고,
    /// 상체 쏘기 층(fireLayer 이름)의 무게를 맞춘다. 쏜 프레임마다 그 층의 반동 동작(한 번의 반동, 반복하지 않는다)을 처음부터 다시 튼다:
    /// 같은 클립을 든 두 상태(fireStateA, fireStateB)를 번갈아 kickBlendTime 동안 섞어 넘어가므로, 반동 도중에 다음 발이 와도 튀지 않는다.
    /// 한 프레임에 여러 발이면 그 프레임에 한 번만 다시 튼다(보이는 것은 한 번이다).
    /// 방울 호령을 쓰면 상체 호령 층(gestureLayer 이름, 쏘기 층 위)의 HornCall 상태를 처음부터 한 번 틀고 그 층의 무게를 맞춘다.
    /// 재장전(#263): 같은 무기 뷰의 IsReloading·ReloadProgress로 상체 재장전 층(reloadLayer 이름, 쏘기 층과 호령 층 사이)의 무게와
    /// Reload 상태의 위치(Motion Time 파라미터 ReloadTime)를 맞춘다. 탄창을 버리는 동안 손에 든 무기의 탄창(weaponMagazine)을 숨기고,
    /// 버리는 순간 그 자리에 droppedMagazine을 띄워 물리로 떨어뜨린다. 띄운 탄창은 스스로 사라지고, 이 몸이 띄운 것이 maxDroppedMagazines를
    /// 넘으면 오래된 것부터 지운다. 버린 탄창은 화면에 보이는 무기의 탄창 자리에서 떨어진다(재장전마다 하나):
    /// 내 캐릭터(PlayerLocality.IsLocalPlayer)이고 1인칭 무기가 보이면 1인칭 무기의 탄창(firstPersonMagazine, 왼손이 빼서 든다) 자리에서
    /// 떨어진다. 시점은 전신 동작과 따로, 탄창을 든 왼손이 화면 아래로 나가 있는 진행 값(settings.firstPersonMagazineReleaseProgress)이다.
    /// 1인칭 클립(Ember_FirstPerson_Reload)은 탄창을 버리지 않고 빼서 다시 끼우므로 1인칭 무기의 탄창은 숨기지 않는다(다시 올라올 때 새 탄창으로 읽힌다).
    /// 남의 캐릭터와, 1인칭 무기가 꺼진 내 캐릭터(개발용 3인칭 보기)는 3인칭 몸의 무기 탄창 자리에서 떨어진다.
    /// 떨어지는 탄창의 모양·재질·크기는 떨어진 자리의 탄창 렌더러를 그대로 따른다. 그래픽이 없는 실행(전용 서버)은 띄우지 않는다.
    /// 쓰러져 있는 동안(같은 오브젝트의 UnitLink.View.State가 Downed, #269)에는 코어의 재장전이 계속돼도 재장전 표시를 쓰러지기 직전 그대로 멈춘다:
    /// 탄창을 새로 버리지 않고, 탄창 숨김도 그때 그대로다(버리기 전이면 꽂힌 채, 이미 버려 숨긴 구간이면 숨긴 채. 버린 탄창이 바닥에 있는데
    /// 총에 탄창이 다시 보이면 탄창이 둘이 되기 때문이다). 되살아난 Tick은 그때의 재장전 진행을 기준으로만 잡는다(쓰러진 동안 지나간 버림을 뒤늦게 하지 않는다).
    /// 루트 모션은 쓰지 않는다(이동은 UnitMotorDriver가 한다).
    /// 상체와 총을 보는 방향으로 돌리는 일은 UpperBodyAim이 한다(#300). 여기서 켜질 때 붙이고, 보는 위아래 각도(LookPitch)를 낸다.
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
        private static readonly int ReloadTimeId = Animator.StringToHash("ReloadTime");

        /// <summary>화면에만 쓰는 것(떨어지는 탄창, 상체 조준 보정)을 할지(그래픽 장치가 있는지). 전용 서버는 그래픽이 없다. 테스트가 바꾼다.</summary>
        internal static Func<bool> HasGraphics = () => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        [Tooltip("몸 모델의 애니메이터.")]
        [SerializeField] private Animator animator;

        [Tooltip("상체 쏘기 층의 이름. 무게를 이 컴포넌트가 맞춘다.")]
        [SerializeField] private string fireLayer = "UpperBodyFire";

        [Tooltip("상체 호령 층의 이름. 무게를 이 컴포넌트가 맞춘다.")]
        [SerializeField] private string gestureLayer = "UpperBodyGesture";

        [Tooltip("상체 재장전 층의 이름. 무게를 이 컴포넌트가 맞춘다.")]
        [SerializeField] private string reloadLayer = "UpperBodyReload";

        [Tooltip("손에 든 3인칭 무기의 탄창 렌더러. 탄창을 버린 뒤 새 탄창이 들어가기 전까지 숨기고, 버리는 순간 이 자리에 버린 탄창을 띄운다.")]
        [SerializeField] private Renderer weaponMagazine;

        [Tooltip("1인칭 무기의 탄창 렌더러. 내 캐릭터이고 이 렌더러가 보이면 버린 탄창이 이 자리에서 떨어진다. 숨기지는 않는다.")]
        [SerializeField] private Renderer firstPersonMagazine;

        [Tooltip("버린 탄창 프리팹(DroppedMagazine). 비우면 띄우지 않는다.")]
        [SerializeField] private DroppedMagazine droppedMagazine;

        [Tooltip("이 몸이 띄운 탄창을 한꺼번에 남겨 두는 수. 넘으면 오래된 것부터 지운다.")]
        [SerializeField, Min(1)] private int maxDroppedMagazines = 4;

        [Tooltip("반동을 다시 틀 때 앞 반동에서 넘어가는 시간, 초. 연사 간격(0.083초)보다 짧게 둔다.")]
        [SerializeField, Min(0f)] private float kickBlendTime = 0.03f;

        [Tooltip("한 프레임 이동을 속도로 볼 상한, m/s. 이보다 빠른 이동(순간 이동)은 버린다. 엠버 돌진(20m/s)보다 크게 둔다.")]
        [SerializeField, Min(0.01f)] private float maxTrackedSpeed = 40f;

        [SerializeField] private CharacterAnimationSettings settings = CharacterAnimationSettings.Default;

        [Tooltip("상체와 총을 보는 방향으로 돌리는 수치(UpperBodyAim).")]
        [SerializeField] private UpperBodyAimSettings aim = UpperBodyAimSettings.Default;

        private CharacterAnimationState state;
        private PlayerWeapon weapon;
        private EmberKitDriver kitDriver;
        private UnitMotorDriver motor;
        private bool layersFound;
        private int fireLayerIndex = -1;
        private int gestureLayerIndex = -1;
        private int reloadLayerIndex = -1;
        private PlayerLocality locality;
        private PlayerLook look;
        private Vector3 lastVelocity;
        private readonly List<DroppedMagazine> dropped = new List<DroppedMagazine>();
        private Vector3 lastPosition;
        private bool hasLastPosition;
        private IWeaponView seenWeapon;
        private IEmberKitView seenKit;
        private bool kickOnB;
        private UnitLink link;
        private bool wasDowned;
        private (bool Grounded, bool Crouched, float Pitch)? remotePose;
        private bool aliveReloading;
        private float aliveReloadProgress;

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

        /// <summary>상체 재장전 층의 이름.</summary>
        public string ReloadLayer => reloadLayer;

        /// <summary>손에 든 3인칭 무기의 탄창 렌더러.</summary>
        public Renderer WeaponMagazine => weaponMagazine;

        /// <summary>버린 탄창 프리팹.</summary>
        public DroppedMagazine DroppedMagazinePrefab => droppedMagazine;

        /// <summary>1인칭 무기의 탄창 렌더러.</summary>
        public Renderer FirstPersonMagazine => firstPersonMagazine;

        /// <summary>이 몸이 띄워 아직 남아 있는 탄창 수. 확인용.</summary>
        public int DroppedMagazineCount
        {
            get
            {
                dropped.RemoveAll(m => m == null);
                return dropped.Count;
            }
        }

        /// <summary>
        /// 다른 PC가 옮기는 캐릭터의 땅에 닿음과 앉음(#195), 보는 위아래 각도(#300)를 넣는다. 위치 동기화가 받을 때마다 부른다.
        /// 한 번이라도 부르면 이 PC의 UnitMotorDriver 대신 받은 값으로 공중과 앉은 동작을 정한다.
        /// </summary>
        /// <param name="pitch">그 PC의 PlayerLook.Pitch, 도(아래가 양수). 받은 그대로 보이므로 위치처럼 사이를 채운 값을 매 프레임 넣는다.</param>
        public void SetRemotePose(bool grounded, bool crouched, float pitch)
        {
            remotePose = (grounded, crouched, float.IsNaN(pitch) ? 0f : Mathf.Clamp(pitch, -90f, 90f));
        }

        /// <summary>이 캐릭터가 보는 위아래 각도, 도(아래가 양수). 내 캐릭터는 PlayerLook, 남의 캐릭터는 SetRemotePose로 받은 값이다(받기 전에는 0).</summary>
        public float LookPitch
        {
            get
            {
                if (locality != null && locality.IsLocalPlayer)
                {
                    return look != null ? look.Pitch : 0f;
                }

                return remotePose.HasValue ? remotePose.Value.Pitch : 0f;
            }
        }

        /// <summary>상체 조준 보정의 수치.</summary>
        internal UpperBodyAimSettings AimSettings => aim;

        /// <summary>마지막으로 튼 호령 동작이 끊기지 않고 이어지고 있는지(CharacterAnimationState.HornCallGesturePlaying).</summary>
        public bool IsHornCallGesturePlaying => State.HornCallGesturePlaying;

        private void Awake()
        {
            weapon = GetComponent<PlayerWeapon>();
            kitDriver = GetComponent<EmberKitDriver>();
            motor = GetComponent<UnitMotorDriver>();
            locality = GetComponent<PlayerLocality>();
            look = GetComponent<PlayerLook>();
            link = GetComponent<UnitLink>();
            if (animator != null)
            {
                animator.applyRootMotion = false;
            }

            if (HasGraphics())
            {
                // 플레이 중인 캐릭터를 복제하면 이미 붙어 있다.
                if (!TryGetComponent<UpperBodyAim>(out var upperBody))
                {
                    upperBody = gameObject.AddComponent<UpperBodyAim>();
                }

                upperBody.Initialize(this);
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
            wasDowned = false;
            aliveReloading = false;
            aliveReloadProgress = 0f;
        }

        private void OnDisable()
        {
            // 꺼진 동안 숨긴 탄창이 남지 않게 한다.
            if (weaponMagazine != null)
            {
                weaponMagazine.enabled = true;
            }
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
            // 쓰러진 동안은 재장전 표시를 쓰러지기 직전 값으로 멈추고, 되살아난 Tick은 기준만 잡는다.
            var downed = link != null && link.View != null && link.View.State == Game.Core.UnitLifeState.Downed;
            var reloading = view != null && view.IsReloading;
            var reloadProgress = view != null ? view.ReloadProgress : 0f;
            var revived = wasDowned && !downed;
            wasDowned = downed;
            if (downed)
            {
                reloading = aliveReloading;
                reloadProgress = aliveReloadProgress;
            }
            else
            {
                aliveReloading = reloading;
                aliveReloadProgress = reloadProgress;
            }

            var input = new CharacterAnimationInput
            {
                Velocity = velocity,
                Forward = transform.forward,
                Charging = kit != null && kit.IsCharging,
                ShotCount = view != null ? view.ShotCount : 0,
                ShotSourceChanged = !ReferenceEquals(view, seenWeapon) || revived,
                HornCallActive = kit != null && (kit.IsHornCallCasting || kit.IsHornCallActive),
                HornCallCasting = kit != null && kit.IsHornCallCasting,
                KitSourceChanged = !ReferenceEquals(kit, seenKit),
                Airborne = remotePose.HasValue ? !remotePose.Value.Grounded : activeMotor != null && !activeMotor.IsGrounded,
                VerticalSpeed = verticalSpeed,
                Crouched = remotePose.HasValue ? remotePose.Value.Crouched : activeMotor != null && activeMotor.IsCrouched,
                Reloading = reloading,
                ReloadProgress = reloadProgress,
            };
            seenWeapon = view;
            seenKit = kit;
            lastVelocity = velocity;
            State.Step(dt, input);
            Apply();
            ApplyMagazine();
        }

        private void ApplyMagazine()
        {
            if (weaponMagazine == null)
            {
                return;
            }

            if (droppedMagazine != null && HasGraphics())
            {
                // 1인칭 탄창은 1인칭 클립에서 왼손이 화면 밖에 있는 순간에, 3인칭 탄창은 전신 동작에서 버리는 순간에 떨어진다.
                var source = DropSource();
                if (source == firstPersonMagazine ? State.FirstPersonMagazineDropped : State.MagazineDropped)
                {
                    SpawnDroppedMagazine(source);
                }
            }

            weaponMagazine.enabled = !State.MagazineHidden;
        }

        // 화면에 보이는 무기의 탄창: 내 캐릭터이고 1인칭 무기가 보이면 그 탄창, 아니면 3인칭 몸의 탄창.
        private Renderer DropSource()
        {
            if (locality != null && locality.IsLocalPlayer && firstPersonMagazine != null &&
                firstPersonMagazine.enabled && firstPersonMagazine.gameObject.activeInHierarchy)
            {
                return firstPersonMagazine;
            }

            return weaponMagazine;
        }

        private void SpawnDroppedMagazine(Renderer source)
        {
            dropped.RemoveAll(m => m == null);
            while (dropped.Count >= maxDroppedMagazines)
            {
                var oldest = dropped[0];
                dropped.RemoveAt(0);
                if (Application.isPlaying)
                {
                    Destroy(oldest.gameObject);
                }
                else
                {
                    DestroyImmediate(oldest.gameObject);
                }
            }

            // 무기의 탄창과 같은 자리·방향·크기·모양에서 떨어진다. 몸의 이동 속도를 이어받아 달리며 버려도 손 아래에서 떨어진다.
            var from = source.transform;
            var instance = Instantiate(droppedMagazine, from.position, from.rotation);
            instance.transform.localScale = from.lossyScale;
            if (source.TryGetComponent<MeshFilter>(out var sourceMesh) && sourceMesh.sharedMesh != null &&
                instance.TryGetComponent<MeshFilter>(out var mesh))
            {
                // 1인칭 모델은 3인칭 무기와 다른 메시·단위라 모양을 옮기고 콜라이더를 그 경계에 맞춘다.
                mesh.sharedMesh = sourceMesh.sharedMesh;
                if (instance.TryGetComponent<MeshRenderer>(out var renderer))
                {
                    renderer.sharedMaterials = source.sharedMaterials;
                }

                if (instance.TryGetComponent<BoxCollider>(out var box))
                {
                    box.center = sourceMesh.sharedMesh.bounds.center;
                    box.size = sourceMesh.sharedMesh.bounds.size;
                }
            }
            var body = instance.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.linearVelocity = lastVelocity;
            }

            dropped.Add(instance);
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
                gestureLayerIndex = animator.GetLayerIndex(gestureLayer);
                reloadLayerIndex = animator.GetLayerIndex(reloadLayer);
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

            if (reloadLayerIndex >= 0)
            {
                animator.SetLayerWeight(reloadLayerIndex, State.ReloadWeight);
                animator.SetFloat(ReloadTimeId, State.ReloadTime);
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
