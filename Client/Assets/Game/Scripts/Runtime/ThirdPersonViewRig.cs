using System.Collections.Generic;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 내 화면을 1인칭과 3인칭(내 몸이 보이는 카메라) 사이에서 바로 바꾸는 곳(#246). 줌아웃 3인칭(ThirdPersonZoomView)과
    /// 개발용 3인칭(DevThirdPersonView)이 함께 쓴다.
    /// <para>
    /// 요청 방식: 3인칭으로 보고 싶은 쪽이 매 프레임 이 컴포넌트의 LateUpdate보다 먼저 Request(카메라 자리, 방향)를 부른다.
    /// 이 컴포넌트는 모든 LateUpdate의 맨 끝(실행 순서 1000)에 그 프레임의 요청을 화면에 옮기고 요청을 지운다.
    /// 요청이 없는 프레임은 1인칭이다. 그래서 요청하던 쪽이 어떻게 멈추든(꺼짐, 파괴, 돌진이 끝남) 다음 프레임에 1인칭으로 돌아오고,
    /// 되돌리는 호출이 따로 없다(PlayerLook.HoldLook과 같은 방식). 한 프레임에 여러 요청이 오면 priority가 큰 쪽을 쓴다(같으면 나중 것).
    /// </para>
    /// <para>
    /// 바꾸는 일: 3인칭인 동안 1인칭 카메라(firstPersonCamera)를 끄고 그 아래 렌더러(1인칭 팔·무기, 총구 불꽃·폭주 덮개 같은
    /// 1인칭 무기에 붙는 표시)를 Renderer.forceRenderingOff로 그리지 않으며, 3인칭 카메라를 켜 요청한 자리에 둔다.
    /// 3인칭 카메라는 1인칭 카메라 설정을 복사하고 모든 층을 그린다(1인칭 카메라는 내 몸 층 LocalBody를 그리지 않는다).
    /// 카메라와 렌더러를 같은 LateUpdate에서 함께 바꾸므로 그 프레임 그리기에는 둘 중 하나만 나온다(둘 다 보이거나 둘 다 없는 프레임이 없다).
    /// 1인칭 카메라는 끄기만 하고 옮기지 않는다. 조준(PlayerWeapon)과 돌진 방향(PlayerSkillInput)은 그 카메라의 자리·방향을 그대로 쓴다.
    /// renderer.enabled는 건드리지 않아, 표시 코드가 켜고 끄는 것과 섞이지 않는다. 3인칭인 동안 새로 생긴 1인칭 표시도 매 프레임 찾아 숨긴다.
    /// 요청에 keepVisible을 넘기면 그 1인칭 렌더러는 숨기지 않는다(줌아웃이 1인칭 팔·무기를 직접 서서히 감출 때).
    /// </para>
    /// 꺼지거나 파괴되면 1인칭으로 돌린다.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    public sealed class ThirdPersonViewRig : MonoBehaviour
    {
        [Tooltip("1인칭 카메라. 3인칭인 동안 끄고, 그 아래 렌더러를 그리지 않는다.")]
        [SerializeField] private Camera firstPersonCamera;

        private readonly List<Renderer> hiddenRenderers = new List<Renderer>();
        private readonly List<Renderer> scan = new List<Renderer>();
        private Camera viewCamera;
        private bool firstPersonCameraOff;
        private bool requested;
        private int requestPriority;
        private Vector3 requestPosition;
        private Quaternion requestRotation = Quaternion.identity;
        private ICollection<Renderer> requestKeepVisible;

        /// <summary>1인칭 카메라.</summary>
        public Camera FirstPersonCamera => firstPersonCamera;

        /// <summary>3인칭 카메라. 처음 3인칭이 되기 전에는 null.</summary>
        public Camera ViewCamera => viewCamera;

        /// <summary>마지막으로 화면에 옮긴 것이 3인칭이었는지.</summary>
        public bool IsThirdPerson { get; private set; }

        /// <summary>
        /// 이번 프레임을 3인칭 카메라로 그리게 요청한다. 이 컴포넌트의 LateUpdate보다 먼저(같은 프레임) 불러야 한다.
        /// </summary>
        /// <param name="position">3인칭 카메라 자리(월드).</param>
        /// <param name="rotation">3인칭 카메라 방향(월드).</param>
        /// <param name="priority">한 프레임에 요청이 여럿이면 큰 쪽을 쓴다.</param>
        /// <param name="keepVisible">숨기지 않고 둘 1인칭 렌더러(요청한 쪽이 이 호출 뒤에 직접 보이고 감춘다). null이면 모두 숨긴다.</param>
        public void Request(Vector3 position, Quaternion rotation, int priority = 0, ICollection<Renderer> keepVisible = null)
        {
            if (requested && priority < requestPriority)
            {
                return;
            }

            requested = true;
            requestPriority = priority;
            requestPosition = position;
            requestRotation = rotation;
            requestKeepVisible = keepVisible;
            // 남겨 둘 렌더러를 이전에 숨겼으면 지금 돌려준다. 요청한 쪽이 이어서 직접 보이고 감추므로(Apply보다 먼저),
            // Apply에서 돌려주면 그 프레임에 요청한 쪽이 감춘 것을 덮어쓴다.
            if (keepVisible != null)
            {
                for (var i = hiddenRenderers.Count - 1; i >= 0; i--)
                {
                    var hidden = hiddenRenderers[i];
                    if (hidden != null && keepVisible.Contains(hidden))
                    {
                        hidden.forceRenderingOff = false;
                        hiddenRenderers.RemoveAt(i);
                    }
                }
            }
        }

        /// <summary>이번 프레임에 priority보다 높은 요청이 이미 와 있는지.</summary>
        public bool HasRequestAbove(int priority)
        {
            return requested && requestPriority > priority;
        }

        /// <summary>테스트와 에디터 코드에서 1인칭 카메라를 넣는다.</summary>
        internal void SetFirstPersonCamera(Camera camera)
        {
            firstPersonCamera = camera;
        }

        private void LateUpdate()
        {
            Apply();
        }

        /// <summary>이번 프레임의 요청을 화면에 옮기고 요청을 지운다. LateUpdate가 부른다. 테스트에서 직접 부를 수 있게 internal로 둔다.</summary>
        internal void Apply()
        {
            var show = requested;
            var keep = requestKeepVisible;
            requested = false;
            requestKeepVisible = null;
            if (show)
            {
                ShowThirdPerson(requestPosition, requestRotation, keep);
            }
            else
            {
                ShowFirstPerson();
            }
        }

        private void OnDisable()
        {
            requested = false;
            ShowFirstPerson();
        }

        private void OnDestroy()
        {
            ShowFirstPerson();
            if (viewCamera != null)
            {
                Destroy(viewCamera.gameObject);
            }
        }

        private void ShowThirdPerson(Vector3 position, Quaternion rotation, ICollection<Renderer> keep)
        {
            if (viewCamera == null)
            {
                var cameraObject = new GameObject("ThirdPersonViewCamera");
                viewCamera = cameraObject.AddComponent<Camera>();
                if (firstPersonCamera != null)
                {
                    viewCamera.CopyFrom(firstPersonCamera);
                }

                viewCamera.cullingMask = ~0;
                cameraObject.tag = "MainCamera";
            }

            viewCamera.transform.SetPositionAndRotation(position, rotation);
            if (!viewCamera.gameObject.activeSelf)
            {
                viewCamera.gameObject.SetActive(true);
            }

            viewCamera.enabled = true;
            if (firstPersonCamera != null)
            {
                if (firstPersonCamera.enabled)
                {
                    firstPersonCamera.enabled = false;
                    firstPersonCameraOff = true;
                }

                firstPersonCamera.GetComponentsInChildren(true, scan);
                foreach (var renderer in scan)
                {
                    if (renderer != null && !renderer.forceRenderingOff && (keep == null || !keep.Contains(renderer)))
                    {
                        renderer.forceRenderingOff = true;
                        hiddenRenderers.Add(renderer);
                    }
                }

                scan.Clear();
            }

            IsThirdPerson = true;
        }

        private void ShowFirstPerson()
        {
            foreach (var renderer in hiddenRenderers)
            {
                if (renderer != null)
                {
                    renderer.forceRenderingOff = false;
                }
            }

            hiddenRenderers.Clear();
            // 이 컴포넌트가 끈 경우에만 다시 켠다(다른 곳이 끈 1인칭 카메라를 켜지 않는다).
            if (firstPersonCameraOff && firstPersonCamera != null)
            {
                firstPersonCamera.enabled = true;
            }

            firstPersonCameraOff = false;

            if (viewCamera != null && viewCamera.gameObject.activeSelf)
            {
                viewCamera.gameObject.SetActive(false);
            }

            IsThirdPerson = false;
        }
    }
}
