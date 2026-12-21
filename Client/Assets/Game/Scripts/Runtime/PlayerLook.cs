using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Runtime
{
    /// <summary>
    /// 1인칭 마우스 시점과 커서 잠금. 좌우(yaw)는 이 오브젝트(플레이어 몸)를, 상하(pitch)는 카메라 쪽 자식을 돌린다.
    /// 켜질 때 커서를 잠그고, Esc로 풀고, 풀린 상태에서 게임 화면을 클릭하면 다시 잠근다. 풀린 동안은 시점이 돌지 않는다.
    /// 이동 입력과 무기보다 먼저 돌아, 같은 프레임의 이동 방향과 조준에 이번 프레임 시점이 쓰인다.
    /// 눈높이: 같은 오브젝트의 UnitMotorDriver가 앉아 있으면 cameraPivot의 높이를 앉은 눈높이로, 아니면 서 있는 눈높이(처음 위치)로
    /// eyeHeightSpeed로 옮긴다. 이동이 끝난 뒤(LateUpdate) 그 프레임의 자세를 보고 옮긴다. 커서가 풀려 있어도 옮긴다.
    /// 시점 고정: 바깥(스킬 등)이 HoldLook을 부른 프레임에는 시점 입력을 버리고 넘겨받은 방향으로 돌린다. 요청은 한 프레임만 살아
    /// 있어, 매 프레임 다시 부르지 않으면 다음 프레임에 바로 풀린다(풀어 주는 호출이 따로 없다). 고정은 커서가 풀려 있어도 따른다.
    /// 고정된 프레임에 버린 시점 입력은 TakeHeldLook으로 한 번 꺼내 쓸 수 있다(쓰러진 동안의 궤도 카메라, #268).
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public sealed class PlayerLook : MonoBehaviour
    {
        [Tooltip("PlayerControls의 Player/Look (마우스 이동량).")]
        [SerializeField] private InputActionReference look;

        [Tooltip("상하로 돌릴 카메라(또는 카메라의 부모). 몸의 자식이어야 한다.")]
        [SerializeField] private Transform cameraPivot;

        [Tooltip("마우스 이동량 1당 회전 각도, 도. 임시 값.")]
        [SerializeField, Min(0f)] private float sensitivity = 0.1f;

        [Tooltip("위아래로 볼 수 있는 최대 각도, 도.")]
        [SerializeField, Range(0f, 89f)] private float pitchLimit = 85f;

        [Tooltip("앉았을 때 cameraPivot의 높이(몸 기준, m). 서 있는 눈높이는 cameraPivot의 처음 높이다. " +
            "엠버 프리팹은 기획서 캐릭터 크기 표대로 서서 1.65, 앉아서 1.18이다(#235).")]
        [SerializeField, Min(0f)] private float crouchEyeHeight = 1.0f;

        [Tooltip("앉고 설 때 눈높이가 움직이는 빠르기(m/s). 0이면 바로 바뀐다. 임시 값(#98): 0.6m를 0.1초에.")]
        [SerializeField, Min(0f)] private float eyeHeightSpeed = 6f;

        private InputAction lookAction;
        private float pitch;
        private UnitMotorDriver motor;
        private bool standingEyeCaptured;
        private float standingEyeHeight;

        // 시점 고정 요청(HoldLook). holdRequested는 Step이 한 번 쓰고 지운다.
        private bool holdRequested;
        private Vector3 holdDirection;
        private float holdTurnTime;
        private bool holdLevelPitch;
        private float holdTurnRemaining;
        private Vector2 heldLookDegrees;

        /// <summary>
        /// 커서가 잠겨 있는지(게임 조작 중인지). 무기는 이게 false인 동안 쏘지 않는다.
        /// 다시 잠그는 클릭은 버튼을 뗄 때 처리한다. 그래도 잠금이 바깥(에디터 등)에서 바뀔 수 있어 무기도 따로 막는다.
        /// </summary>
        public bool IsCursorLocked => Cursor.lockState == CursorLockMode.Locked;

        public float Pitch => pitch;

        /// <summary>마지막으로 시점을 돌릴 때 고정돼 있었는지(시점 입력을 버렸는지).</summary>
        public bool IsLookHeld { get; private set; }

        /// <summary>
        /// 마지막으로 시점을 돌릴 때 고정돼 있어 버린 시점 입력(도, x 좌우 y 위아래, 민감도를 곱한 값. 평소 시점과 같은 방향:
        /// x가 양수면 오른쪽, y가 양수면 위를 보는 쪽)을 꺼내고 지운다. 고정되지 않았거나 이미 꺼냈으면 0이다.
        /// 그 프레임의 입력만 담는다(앞서 고정된 프레임의 입력은 쌓이지 않는다).
        /// </summary>
        public Vector2 TakeHeldLook()
        {
            var taken = heldLookDegrees;
            heldLookDegrees = Vector2.zero;
            return taken;
        }

        /// <summary>
        /// 다음에 시점을 돌릴 때(이번 프레임의 Update) 시점 입력을 버리고 worldDirection의 수평 방향을 보게 돌린다.
        /// 고정을 이어 가려면 매 프레임, 이 컴포넌트의 Update보다 먼저(실행 순서 -20보다 앞) 부른다. 부르지 않은 프레임부터 풀리고,
        /// 풀린 뒤 시점은 그때 방향에서 이어진다(버린 입력은 나중에 반영되지 않는다).
        /// </summary>
        /// <param name="worldDirection">볼 방향. Y는 버린다. 수평 길이가 0이면 좌우는 돌리지 않고 입력만 버린다.</param>
        /// <param name="turnTime">고정이 시작된 때부터 그 방향에 닿기까지 걸리는 시간, 초. 0 이하면 바로 돌린다.</param>
        /// <param name="levelPitch">true면 위아래도 수평(0도)으로 돌린다. false면 위아래는 그대로 둔다.</param>
        public void HoldLook(Vector3 worldDirection, float turnTime, bool levelPitch)
        {
            holdRequested = true;
            holdDirection = worldDirection;
            holdTurnTime = turnTime;
            holdLevelPitch = levelPitch;
        }

        private void Awake()
        {
            motor = GetComponent<UnitMotorDriver>();
            CaptureStandingEye();
        }

        private void OnEnable()
        {
            lookAction = look.ActionOrNull();
            lookAction?.Enable();
            LockCursor(true);
        }

        private void OnDisable()
        {
            lookAction?.Disable();
            LockCursor(false);
            // 꺼져 있는 동안의 요청이 다시 켜진 첫 프레임에 남지 않게 한다.
            holdRequested = false;
            IsLookHeld = false;
            heldLookDegrees = Vector2.zero;
        }

        private void Update()
        {
            UpdateCursorLock();
            var delta = IsCursorLocked && lookAction != null
                ? lookAction.ReadValue<Vector2>() * sensitivity
                : Vector2.zero;
            Step(delta, Time.deltaTime);
        }

        /// <summary>
        /// 시점을 한 프레임 돌린다. Update가 부른다. 테스트에서 직접 부를 수 있게 internal로 둔다.
        /// 고정 요청(HoldLook)이 있으면 lookDegrees를 버리고(TakeHeldLook으로 꺼낼 수 있게 남긴다) 요청한 방향으로 돌린다. 요청은 여기서 지운다.
        /// </summary>
        /// <param name="lookDegrees">이번 프레임의 시점 입력, 도(x 좌우, y 위아래. 민감도를 곱한 값).</param>
        internal void Step(Vector2 lookDegrees, float dt)
        {
            var held = holdRequested;
            holdRequested = false;
            if (held)
            {
                if (!IsLookHeld)
                {
                    holdTurnRemaining = Mathf.Max(0f, holdTurnTime);
                }

                var flat = Vector3.ProjectOnPlane(holdDirection, Vector3.up);
                if (flat.sqrMagnitude > 1e-6f)
                {
                    var yaw = transform.eulerAngles.y;
                    var targetYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                    var turn = Mathf.DeltaAngle(yaw, TurnToward(yaw, targetYaw, holdTurnRemaining, dt));
                    transform.Rotate(0f, turn, 0f, Space.Self);
                }

                if (holdLevelPitch)
                {
                    pitch = TurnToward(pitch, 0f, holdTurnRemaining, dt);
                }

                holdTurnRemaining = Mathf.Max(0f, holdTurnRemaining - Mathf.Max(0f, dt));
            }
            else
            {
                transform.Rotate(0f, lookDegrees.x, 0f, Space.Self);
                pitch = Mathf.Clamp(pitch - lookDegrees.y, -pitchLimit, pitchLimit);
            }

            IsLookHeld = held;
            heldLookDegrees = held ? lookDegrees : Vector2.zero;
            if (cameraPivot != null)
            {
                cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }
        }

        /// <summary>
        /// current에서 target으로, remaining초 뒤에 닿도록 dt초만큼 돌린 각도(도). 가까운 쪽으로 돈다.
        /// 남은 시간이 dt 이하면 target. 일정한 빠르기라 프레임 길이와 상관없이 remaining초에 닿는다.
        /// </summary>
        internal static float TurnToward(float current, float target, float remaining, float dt)
        {
            if (!(remaining > dt))
            {
                return target;
            }

            return dt > 0f ? current + Mathf.DeltaAngle(current, target) * (dt / remaining) : current;
        }

        private void LateUpdate()
        {
            UpdateEyeHeight(Time.deltaTime);
        }

        /// <summary>눈높이를 지금 자세 쪽으로 dt만큼 옮긴다. LateUpdate가 부른다. 테스트에서 직접 부를 수 있게 internal로 둔다.</summary>
        internal void UpdateEyeHeight(float dt)
        {
            // Awake가 돌지 않은 경우(에디트 모드 테스트)에도 쓸 수 있게 한다.
            if (motor == null)
            {
                motor = GetComponent<UnitMotorDriver>();
            }

            CaptureStandingEye();
            if (motor == null || cameraPivot == null)
            {
                return;
            }

            var target = motor.IsCrouched ? crouchEyeHeight : standingEyeHeight;
            var position = cameraPivot.localPosition;
            position.y = eyeHeightSpeed > 0f
                ? Mathf.MoveTowards(position.y, target, eyeHeightSpeed * Mathf.Max(0f, dt))
                : target;
            cameraPivot.localPosition = position;
        }

        private void CaptureStandingEye()
        {
            if (standingEyeCaptured || cameraPivot == null)
            {
                return;
            }

            standingEyeCaptured = true;
            standingEyeHeight = cameraPivot.localPosition.y;
        }

        // 커서 잠금은 게임 조작이 아니라 창 조작이라 액션 에셋을 거치지 않고 장치를 직접 읽는다.
        private void UpdateCursorLock()
        {
            if (IsCursorLocked)
            {
                var keyboard = Keyboard.current;
                if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                {
                    LockCursor(false);
                }

                return;
            }

            // 누를 때가 아니라 뗄 때 잠근다. 누르는 동안은 잠기지 않았으므로 무기가 쏘지 않는다.
            // 화면(결과 화면 등)이 커서를 쓰는 중이면(CursorClaims) 다시 잠그지 않는다. 되돌리는 일은 그 화면이 한다.
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasReleasedThisFrame && !CursorClaims.IsClaimed)
            {
                LockCursor(true);
            }
        }

        private static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
