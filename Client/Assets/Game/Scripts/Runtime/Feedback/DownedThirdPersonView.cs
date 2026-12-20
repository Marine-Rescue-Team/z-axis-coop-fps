using Game.Core;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 내 캐릭터가 쓰러져 있는 동안 내 화면을 3인칭으로 바꿔, 래그돌로 무너지는 내 몸(CharacterRagdoll)을 보인다(#265).
    /// 화면 바꾸기는 돌진과 같은 줌아웃 3인칭(ThirdPersonZoomView)의 기준점 요청을 쓴다: 쓰러진 프레임마다 골반(래그돌 뿌리 뼈) 위
    /// focusHeight 점을 넘겨 요청한다. 래그돌은 캡슐(이 오브젝트)에서 벗어나 굴러가므로 캡슐이나 눈이 아니라 그 점을 따라간다.
    /// 래그돌이 무너지지 않았으면(래그돌이 없음, 그래픽 없음) 몸 뿌리(PlayerLocality.Body) 위 같은 높이를 본다.
    /// <para>
    /// 우선순위: Priority(50)로 요청해 돌진 3인칭(ChargeThirdPersonView, 0)보다 높고 개발용 3인칭(DevThirdPersonView, rig 100)보다 낮다.
    /// 돌진 중에 쓰러지면 돌진 카메라 자리에서 쓰러진 몸 쪽으로 옮겨 가고, 돌진 요청이 뒤늦게 남거나 끊겨도 이쪽이 화면을 쓴다.
    /// </para>
    /// <para>
    /// 되살아나면(State가 Downed가 아님) 요청을 멈추고, 기준점 요청이라 그 프레임에 바로 1인칭으로 돌아온다. 부활은 다른 자리로 옮겨지므로
    /// 카메라가 쓰러진 자리에서 부활 자리로 날아가는 모습을 보이지 않는다. 래그돌도 같은 프레임에 선 자세로 돌아온다(CharacterRagdoll).
    /// </para>
    /// <para>
    /// 조작: 쓰러진 동안 시점(PlayerLook)을 쓰러진 방향에 고정한다(HoldLook, 위아래도 그대로). 시점을 돌리면 플레이어 오브젝트가 돌아
    /// 그 자식인 래그돌 몸이 캡슐을 축으로 휘둘리고 3인칭 카메라도 함께 돌기 때문이다.
    /// 대신 고정된 동안 버린 시점 입력(PlayerLook.TakeHeldLook: 같은 입력, 같은 민감도, 같은 방향)을 줌아웃의 궤도로 넘겨 카메라만
    /// 몸(보는 점) 둘레로 돌린다(#268). 올려다보는 각은 orbitPitchMin~orbitPitchMax로 제한한다. 플레이어 회전과 1인칭 시점은 그대로라
    /// 부활하면 쓰러지기 전 시점으로 돌아온다(돌린 궤도 각은 넘어가지 않는다). 남의 몸을 보는 관전 시스템은 아니다.
    /// </para>
    /// <para>
    /// 실행 순서: 쓰러짐과 부활은 MatchRunner의 LateUpdate(순서 0)에서 일어나므로, 그 뒤(900)이자 줌아웃(950)보다 먼저 LateUpdate에서 본다.
    /// 그래서 쓰러진 프레임부터 3인칭이고, 부활한 프레임에 바로 1인칭이다(옮겨진 몸이 사라진 빈자리를 한 프레임 보이지 않는다).
    /// 시점 고정도 여기서 요청하고 다음 프레임의 PlayerLook(Update)이 쓴다. 쓰러진 다음 프레임부터 풀리는 프레임(부활 다음 프레임)까지 고정된다.
    /// </para>
    /// 내 화면의 표시일 뿐 규칙(쓰러짐, 부활 자리·시간)은 바꾸지 않고, UnitLink.View(IUnitView)의 State만 본다(#192).
    /// 내 캐릭터(PlayerLocality.IsLocalPlayer)일 때만 요청한다. 남의 엠버가 쓰러져도 내 화면은 바뀌지 않는다.
    /// </summary>
    [DefaultExecutionOrder(900)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink), typeof(PlayerLocality))]
    public sealed class DownedThirdPersonView : MonoBehaviour
    {
        /// <summary>ThirdPersonZoomView.Request의 우선순위. 돌진(ChargeThirdPersonView.Priority)보다 높다.</summary>
        public const int Priority = 50;

        [Tooltip("줌아웃 3인칭. 비우면 같은 오브젝트에서 찾는다.")]
        [SerializeField] private ThirdPersonZoomView zoom;

        [Tooltip("쓰러진 몸의 래그돌. 비우면 같은 오브젝트에서 찾는다.")]
        [SerializeField] private CharacterRagdoll ragdoll;

        [Tooltip("쓰러진 동안 고정할 시점. 비우면 같은 오브젝트에서 찾는다.")]
        [SerializeField] private PlayerLook look;

        [Tooltip("카메라가 보는 점: 골반에서 위로 이만큼, m.")]
        [SerializeField] private float focusHeight = 0.3f;

        [Tooltip("마우스로 돌릴 때 카메라를 수평에서 위로 올린 각의 최소, 도. 바닥에 붙거나 아래로 내려가지 않게 0보다 크게 둔다.")]
        [SerializeField, Range(0f, 89f)] private float orbitPitchMin = 5f;

        [Tooltip("마우스로 돌릴 때 카메라를 수평에서 위로 올린 각의 최대, 도. 바로 위에서 뒤집히지 않게 90보다 작게 둔다.")]
        [SerializeField, Range(0f, 89f)] private float orbitPitchMax = 80f;

        [Tooltip("끝 자리(보는 점에서 뒤·위), 옮겨 가는 시간, 벽 충돌, 몸·팔 섞기. hold와 inTime은 쓰지 않는다(부활하면 바로 1인칭).")]
        [SerializeField] private ThirdPersonZoomSettings settings = DefaultSettings;

        private UnitLink link;
        private PlayerLocality locality;

        /// <summary>쓰러진 몸을 볼 때의 기본값. 임시 값이다.</summary>
        public static ThirdPersonZoomSettings DefaultSettings => new ThirdPersonZoomSettings
        {
            outTime = 0.6f,
            hold = 0f,
            inTime = 0f,
            back = 2.2f,
            up = 1.4f,
            right = 0f,
            tilt = 0f,
            collisionRadius = 0.2f,
            // 쓰러지는 몸은 눈에서 카메라가 가는 쪽(뒤)으로 넘어져 카메라가 그 몸을 지나가므로, 돌진(0.45~1.3)보다 늦게 나타나게 한다.
            bodyFadeStart = 1.2f,
            bodyFadeEnd = 2f,
            armsFadeStart = 0.1f,
            armsFadeEnd = 0.6f,
        };

        /// <summary>수치.</summary>
        public ThirdPersonZoomSettings Settings => settings;

        /// <summary>마우스로 돌릴 때 올려다보는 각의 범위(x 최소, y 최대), 도.</summary>
        public Vector2 OrbitPitchRange => new Vector2(orbitPitchMin, orbitPitchMax);

        /// <summary>줌아웃 3인칭.</summary>
        public ThirdPersonZoomView Zoom => zoom != null ? zoom : zoom = GetComponent<ThirdPersonZoomView>();

        /// <summary>래그돌.</summary>
        public CharacterRagdoll Ragdoll => ragdoll != null ? ragdoll : ragdoll = GetComponent<CharacterRagdoll>();

        /// <summary>내 캐릭터가 쓰러져 있는지(이 컴포넌트가 요청하는 조건).</summary>
        public bool IsDowned
        {
            get
            {
                if (link == null)
                {
                    link = GetComponent<UnitLink>();
                }

                if (locality == null)
                {
                    locality = GetComponent<PlayerLocality>();
                }

                var view = link != null ? link.View : null;
                return locality != null && locality.IsLocalPlayer && view != null && !view.IsRemoved
                    && view.State == UnitLifeState.Downed;
            }
        }

        /// <summary>카메라가 보는 점(월드): 무너진 래그돌의 골반 위, 아니면 몸 뿌리 위.</summary>
        public Vector3 Focus
        {
            get
            {
                var body = Ragdoll;
                Transform pelvis = null;
                if (body != null && body.IsActive && body.Bodies.Count > 0 && body.Bodies[0] != null)
                {
                    pelvis = body.Bodies[0].transform;
                }

                if (pelvis == null)
                {
                    pelvis = locality != null && locality.Body != null ? locality.Body : transform;
                }

                return pelvis.position + Vector3.up * focusHeight;
            }
        }

        private void LateUpdate()
        {
            HoldLook();
            Step();
        }

        /// <summary>쓰러져 있으면 다음 시점 돌리기(PlayerLook.Update)를 고정한다. LateUpdate가 부른다. 테스트에서 직접 부를 수 있게 internal로 둔다.</summary>
        internal void HoldLook()
        {
            if (!IsDowned)
            {
                return;
            }

            if (Look != null)
            {
                look.HoldLook(transform.forward, 0f, false);
            }
        }

        private PlayerLook Look => look != null ? look : look = GetComponent<PlayerLook>();

        /// <summary>
        /// 쓰러져 있으면 이번 프레임 쓰러진 몸을 보는 3인칭을 요청한다. 고정된 시점이 이번 프레임 버린 입력을 궤도로 함께 넘긴다.
        /// LateUpdate가 부른다(PlayerLook.Update 뒤). 테스트에서 직접 부를 수 있게 internal로 둔다.
        /// </summary>
        internal void Step()
        {
            if (!IsDowned)
            {
                return;
            }

            // 쓰러지지 않은 프레임에는 꺼내지 않는다(돌진 시점 고정 등 다른 고정에서 버린 입력은 쓰지 않는다).
            var turn = Look != null ? look.TakeHeldLook() : Vector2.zero;
            if (Zoom != null)
            {
                Zoom.Request(settings, Priority, Focus, new ThirdPersonOrbit
                {
                    turnDegrees = turn,
                    minPitch = orbitPitchMin,
                    maxPitch = orbitPitchMax,
                });
            }
        }
    }
}
