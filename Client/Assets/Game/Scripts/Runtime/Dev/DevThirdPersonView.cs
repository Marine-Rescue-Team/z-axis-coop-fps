using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Runtime.Dev
{
    /// <summary>
    /// 개발용 3인칭 보기(#219). 내 몸(애니메이션 모델)은 내 1인칭 카메라에 그리지 않으므로, 몸의 동작을 보려면 이걸 켠다.
    /// toggleAction(기본 F8)을 누르면 플레이어 뒤에서 몸을 보는 개발용 카메라로 바꾸고, 다시 누르면 1인칭으로 돌아온다.
    /// orbitAction(기본 F7)을 누를 때마다 카메라가 몸 둘레를 45도씩 돈다(0도는 등 뒤, 90도는 오른쪽 옆). 카메라는 몸이 보는 방향을 따라 돈다.
    /// 켜 있는 동안 1인칭 카메라는 끄고(조준은 그 카메라의 위치·방향으로 그대로 한다), 그 아래의 1인칭 무기 모델은 그리지 않는다.
    /// 에디터와 개발 빌드에서만 동작한다. 그 밖의 빌드에서는 시작할 때 꺼진다(RoundSkipInput과 같다).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DevThirdPersonView : MonoBehaviour
    {
        [Tooltip("1인칭 카메라. 켜 있는 동안 끈다.")]
        [SerializeField] private Camera firstPersonCamera;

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

        private Camera viewCamera;
        private Renderer[] hiddenRenderers;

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

        private void OnDestroy()
        {
            if (viewCamera != null)
            {
                Destroy(viewCamera.gameObject);
            }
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
            if (!IsActive || viewCamera == null)
            {
                return;
            }

            var feet = transform.position;
            var direction = Quaternion.Euler(0f, transform.eulerAngles.y + OrbitDegrees, 0f) * Vector3.back;
            var target = feet + Vector3.up * lookHeight;
            viewCamera.transform.position = feet + direction * distance + Vector3.up * height;
            viewCamera.transform.rotation = Quaternion.LookRotation(target - viewCamera.transform.position, Vector3.up);
        }

        /// <summary>3인칭 보기를 켜거나 끈다. 개발 빌드가 아니면 켜지 않는다.</summary>
        public void SetActive(bool active)
        {
            if (active && !Debug.isDebugBuild)
            {
                return;
            }

            if (active == IsActive)
            {
                return;
            }

            IsActive = active;
            if (active)
            {
                if (viewCamera == null)
                {
                    var cameraObject = new GameObject("DevThirdPersonCamera");
                    viewCamera = cameraObject.AddComponent<Camera>();
                    if (firstPersonCamera != null)
                    {
                        viewCamera.CopyFrom(firstPersonCamera);
                    }

                    viewCamera.cullingMask = ~0;
                    cameraObject.tag = "MainCamera";
                }

                viewCamera.gameObject.SetActive(true);
                if (firstPersonCamera != null)
                {
                    hiddenRenderers = firstPersonCamera.GetComponentsInChildren<Renderer>();
                    foreach (var hidden in hiddenRenderers)
                    {
                        hidden.enabled = false;
                    }

                    firstPersonCamera.enabled = false;
                }

                LateUpdate();
                return;
            }

            if (viewCamera != null)
            {
                viewCamera.gameObject.SetActive(false);
            }

            if (hiddenRenderers != null)
            {
                foreach (var hidden in hiddenRenderers)
                {
                    if (hidden != null)
                    {
                        hidden.enabled = true;
                    }
                }

                hiddenRenderers = null;
            }

            if (firstPersonCamera != null)
            {
                firstPersonCamera.enabled = true;
            }
        }
    }
}
