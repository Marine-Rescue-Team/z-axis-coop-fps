using System;
using System.Collections.Generic;
using Game.Runtime.Feedback;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>ThirdPersonZoomView의 시간, 끝 자리, 섞는 거리. 부르는 쪽이 정해 넘긴다. 임시 값이다.</summary>
    [Serializable]
    public struct ThirdPersonZoomSettings
    {
        [Tooltip("눈에서 끝 자리까지 물러나는 시간, 초. 0이면 바로 끝 자리.")]
        [Min(0f)] public float outTime;

        [Tooltip("요청이 끊긴 뒤 끝 자리에 더 머무는 시간, 초. 그 뒤 돌아오기 시작한다.")]
        [Min(0f)] public float hold;

        [Tooltip("끝 자리에서 눈까지 돌아오는 시간, 초. 0이면 바로 1인칭.")]
        [Min(0f)] public float inTime;

        [Tooltip("끝 자리: 눈에서 뒤로 떨어진 거리, m(눈이 보는 수평 방향 기준).")]
        [Min(0f)] public float back;

        [Tooltip("끝 자리: 눈에서 위로 떨어진 높이, m.")]
        public float up;

        [Tooltip("끝 자리: 눈에서 오른쪽으로 떨어진 거리, m(음수면 왼쪽).")]
        public float right;

        [Tooltip("끝 자리에서 1인칭 시점보다 더 내려다보는 각도, 도. 물러난 거리에 비례해 더한다.")]
        public float tilt;

        [Tooltip("카메라가 벽·지형을 뚫지 않게 살피는 구의 반지름, m. 1인칭 카메라의 가까운 절단면(0.05m)보다 크게 둔다.")]
        [Min(0.01f)] public float collisionRadius;

        [Tooltip("3인칭 몸이 나타나기 시작하는 카메라 거리(눈에서), m. 이보다 가까우면 몸을 그리지 않는다(머리 속이 보이지 않게).")]
        [Min(0f)] public float bodyFadeStart;

        [Tooltip("3인칭 몸이 다 보이는 카메라 거리, m. 벽에 막혀 여기까지 물러날 수 없으면 눈으로 되돌아온다.")]
        [Min(0f)] public float bodyFadeEnd;

        [Tooltip("1인칭 팔·무기가 사라지기 시작하는 카메라 거리, m.")]
        [Min(0f)] public float armsFadeStart;

        [Tooltip("1인칭 팔·무기가 다 사라지는 카메라 거리, m.")]
        [Min(0f)] public float armsFadeEnd;

        /// <summary>엠버 돌진(#246)에서 프레임을 보고 정한 값.</summary>
        public static ThirdPersonZoomSettings Default => new ThirdPersonZoomSettings
        {
            outTime = 0.2f,
            hold = 0.05f,
            inTime = 0.2f,
            back = 2.4f,
            up = 0.6f,
            right = 0f,
            tilt = 8f,
            collisionRadius = 0.15f,
            bodyFadeStart = 0.45f,
            bodyFadeEnd = 1.3f,
            armsFadeStart = 0.1f,
            armsFadeEnd = 0.6f,
        };

        /// <summary>눈에서 끝 자리까지(눈이 보는 수평 방향 기준, x 오른쪽 y 위 z 앞).</summary>
        public Vector3 Offset => new Vector3(right, up, -back);

        /// <summary>카메라 거리 distance일 때 3인칭 몸이 보이는 비율, 0~1.</summary>
        public float BodyFade(float distance)
        {
            return Ramp(bodyFadeStart, bodyFadeEnd, distance);
        }

        /// <summary>카메라 거리 distance일 때 1인칭 팔·무기가 보이는 비율, 0~1.</summary>
        public float ArmsFade(float distance)
        {
            return 1f - Ramp(armsFadeStart, armsFadeEnd, distance);
        }

        // start에서 0, end에서 1(사이는 부드러운 곡선). end가 start 이하면 start에서 바로 바뀐다.
        private static float Ramp(float start, float end, float value)
        {
            if (!(end > start))
            {
                return value >= start ? 1f : 0f;
            }

            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((value - start) / (end - start)));
        }
    }

    /// <summary>
    /// 내 화면을 1인칭 눈에서 3인칭으로 끊김 없이 물러났다가 되돌아오게 한다(줌아웃, #246). 화면 바꾸기는 ThirdPersonViewRig가 한다.
    /// <para>
    /// 새로 쓰는 법: 플레이어의 이 컴포넌트를 잡고, 3인칭으로 보고 싶은 동안 매 프레임 실행 순서 950보다 먼저(보통 LateUpdate)
    /// Request(settings, priority)를 부른다. 요청이 있는 프레임은 끝 자리로 물러나고, 요청이 끊기면 settings.hold 뒤 눈으로 돌아온다.
    /// 되돌리는 호출은 없다(부르는 쪽이 꺼지거나 파괴돼도 돌아온다). settings는 ThirdPersonZoomSettings.Default를 고쳐 쓴다.
    /// 한 프레임에 요청이 여럿이면 priority가 큰 쪽을 쓰고, 그 priority로 rig에 요청한다(개발용 DevThirdPersonView가 더 높다).
    /// 플레이어에 붙는 표시를 이 화면에서 가리려면 그 표시를 띄우는 쪽이 OwnZoomVisibility를 붙인다(몸이 다 보인 뒤에만 그리거나, 내내 그리지 않는다).
    /// </para>
    /// <para>
    /// 진행(Progress) 0~1은 요청 중 outTime에 걸쳐 오르고, 끊기면 hold 동안 머문 뒤 inTime에 걸쳐 내려간다(프레임 길이와 상관없이 같은 시간).
    /// 카메라는 눈에서 끝 자리(settings.Offset, 눈의 수평 방향 기준) 쪽으로 끝 자리 거리 × smoothstep(진행)만큼 떨어지고, 방향은 1인칭 카메라
    /// 방향에서 tilt × (거리 / 끝 자리 거리)만큼 더 내려다본다. 1인칭 카메라를 따르므로 돌아온 프레임의 방향이 그 프레임의 1인칭 시점과 같다.
    /// </para>
    /// <para>
    /// 섞기: 카메라 거리에 따라 3인칭 몸(같은 오브젝트 PlayerLocality.Body 아래의 렌더러: 몸, 손에 든 소총)은
    /// bodyFadeStart~bodyFadeEnd에서 화면 점(디더, RendererDitherFade + Hidden/Game/LitDitherFade)으로 나타나고, 1인칭 팔·무기(1인칭 카메라 아래 URP Lit
    /// 렌더러)는 armsFadeStart~armsFadeEnd에서 같은 방식으로 사라진다. 몸의 그림자도 같은 디더로 몸과 함께 나타난다. 그 밖의 1인칭 렌더러(총구 불꽃 등)는
    /// rig가 숨긴다.
    /// </para>
    /// <para>
    /// 벽·지형: 눈에서 카메라 쪽으로 구를 쓸어 막히면 그 앞까지 당긴다. 내 콜라이더, 트리거, 다른 유닛(CharacterController),
    /// 움직이는 Rigidbody(부서진 조각)는 막지 않는다. 당긴 거리가 bodyFadeEnd보다 짧으면 이번 3인칭을 접고(요청이 다시 시작될 때까지)
    /// 카메라를 그 자리에서 돌아오는 속도(끝 자리 거리 / inTime)로 눈까지 되돌린다. 반쯤 보이는 몸·팔에 머물거나 카메라가 튀지 않는다.
    /// </para>
    /// 1인칭이 되거나, 더 높은 rig 요청이 화면을 쓰거나, 꺼지면 재질·렌더러를 원래대로 돌린다. 디더 재질은 처음 쓸 때 만들고 파괴될 때 지운다.
    /// <para>
    /// 내 캐릭터(PlayerLocality.IsLocalPlayer)에서만 동작한다(프리팹에서는 PlayerLocality의 localOnly라 남의 캐릭터에서는 꺼져 있다).
    /// 켜져 있어도 내 캐릭터가 아니면 요청을 받지 않고 원래대로 둔다. 바꾸는 것은 모두 이 플레이어 오브젝트 아래(내 몸, 내 1인칭 팔, 내게 붙은 표시)뿐이라,
    /// 같은 씬의 다른 엠버의 몸과 표시는 내 줌아웃과 상관없이 그대로 보인다.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(950)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerLocality))]
    public sealed class ThirdPersonZoomView : MonoBehaviour
    {
        private const string LitShader = "Universal Render Pipeline/Lit";

        [Tooltip("화면을 바꾸는 곳. 비우면 같은 오브젝트에서 찾는다.")]
        [SerializeField] private ThirdPersonViewRig rig;

        [Tooltip("카메라를 막는 층.")]
        [SerializeField] private LayerMask obstacleMask = ~0;

        [Tooltip("몸과 팔을 화면 점으로 나타내고 감출 때 쓰는 셰이더(Hidden/Game/LitDitherFade). 빌드에 들어가게 여기서 잇는다.")]
        [SerializeField] private Shader ditherShader;

        private readonly RaycastHit[] hits = new RaycastHit[16];
        private readonly HashSet<Collider> ownColliders = new HashSet<Collider>();
        private readonly HashSet<Renderer> armsRenderers = new HashSet<Renderer>();
        private readonly List<Renderer> hiddenMarked = new List<Renderer>();
        private readonly List<OwnZoomVisibility> markers = new List<OwnZoomVisibility>();
        private readonly List<Renderer> scan = new List<Renderer>();
        private PlayerLocality locality;
        private RendererDitherFade bodyFade;
        private RendererDitherFade armsFade;
        private ThirdPersonZoomSettings settings = ThirdPersonZoomSettings.Default;
        private ThirdPersonZoomSettings requestSettings;
        private int priority;
        private int requestPriority;
        private bool requested;
        private bool wasRequested;
        private float sinceRequest;
        private bool blocked;
        private float distance;
        private bool fading;

        /// <summary>진행, 0~1(0이면 1인칭).</summary>
        public float Progress { get; private set; }

        /// <summary>마지막 Step에서 rig에 3인칭을 요청했는지.</summary>
        public bool IsRequesting { get; private set; }

        /// <summary>마지막 Step의 카메라 거리(벽에 당긴 뒤), m. 요청하지 않았으면 0.</summary>
        public float LastDistance { get; private set; }

        /// <summary>3인칭 몸이 보이는 비율(1이면 원래 상태). 확인용.</summary>
        public float BodyFadeValue => bodyFade != null ? bodyFade.Fade : 1f;

        /// <summary>1인칭 팔·무기가 보이는 비율(1이면 원래 상태). 확인용.</summary>
        public float ArmsFadeValue => armsFade != null ? armsFade.Fade : 1f;

        /// <summary>재질을 바꾸거나 렌더러를 숨겨 두고 있는지. 확인용.</summary>
        public bool IsFading => fading;

        /// <summary>이번 프레임 3인칭으로 물러나 있고 싶다고 요청한다. 실행 순서 950보다 먼저 매 프레임 부른다.</summary>
        public void Request(in ThirdPersonZoomSettings zoom, int zoomPriority = 0)
        {
            if (requested && zoomPriority < requestPriority)
            {
                return;
            }

            requested = true;
            requestSettings = zoom;
            requestPriority = zoomPriority;
        }

        // 이 PC의 플레이어인지. PlayerLocality가 없으면(RequireComponent 이전에 만든 오브젝트) 아니다.
        private bool IsLocalPlayer
        {
            get
            {
                if (locality == null)
                {
                    locality = GetComponent<PlayerLocality>();
                }

                return locality != null && locality.IsLocalPlayer;
            }
        }

        /// <summary>테스트에서 rig와 디더 셰이더를 넣는다.</summary>
        internal void Setup(ThirdPersonViewRig viewRig, Shader shader)
        {
            rig = viewRig;
            ditherShader = shader;
        }

        private void OnEnable()
        {
            Progress = 0f;
            requested = false;
            wasRequested = false;
            blocked = false;
            distance = 0f;
        }

        private void OnDisable()
        {
            IsRequesting = false;
            Restore();
        }

        private void OnDestroy()
        {
            Restore();
            bodyFade?.Dispose();
            armsFade?.Dispose();
            bodyFade = null;
            armsFade = null;
        }

        private void LateUpdate()
        {
            Step(Time.deltaTime);
        }

        /// <summary>한 프레임 진행하고, 3인칭이면 rig에 요청한다. LateUpdate가 부른다. 테스트에서 직접 부를 수 있게 internal로 둔다.</summary>
        internal void Step(float dt)
        {
            if (!(dt > 0f))
            {
                dt = 0f;
            }

            var want = requested;
            requested = false;
            if (!IsLocalPlayer)
            {
                // 남의 캐릭터: 내 화면을 바꾸지 않고, 그 몸과 표시도 건드리지 않는다.
                want = false;
                Progress = 0f;
            }

            if (want)
            {
                settings = requestSettings;
                priority = requestPriority;
                // 요청이 새로 시작되면 막혀 있던 것을 잊는다. 막혀 되돌아온 카메라는 진행보다 눈에 가까우므로,
                // 진행을 지금 카메라 거리에 맞춰 그 자리에서 다시 물러나게 한다(끝 자리로 튀지 않게).
                if (!wasRequested && blocked)
                {
                    blocked = false;
                    var end = settings.Offset.magnitude;
                    Progress = end > 0f ? InverseSmoothStep(distance / end) : 0f;
                }
            }

            wasRequested = want;
            Advance(dt, want);
            IsRequesting = false;
            LastDistance = 0f;
            if (Progress <= 0f)
            {
                blocked = false;
                distance = 0f;
                Restore();
                return;
            }

            if (rig == null)
            {
                rig = GetComponent<ThirdPersonViewRig>();
            }

            if (rig == null || !rig.enabled || !rig.gameObject.activeInHierarchy || rig.FirstPersonCamera == null)
            {
                Restore();
                return;
            }

            var eye = rig.FirstPersonCamera.transform;
            var direction = Direction(settings, eye.rotation);
            var full = settings.Offset.magnitude;
            var wanted = full * Mathf.SmoothStep(0f, 1f, Progress);
            var clear = wanted > 0f ? Clear(eye.position, direction, wanted) : 0f;
            if (!blocked && clear < wanted && clear < settings.bodyFadeEnd)
            {
                blocked = true;
                distance = Mathf.Min(distance, clear);
            }

            if (blocked)
            {
                var speed = settings.inTime > 0f ? full / settings.inTime : float.PositiveInfinity;
                var next = Mathf.Min(clear, Mathf.MoveTowards(distance, 0f, speed * dt));
                if (next <= 0f)
                {
                    distance = 0f;
                    Restore();
                    return;
                }

                distance = next;
            }
            else
            {
                distance = clear;
            }

            IsRequesting = true;
            LastDistance = distance;
            var rotation = eye.rotation * Quaternion.Euler(settings.tilt * (full > 0f ? Mathf.Clamp01(distance / full) : 0f), 0f, 0f);
            rig.Request(eye.position + direction * distance, rotation, priority, armsRenderers);
            // 더 높은 요청(개발용 3인칭)이 화면을 쓰면 그 화면에는 원래 몸과 표시를 둔다.
            if (rig.HasRequestAbove(priority))
            {
                Restore();
                return;
            }

            EnsureFades();
            fading = true;
            bodyFade.SetFade(settings.BodyFade(distance));
            armsFade.SetFade(settings.ArmsFade(distance));
            HideMarked(bodyFade.Fade >= 1f);
        }

        // 요청 중이면 outTime에 걸쳐 오르고, 끊기면 hold를 먼저 쓴 뒤 inTime에 걸쳐 내려간다.
        private void Advance(float dt, bool want)
        {
            if (want)
            {
                sinceRequest = 0f;
                Progress = settings.outTime > 0f ? Mathf.Min(1f, Progress + dt / settings.outTime) : 1f;
                return;
            }

            if (Progress <= 0f)
            {
                return;
            }

            var hold = Mathf.Max(0f, settings.hold - sinceRequest);
            sinceRequest += dt;
            var returning = Mathf.Max(0f, dt - hold);
            if (returning > 0f)
            {
                Progress = settings.inTime > 0f ? Mathf.Max(0f, Progress - returning / settings.inTime) : 0f;
            }
        }

        // SmoothStep(0, 1, p) = value인 p(0~1). 이분법으로 찾는다(진행을 카메라 거리에 맞출 때만 쓴다).
        private static float InverseSmoothStep(float value)
        {
            value = Mathf.Clamp01(value);
            float low = 0f, high = 1f;
            for (var i = 0; i < 24; i++)
            {
                var mid = (low + high) * 0.5f;
                if (Mathf.SmoothStep(0f, 1f, mid) < value)
                {
                    low = mid;
                }
                else
                {
                    high = mid;
                }
            }

            return (low + high) * 0.5f;
        }

        /// <summary>눈에서 끝 자리 쪽으로 가는 방향(길이 1). 끝 자리는 eyeRotation의 수평 방향(좌우) 기준이다.</summary>
        internal static Vector3 Direction(in ThirdPersonZoomSettings zoom, Quaternion eyeRotation)
        {
            var forward = Vector3.ProjectOnPlane(eyeRotation * Vector3.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-6f)
            {
                // 바로 아래를 볼 때는 카메라 위쪽이 앞이다(시점은 위아래 85도까지라 실제로는 오지 않는다).
                forward = Vector3.ProjectOnPlane(eyeRotation * Vector3.up, Vector3.up);
                if (forward.sqrMagnitude < 1e-6f)
                {
                    forward = Vector3.forward;
                }
            }

            var yaw = Quaternion.LookRotation(forward.normalized, Vector3.up);
            var offset = zoom.Offset;
            return offset.sqrMagnitude > 1e-8f ? yaw * offset.normalized : yaw * Vector3.back;
        }

        // 처음 쓸 때 몸과 팔 렌더러를 모은다. 몸은 PlayerLocality.Body 아래 렌더러(레이어로 찾지 않는다), 팔은 1인칭 카메라 아래 URP Lit 렌더러다.
        private void EnsureFades()
        {
            if (bodyFade != null)
            {
                return;
            }

            bodyFade = new RendererDitherFade(ditherShader);
            armsFade = new RendererDitherFade(ditherShader);
            var camera = rig.FirstPersonCamera;
            foreach (var renderer in camera.GetComponentsInChildren<Renderer>(true))
            {
                if (IsLitOnly(renderer))
                {
                    armsFade.Add(renderer);
                    armsRenderers.Add(renderer);
                }
            }

            var body = locality != null ? locality.Body : null;
            if (body == null)
            {
                return;
            }

            foreach (var renderer in body.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.transform.IsChildOf(camera.transform))
                {
                    bodyFade.Add(renderer);
                }
            }
        }

        // OwnZoomVisibility가 붙은 오브젝트 아래 렌더러를 숨기거나(몸이 다 보이면 showWhenBodyVisible인 것은) 되돌린다.
        // 3인칭인 동안 새로 생긴 것(표시, 그 자식)도 매 프레임 찾는다.
        private void HideMarked(bool bodyVisible)
        {
            if (bodyVisible)
            {
                ShowMarked(true);
            }

            GetComponentsInChildren(true, markers);
            foreach (var marker in markers)
            {
                if (bodyVisible && marker.showWhenBodyVisible)
                {
                    continue;
                }

                marker.GetComponentsInChildren(true, scan);
                foreach (var renderer in scan)
                {
                    if (renderer != null && !renderer.forceRenderingOff)
                    {
                        renderer.forceRenderingOff = true;
                        hiddenMarked.Add(renderer);
                    }
                }
            }

            scan.Clear();
            markers.Clear();
        }

        private static bool IsLitOnly(Renderer renderer)
        {
            var materials = renderer.sharedMaterials;
            if (materials.Length == 0)
            {
                return false;
            }

            foreach (var material in materials)
            {
                if (material == null || material.shader == null || material.shader.name != LitShader)
                {
                    return false;
                }
            }

            return true;
        }

        private void Restore()
        {
            if (!fading)
            {
                return;
            }

            fading = false;
            bodyFade?.Restore();
            armsFade?.Restore();
            ShowMarked(false);
        }

        // 숨긴 표시를 되돌린다. onlyShownWhenBodyVisible이면 showWhenBodyVisible인 표시 아래 것만.
        private void ShowMarked(bool onlyShownWhenBodyVisible)
        {
            for (var i = hiddenMarked.Count - 1; i >= 0; i--)
            {
                var renderer = hiddenMarked[i];
                if (renderer != null && onlyShownWhenBodyVisible)
                {
                    var marker = renderer.GetComponentInParent<OwnZoomVisibility>(true);
                    if (marker != null && !marker.showWhenBodyVisible)
                    {
                        continue;
                    }
                }

                if (renderer != null)
                {
                    renderer.forceRenderingOff = false;
                }

                hiddenMarked.RemoveAt(i);
            }
        }

        // 눈에서 direction으로 length만큼 구를 쓸어, 막히면 막힌 곳까지의 거리를 돌려준다.
        private float Clear(Vector3 origin, Vector3 direction, float length)
        {
            if (ownColliders.Count == 0)
            {
                foreach (var own in GetComponentsInChildren<Collider>(true))
                {
                    ownColliders.Add(own);
                }
            }

            var count = Physics.SphereCastNonAlloc(origin, settings.collisionRadius, direction, hits, length,
                obstacleMask, QueryTriggerInteraction.Ignore);
            var nearest = length;
            for (var i = 0; i < count; i++)
            {
                var hit = hits[i];
                // 벽·지형만 막는다. 내 몸, 다른 유닛(CharacterController: 끌고 가는 적, 아군), 날아다니는 조각(움직이는 Rigidbody)은 지나간다.
                if (hit.collider == null || ownColliders.Contains(hit.collider) || hit.collider is CharacterController
                    || (hit.rigidbody != null && !hit.rigidbody.isKinematic))
                {
                    continue;
                }

                nearest = Mathf.Min(nearest, hit.distance);
            }

            return nearest;
        }
    }
}
