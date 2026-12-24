using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Runtime.Dev
{
    /// <summary>
    /// 개발용 3인칭 보기(#219). 내 몸(애니메이션 모델)은 내 1인칭 카메라에 그리지 않으므로, 몸의 동작을 보려면 이걸 켠다.
    /// toggleAction(기본 F8)을 누르면 플레이어 뒤에서 몸을 보는 카메라로 바꾸고, 다시 누르면 1인칭으로 돌아온다.
    /// orbitAction(기본 F7)을 누를 때마다 카메라가 몸 둘레를 45도씩 돈다(0도는 등 뒤, 90도는 오른쪽 옆). 카메라는 몸이 보는 방향을 따라 돈다.
    /// 화면 바꾸기는 같은 오브젝트의 ThirdPersonViewRig가 한다(#246): 켜 있는 동안 매 프레임(LateUpdate) 카메라 자리를 요청한다.
    /// 우선순위가 줌아웃 3인칭(ThirdPersonZoomView, 돌진 중 등)보다 높아, 그동안 켜도 이 카메라로 보고, 끄면 그 프레임부터 줌아웃 쪽이 화면을 쓴다.
    /// 1인칭 카메라는 끄기만 한다(조준은 그 카메라의 위치·방향으로 그대로 한다). 그 아래의 1인칭 무기 모델은 그리지 않는다.
    /// 에디터와 개발 빌드에서만 동작한다. 그 밖의 빌드에서는 시작할 때 꺼진다(RoundSkipInput과 같다).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DevThirdPersonView : MonoBehaviour
    {
        /// <summary>ThirdPersonViewRig.Request의 우선순위. 돌진 중 3인칭보다 높다.</summary>
        public const int Priority = 100;

        [Tooltip("화면을 바꾸는 곳. 비우면 같은 오브젝트에서 찾는다.")]
        [SerializeField] private ThirdPersonViewRig rig;

        [Tooltip("3인칭으로 바꾸고 되돌리는 개발용 키.")]
        [SerializeField] private InputAction toggleAction = new InputAction("ThirdPersonView", InputActionType.Button, "<Keyboard>/f8");

        [Tooltip("카메라를 몸 둘레로 45도 돌리는 개발용 키.")]
        [SerializeField] private InputAction orbitAction = new InputAction("ThirdPersonOrbit", InputActionType.Button, "<Keyboard>/f7");

        [Tooltip("몸에서 카메라까지의 수평 거리, m.")]
        [SerializeField, Min(0.5f)] private float distance = 4f;

        [Tooltip("카메라 높이(발 기준), m.")]
        [SerializeField] private float height = 1.6f;

        [Tooltip("카메라가 바라보는 높이(발 기준), m.")]
        [SerializeField] private float lookHeight = 1.1f;

        /// <summary>3인칭으로 보고 있는지.</summary>
        public bool IsActive { get; private set; }

        /// <summary>등 뒤에서 몸 둘레로 돈 각도, 도(오른쪽 옆이 90).</summary>
        public float OrbitDegrees { get; set; }

        public InputAction ToggleAction => toggleAction;

        public InputAction OrbitAction => orbitAction;

        private void Awake()
        {
            if (!Debug.isDebugBuild)
            {
                enabled = false;
            }
        }

        private void OnEnable()
        {
            if (Debug.isDebugBuild)
            {
                toggleAction?.Enable();
                orbitAction?.Enable();
            }
        }

        private void OnDisable()
        {
            toggleAction?.Disable();
            orbitAction?.Disable();
            SetActive(false);
        }

        private void Update()
        {
            if (toggleAction != null && toggleAction.WasPressedThisFrame())
            {
                SetActive(!IsActive);
            }

            if (IsActive && orbitAction != null && orbitAction.WasPressedThisFrame())
            {
                OrbitDegrees = Mathf.Repeat(OrbitDegrees + 45f, 360f);
            }
        }

        private void LateUpdate()
        {
            if (!IsActive)
            {
                return;
            }

            if (rig == null)
            {
                rig = GetComponent<ThirdPersonViewRig>();
                if (rig == null)
                {
                    return;
                }
            }

            var feet = transform.position;
            var direction = Quaternion.Euler(0f, transform.eulerAngles.y + OrbitDegrees, 0f) * Vector3.back;
            var target = feet + Vector3.up * lookHeight;
            var position = feet + direction * distance + Vector3.up * height;
            rig.Request(position, Quaternion.LookRotation(target - position, Vector3.up), Priority);
        }

        /// <summary>3인칭 보기를 켜거나 끈다. 개발 빌드가 아니면 켜지 않는다. 화면은 이번 프레임의 LateUpdate에서 바뀐다.</summary>
        public void SetActive(bool active)
        {
            if (active && !Debug.isDebugBuild)
            {
                return;
            }

            IsActive = active;
        }
    }
}
