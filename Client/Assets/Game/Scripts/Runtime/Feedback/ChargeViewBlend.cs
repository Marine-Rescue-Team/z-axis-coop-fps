using System;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>1인칭과 3인칭을 넘어가는 방식(#246).</summary>
    public enum ChargeViewMode
    {
        /// <summary>몸 밖(swapDistance)으로 한 프레임에 옮기며 1인칭 팔·무기와 3인칭 몸을 바꾼다(컷).</summary>
        Cut,

        /// <summary>눈 자리에서 끊김 없이 물러나며 1인칭 팔·무기는 화면 점으로 서서히 사라지고 3인칭 몸은 서서히 나타난다.</summary>
        ZoomFade,
    }

    /// <summary>돌진 중 3인칭 보기(ChargeThirdPersonView, #246)의 시간과 카메라 자리. 임시 값이다.</summary>
    [Serializable]
    public struct ChargeViewSettings
    {
        [Tooltip("넘어가는 방식. Cut: 몸 밖으로 한 번에 옮기며 바꾼다. ZoomFade: 눈에서 끊김 없이 물러나며 팔은 사라지고 몸은 나타난다.")]
        public ChargeViewMode mode;

        [Tooltip("Cut: 돌진이 시작되고 카메라가 끝 자리까지 물러나는 시간, 초. 0이면 바로 끝 자리.")]
        [Min(0f)] public float outTime;

        [Tooltip("돌진이 끝난 뒤 3인칭으로 더 머무는 시간, 초. 그 뒤 돌아오기 시작한다.")]
        [Min(0f)] public float holdAfterCharge;

        [Tooltip("Cut: 돌아올 때 끝 자리에서 1인칭으로 돌아오기까지의 시간, 초. 0이면 바로 1인칭.")]
        [Min(0f)] public float inTime;

        [Tooltip("ZoomFade: 눈에서 끝 자리까지 물러나는 시간, 초.")]
        [Min(0f)] public float zoomOutTime;

        [Tooltip("ZoomFade: 끝 자리에서 눈까지 돌아오는 시간, 초.")]
        [Min(0f)] public float zoomInTime;

        [Tooltip("ZoomFade: 3인칭 몸이 나타나기 시작하는 카메라 거리(눈에서), m. 이보다 가까우면 몸을 그리지 않는다(머리 속이 보이지 않게).")]
        [Min(0f)] public float bodyFadeStart;

        [Tooltip("ZoomFade: 3인칭 몸이 다 보이는 카메라 거리, m.")]
        [Min(0f)] public float bodyFadeEnd;

        [Tooltip("ZoomFade: 1인칭 팔·무기가 사라지기 시작하는 카메라 거리, m.")]
        [Min(0f)] public float armsFadeStart;

        [Tooltip("ZoomFade: 1인칭 팔·무기가 다 사라지는 카메라 거리, m.")]
        [Min(0f)] public float armsFadeEnd;

        [Tooltip("1인칭과 3인칭을 바꾸는 카메라 자리: 눈에서 끝 자리 쪽으로 이만큼 떨어진 곳, m. 3인칭 카메라는 이보다 가까이 가지 않는다. " +
                 "몸(머리·뿔) 밖이어야 한다. 그보다 가까이에서는 몸 속이 보인다. 벽에 막혀 여기까지 물러날 수 없으면 1인칭으로 둔다.")]
        [Min(0f)] public float swapDistance;

        [Tooltip("끝 자리: 눈에서 뒤로 떨어진 거리, m(몸이 보는 수평 방향 기준).")]
        [Min(0f)] public float back;

        [Tooltip("끝 자리: 눈에서 위로 떨어진 높이, m.")]
        public float up;

        [Tooltip("끝 자리: 눈에서 오른쪽으로 떨어진 거리, m(음수면 왼쪽).")]
        public float right;

        [Tooltip("끝 자리에서 1인칭 시점보다 더 내려다보는 각도, 도. 물러난 만큼 비례해 더한다.")]
        public float tilt;

        [Tooltip("카메라가 벽·지형을 뚫지 않게 살피는 구의 반지름, m. 1인칭 카메라의 가까운 절단면(0.05m)보다 크게 둔다.")]
        [Min(0.01f)] public float collisionRadius;

        public static ChargeViewSettings Default => new ChargeViewSettings
        {
            mode = ChargeViewMode.ZoomFade,
            outTime = 0.12f,
            holdAfterCharge = 0.05f,
            inTime = 0.15f,
            zoomOutTime = 0.2f,
            zoomInTime = 0.2f,
            bodyFadeStart = 0.45f,
            bodyFadeEnd = 1.3f,
            armsFadeStart = 0.1f,
            armsFadeEnd = 0.6f,
            swapDistance = 1.2f,
            back = 2.4f,
            up = 0.6f,
            right = 0f,
            tilt = 8f,
            collisionRadius = 0.15f,
        };

        /// <summary>눈에서 끝 자리까지(몸이 보는 수평 방향 기준, x 오른쪽 y 위 z 앞).</summary>
        public Vector3 Offset => new Vector3(right, up, -back);

        /// <summary>이 방식의 물러나는 시간, 초.</summary>
        public float OutTime => mode == ChargeViewMode.ZoomFade ? zoomOutTime : outTime;

        /// <summary>이 방식의 돌아오는 시간, 초.</summary>
        public float InTime => mode == ChargeViewMode.ZoomFade ? zoomInTime : inTime;

        /// <summary>3인칭으로 그릴 때 카메라가 눈에서 가장 가까이 올 수 있는 거리, m. Cut은 swapDistance(끝 자리보다 멀면 끝 자리), ZoomFade는 0.</summary>
        public float NearDistance => mode == ChargeViewMode.ZoomFade ? 0f : Mathf.Min(swapDistance, Offset.magnitude);

        /// <summary>ZoomFade에서 카메라 거리 distance일 때 3인칭 몸이 보이는 비율, 0~1.</summary>
        public float BodyFade(float distance)
        {
            return Ramp(bodyFadeStart, bodyFadeEnd, distance);
        }

        /// <summary>ZoomFade에서 카메라 거리 distance일 때 1인칭 팔·무기가 보이는 비율, 0~1.</summary>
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
    /// 돌진 중 3인칭 보기의 진행(#246). 유니티 오브젝트를 보지 않는 순수 계산이라 에디트 모드 테스트로 확인한다.
    /// <list type="bullet">
    /// <item>진행(Progress) 0~1: 돌진 중에는 OutTime(방식에 따라 outTime이나 zoomOutTime)에 걸쳐 1로 오른다. 돌진이 끝나면 holdAfterCharge 동안 그대로 있다가
    /// InTime(inTime이나 zoomInTime)에 걸쳐 0으로 내려간다. 프레임 길이와 상관없이 같은 시간에 닿는다. 돌아오는 도중 다시 돌진하면 그 자리에서 다시 오른다.</item>
    /// <item>진행이 0보다 크면 3인칭(IsOut), 0이면 1인칭이다. 그래서 돌진이 시작된 프레임에 바로 3인칭이 되고,
    /// 1인칭으로 돌아오는 것은 진행이 0에 닿은 프레임이다.</item>
    /// <item>물러난 정도(Eased): 진행에 부드러운 곡선(smoothstep)을 씌운 값. 카메라는 눈에서 끝 자리 쪽으로
    /// NearDistance + (끝 자리 거리 − NearDistance) × Eased만큼 떨어진다. Cut은 NearDistance가 swapDistance라 1인칭과 3인칭이 바뀌는
    /// 프레임의 3인칭 카메라는 늘 swapDistance 근처(몸 밖)에 있고, 눈 자리(몸 속)에서 3인칭으로 그리는 프레임은 없다.
    /// ZoomFade는 NearDistance가 0이라 눈 자리에서 끊김 없이 물러난다(몸과 팔은 거리에 따라 화면 점으로 나타나고 사라진다).</item>
    /// </list>
    /// </summary>
    public sealed class ChargeViewBlend
    {
        private ChargeViewSettings settings;
        private float sinceChargeEnd;

        public ChargeViewBlend(ChargeViewSettings settings)
        {
            this.settings = settings;
        }

        /// <summary>수치. 바꾸면 다음 Step부터 쓴다(진행은 그대로). 실행 중 인스펙터에서 방식을 바꿔 비교할 수 있게 연다.</summary>
        public ChargeViewSettings Settings
        {
            get => settings;
            set => settings = value;
        }

        /// <summary>진행, 0~1.</summary>
        public float Progress { get; private set; }

        /// <summary>진행에 부드러운 곡선을 씌운 값, 0~1.</summary>
        public float Eased => Mathf.SmoothStep(0f, 1f, Progress);

        /// <summary>3인칭으로 볼 차례인지(진행이 0보다 큰지).</summary>
        public bool IsOut => Progress > 0f;

        /// <summary>1인칭으로 돌린다(진행 0).</summary>
        public void Reset()
        {
            Progress = 0f;
            sinceChargeEnd = 0f;
        }

        /// <summary>dt초 진행한다.</summary>
        /// <param name="charging">이번 프레임에 돌진 중인지.</param>
        public void Step(float dt, bool charging)
        {
            if (!(dt > 0f))
            {
                dt = 0f;
            }

            if (charging)
            {
                sinceChargeEnd = 0f;
                Progress = settings.OutTime > 0f ? Mathf.Min(1f, Progress + dt / settings.OutTime) : 1f;
                return;
            }

            if (Progress <= 0f)
            {
                return;
            }

            // 머무는 시간을 먼저 쓰고, 남은 만큼 돌아온다.
            var hold = Mathf.Max(0f, settings.holdAfterCharge - sinceChargeEnd);
            sinceChargeEnd += dt;
            var returning = Mathf.Max(0f, dt - hold);
            if (returning <= 0f)
            {
                return;
            }

            Progress = settings.InTime > 0f ? Mathf.Max(0f, Progress - returning / settings.InTime) : 0f;
        }

        /// <summary>눈에서 끝 자리 쪽으로 카메라가 떨어질 거리, m(벽에 막히기 전). NearDistance에서 끝 자리 거리까지.</summary>
        public float Distance => CameraDistance(settings, Eased);

        /// <summary>물러난 정도 eased(0~1)에서 눈과 카메라 사이 거리, m.</summary>
        public static float CameraDistance(in ChargeViewSettings settings, float eased)
        {
            var full = settings.Offset.magnitude;
            var near = settings.NearDistance;
            return Mathf.Lerp(near, full, Mathf.Clamp01(eased));
        }

        /// <summary>
        /// 3인칭 카메라의 방향과 눈에서 카메라로 가는 방향(길이 1)을 정한다.
        /// 끝 자리는 eyeRotation의 수평 방향(좌우) 기준이다. 방향은 eyeRotation에서 tilt × eased만큼 더 내려다본다.
        /// </summary>
        public static void Aim(in ChargeViewSettings settings, Quaternion eyeRotation, float eased,
            out Vector3 direction, out Quaternion rotation)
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
            var offset = settings.Offset;
            direction = offset.sqrMagnitude > 1e-8f ? yaw * offset.normalized : yaw * Vector3.back;
            rotation = eyeRotation * Quaternion.Euler(settings.tilt * Mathf.Clamp01(eased), 0f, 0f);
        }
    }
}
