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

        [Tooltip("앉았을 때 cameraPivot의 높이(몸 기준, m). 임시 값(#98). 서 있는 눈높이는 cameraPivot의 처음 높이(1.6)다.")]
        [SerializeField, Min(0f)] private float crouchEyeHeight = 1.0f;

        [Tooltip("앉고 설 때 눈높이가 움직이는 빠르기(m/s). 0이면 바로 바뀐다. 임시 값(#98): 0.6m를 0.1초에.")]
        [SerializeField, Min(0f)] private float eyeHeightSpeed = 6f;

        private InputAction lookAction;
        private float pitch;
        private UnitMotorDriver motor;
        private bool standingEyeCaptured;
        private float standingEyeHeight;

        /// <summary>
        /// 커서가 잠겨 있는지(게임 조작 중인지). 무기는 이게 false인 동안 쏘지 않는다.
        /// 다시 잠그는 클릭은 버튼을 뗄 때 처리한다. 그래도 잠금이 바깥(에디터 등)에서 바뀔 수 있어 무기도 따로 막는다.
        /// </summary>
        public bool IsCursorLocked => Cursor.lockState == CursorLockMode.Locked;

        public float Pitch => pitch;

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
        }

        private void Update()
        {
            UpdateCursorLock();
            if (!IsCursorLocked || lookAction == null)
            {
                return;
            }

            var delta = lookAction.ReadValue<Vector2>() * sensitivity;
            transform.Rotate(0f, delta.x, 0f, Space.Self);

            pitch = Mathf.Clamp(pitch - delta.y, -pitchLimit, pitchLimit);
            if (cameraPivot != null)
            {
                cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }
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
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasReleasedThisFrame)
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
