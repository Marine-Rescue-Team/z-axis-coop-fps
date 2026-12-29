using Game.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Runtime
{
    /// <summary>
    /// 플레이어의 Move·Jump·Crouch 입력을 이동 의도로 바꿔 UnitMotorDriver에 넘긴다. 이동 방향은 몸이 보는 방향(yaw) 기준이다.
    /// 연결된 유닛이 없거나 살아 있지 않거나(쓰러짐) 기절했으면 멈춤 의도를 넘긴다.
    /// 점프는 이번 프레임에 눌렀는지로 읽는다. 드라이버(실행 순서 0)보다 먼저 돌아서 같은 프레임 스텝에 반영되고,
    /// 다음 프레임에는 다시 false가 되므로 한 번 누르면 한 번만 뛴다.
    /// 앉기는 누르고 있는 동안 앉고 싶음으로 넘긴다(토글이 아니다). 쓰러졌거나 이 컴포넌트가 꺼지면 앉고 싶음도 없어져,
    /// 머리 위가 비면 일어선다.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    [RequireComponent(typeof(UnitMotorDriver), typeof(UnitLink))]
    public sealed class PlayerMoveInput : MonoBehaviour
    {
        [Tooltip("PlayerControls의 Player/Move (Vector2).")]
        [SerializeField] private InputActionReference move;

        [Tooltip("PlayerControls의 Player/Jump (버튼).")]
        [SerializeField] private InputActionReference jump;

        [Tooltip("PlayerControls의 Player/Crouch (버튼, 누르고 있는 동안 앉는다).")]
        [SerializeField] private InputActionReference crouch;

        private UnitMotorDriver driver;
        private UnitLink link;
        private InputAction moveAction;
        private InputAction jumpAction;
        private InputAction crouchAction;

        private void Awake()
        {
            driver = GetComponent<UnitMotorDriver>();
            link = GetComponent<UnitLink>();
        }

        private void OnEnable()
        {
            moveAction = move.ActionOrNull();
            jumpAction = jump.ActionOrNull();
            crouchAction = crouch.ActionOrNull();
            moveAction?.Enable();
            jumpAction?.Enable();
            crouchAction?.Enable();
        }

        private void OnDisable()
        {
            moveAction?.Disable();
            jumpAction?.Disable();
            crouchAction?.Disable();
            if (driver != null)
            {
                driver.SetIntent(MoveIntent.None);
            }
        }

        private void Update()
        {
            var unit = link.Unit;
            if (unit == null || unit.State != UnitLifeState.Alive || unit.IsRemoved || unit.IsStunned)
            {
                driver.SetIntent(MoveIntent.None);
                return;
            }

            var input = moveAction != null ? moveAction.ReadValue<Vector2>() : Vector2.zero;

            // 몸의 앞·오른쪽을 수평으로 눌러 펴서 쓴다. 몸은 yaw만 돌지만 혹시 기울어도 이동이 위아래로 새지 않게 한다.
            var forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            var right = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
            var direction = Vector3.ClampMagnitude(forward * input.y + right * input.x, 1f);

            var jumpPressed = jumpAction != null && jumpAction.WasPressedThisFrame();
            var crouchHeld = crouchAction != null && crouchAction.IsPressed();
            driver.SetIntent(new MoveIntent(direction.ToNumerics(), jumpPressed, crouchHeld));
        }
    }
}
