using System.Collections.Generic;
using Game.Core;
using Game.Data;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// UnitMotor의 계산 결과를 CharacterController로 옮겨 벽·바닥 충돌을 푸는 얇은 연결부.
    /// 두뇌(플레이어 입력, AI)는 SetIntent로 의도만 넣는다. 이동 규칙은 여기가 아니라 UnitMotor에 있다.
    /// CharacterController가 꺼져 있는 동안(쓰러진 적의 몸을 판정에서 뺄 때 등)은 움직이지 않고, 그동안 들어온 바깥 이동은 버린다.
    /// 앉기: 앉을지는 UnitMotor가 정하고, 여기서는 머리 위가 막혔는지 살펴 넘기고 결과에 맞춰 컨트롤러 높이를 바꾼다.
    /// 높이는 발 위치(캡슐 바닥)를 그대로 두고 바꾼다. 그래서 앉고 설 때 땅에서 뜨거나 바닥에 묻히지 않는다(공중에서도 같다).
    /// 서 있는 높이와 중심은 처음 스텝 때(Awake가 돌면 그때)의 컨트롤러 값이다. 그때 캡슐 바닥을 접촉 여유(skinWidth)만큼 올려 원점이 바닥에 오게 하고(#224),
    /// 꼭대기는 원점에서 프리팹 높이(앉으면 crouchHeight)에 두어 몸 판정이 프리팹 높이를 넘지 않게 한다(#233).
    /// 머리보다 위에서 닿은 면은 벽으로 보지 않는다(IsAboveHead). 앉아서 낮은 통로에 들어갈 때 입구에서 속도를 잃지 않게 한다.
    /// 나눠 옮기기(#104): 한 스텝의 이동(자기 속도 × dt + 바깥 이동)이 수평으로 maxSubstepDistance보다 길면 같은 크기로 나눠 Move를 여러 번 부른다.
    /// CharacterController는 Move 한 번에 stepOffset까지만 올라서므로, 빠른 이동(돌진)이 낮은 프레임에서 턱 여러 개를 한 번에 넘다 막히지 않게 한다.
    /// 땅에 붙이는 거리도 같은 비율로 나눠(조각마다 수평 이동과 아래로 붙이는 거리의 비율이 나누기 전과 같다) 내리막에서 떨어지지 않는다.
    /// 부딪힌 벽과 천장은 모든 조각을 합쳐 보고, 접지는 마지막 조각의 결과다. 보통 속도(걷기, 적, 점프)는 한 조각이라 나누기 전과 똑같다.
    /// 바깥 이동은 두 가지다. 밀려남(AddDisplacement)은 땅에 붙이는 거리에 넣지 않아 밀려서 턱을 넘으면 그대로 떨어진다(#24).
    /// 스스로 하는 이동(AddSelfPropelledDisplacement, 돌진)은 조각마다 발밑 땅을 살펴 stepOffset 이하 낙차의 계단·걸을 수 있는 내리막을 따라 내려간다(#109).
    /// 끌려가는 이동(MoveNow, #127)은 스텝을 기다리지 않고 그 자리에서 바로 옮긴다.
    /// 턱 오르기 한도(#165): 땅에서 걷는 Move가 발 받침을 stepOffset보다 높이 올려놓으면 되돌리고 올라서지 않는 이동으로 다시 옮긴다
    /// (MoveLimitingStepUp). 그래서 한도보다 높은 턱은 미는 방향과 상관없이 걸어서는 오르지 못한다.
    /// 띄우기(Launch, #159): 위쪽 속도를 한 번 주고, 정한 시간 동안은 유닛의 중력 대신 넘겨받은 중력으로 떨어뜨린다. 착지하면 끝난다(IsLaunched).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class UnitMotorDriver : MonoBehaviour
    {
        [Tooltip("Initialize를 부르지 않았을 때 Awake에서 이동 수치를 가져올 유닛 데이터. 비우면 MotorSettings.Default.")]
        [SerializeField] private UnitDefinitionAsset definition;

        [Tooltip("땅에 있을 때 매 스텝 아래로 붙이는 최소 거리(m). 경사·계단에서 접지가 끊기지 않게 한다.")]
        [SerializeField, Min(0f)] private float groundSnapDistance = 0.1f;

        [Tooltip("앉았을 때 몸 판정(CharacterController) 꼭대기의 원점 기준 높이(m). 엠버 프리팹은 기획서 캐릭터 크기 표의 웅크림 높이 1.3이다(#235). " +
            "캡슐이 반지름의 두 배보다 낮아지거나 서 있을 때보다 높아지면 그 범위로 자른다.")]
        [SerializeField, Min(0f)] private float crouchHeight = 1.2f;

        [Tooltip("한 번의 Move로 옮기는 최대 수평 거리(m). 이보다 긴 스텝 이동은 나눠 옮긴다(#104). 임시 값: 컨트롤러가 Move 한 번에 " +
            "stepOffset까지만 올라서므로 stepOffset(0.3) 이하로 둔다. 0이면 나누지 않는다.")]
        [SerializeField, Min(0f)] private float maxSubstepDistance = 0.25f;

        [Tooltip("한 스텝에 나눌 수 있는 최대 횟수. 아주 낮은 프레임이나 아주 큰 이동에서 비용을 묶는다. 넘으면 조각이 maxSubstepDistance보다 커진다. 임시 값(#104).")]
        [SerializeField, Min(1)] private int maxSubstepsPerStep = 8;

        private CharacterController controller;
        private MotorSettings settings;
        private MotorState state;
        private MoveIntent intent;
        private Vector3 pendingDisplacement;
        private Vector3 pendingSelfDisplacement;

        // 이 드라이버의 한 스텝(나눠 옮긴 Move 전부) 동안 부딪힌 벽의 법선. 매 스텝 비우고 다시 쓴다.
        private readonly List<Vector3> wallNormals = new List<Vector3>(4);
        private bool collectingHits;

        // 법선의 Y 절댓값이 이보다 작으면 벽으로 본다(약 45도보다 가파른 면). 바닥·천장은 제외한다.
        private const float WallNormalMaxY = 0.7f;

        // 일어설 공간을 살필 때 캡슐 반지름에서 빼는 여유(m). 옆에 붙은 벽이 머리 위를 막은 것으로 잡히지 않게 한다.
        private const float HeadroomSideMargin = 0.02f;

        private static readonly Collider[] HeadroomHits = new Collider[16];

        // 나눠 옮기던 중 한 조각에서 이보다 덜 움직이면 막힌 것으로 보고 남은 조각을 옮기지 않는다, m.
        private const float StuckDistance = 1e-4f;

        // 땅을 따라가기(#109): 스스로 하는 바깥 이동이 이보다 짧으면 따라가지 않는다, m.
        private const float FollowGroundMinStep = 1e-4f;

        // 땅을 따라가기: 붙일 낙차의 한도(stepOffset)에 더하는 여유, m. 임시 값. 계단 한 단이 stepOffset과 같아도 붙도록 조금 둔다.
        private const float FollowGroundMargin = 0.05f;

        // 땅을 따라가기: 발밑을 살피는 광선을 발보다 이만큼 위에서 쏜다, m. 발이 땅에 살짝 닿아 있어도 그 땅을 찾는다.
        private const float FollowGroundProbeLift = 0.05f;

        // 땅을 따라가기: 발과 땅 사이가 접촉 여유보다 이만큼 이하로 크면 이미 땅 위로 보고 움직이지 않는다, m.
        private const float FollowGroundTolerance = 0.005f;

        private static readonly RaycastHit[] GroundHits = new RaycastHit[8];

        // 턱 오르기 한도(#165): Move 한 번에 이보다 덜 올랐으면 발 받침을 살피지 않는다, m. 계산 오차만 거른다
        // (조금 오른 것을 넘기면 그때 얹힌 모서리가 다음 Move의 받침이 되어 조금씩 올라간다).
        private const float StepLimitMinRise = 1e-4f;

        // 턱 오르기 한도: 발 받침이 올라간 높이의 한도(stepOffset)에 더하는 여유, m. 임시 값. 턱이 stepOffset과 같아도 오르도록 조금 둔다.
        private const float StepLimitMargin = 0.05f;

        // 턱 오르기 한도: 한도를 넘은 Move를 되돌린 뒤 반으로 나눠 다시 해 보는 횟수. 넘으면 올라서지 않는 이동으로 옮긴다.
        // 한 번에 낮은 턱 둘을 건너 얹힌 것(가파른 계단)을 높은 턱에 얹힌 것과 가려낸다.
        private const int StepLimitSplits = 1;

        // 발 받침 찾기: 캡슐 아래 반구보다 이만큼 가는 공을 쓴다, m. 계산 오차로 처음부터 겹쳐 있지 않게 하는 만큼만 줄인다
        // (많이 줄이면 반구 옆구리에 걸친 모서리를 놓친다).
        private const float SupportProbeShrink = 0.002f;

        // 발 받침 찾기: 공을 이만큼 위에서 내리고(Lift), 접촉 여유보다 이만큼 더 아래까지 살핀다(Reach), m. 임시 값.
        // Reach가 크면 얹혀 있지 않은 가까운 면까지 받침으로 잡는다.
        private const float SupportProbeLift = 0.05f;
        private const float SupportProbeReach = 0.03f;

        // 발 받침 찾기: 닿은 면의 법선 Y가 이보다 작으면(옆에 스친 벽) 받침으로 보지 않는다.
        private const float SupportMinNormalY = 0.02f;

        private static readonly RaycastHit[] SupportHits = new RaycastHit[8];

        // 올라서지 않는 이동을 하는 동안 잠깐 0으로 둔 stepOffset의 원래 값. 그때가 아니면 음수.
        private float suppressedStepOffset = -1f;

        // 띄우기(#159). launchStarting: 아직 첫 스텝을 돌지 않았다. launchGravityTime: 넘겨받은 중력을 쓰는 남은 시간.
        private bool launched;
        private bool launchStarting;
        private float launchUpSpeed;
        private float launchGravity;
        private float launchGravityTime;
        private System.Action launchEnded;

        private bool standingShapeCaptured;
        private float standingHeight;
        private Vector3 standingCenter;
        private bool controllerCrouched;
        private bool movedRemotely;

        /// <summary>
        /// 서버에서 다른 PC가 옮기는 플레이어인지(#195). true면 이 컴포넌트를 끄고, 위치는 바깥(위치 동기화)이 받은 값으로 옮긴다.
        /// 돌진은 그 PC의 보고로 진행하고(EmberKitDriver.ReceiveReport), 넉백은 KnockedBack으로 그 PC에 넘긴다.
        /// 접속이 끊기면 false로 바꾼다. 그때부터 여기서 중력, 넉백, 남은 돌진으로 움직인다. 기본 false.
        /// </summary>
        public bool MovedRemotely
        {
            get => movedRemotely;
            set
            {
                if (value == movedRemotely)
                {
                    return;
                }

                movedRemotely = value;
                enabled = !value;
                ResetMotion();
                // 받은 위치로 직접 옮긴 자리에서 이어 움직이게 한다(CharacterController는 옛 자리를 기억할 수 있다).
                Physics.SyncTransforms();
            }
        }

        /// <summary>다른 PC가 옮기는 유닛이 밀렸다. (수평 변위 m, 시간 초). 네트워크가 그 PC에 보내고, 받은 PC는 Knockback.ApplyReceived를 부른다.</summary>
        public event System.Action<Vector3, float> KnockedBack;

        /// <summary>KnockedBack을 올린다. Knockback이 부른다.</summary>
        internal void RaiseKnockedBack(Vector3 displacement, float duration)
        {
            KnockedBack?.Invoke(displacement, duration);
        }

        /// <summary>
        /// true면 스스로 움직이지 않고 바깥이 Step을 부른다. 받은 위치로 움직이는 적을 내 화면에서 먼저 옮기는 동안(ChargeCarryPreview, #195)만 쓴다.
        /// 그동안은 복제 유닛도 민다(Knockback). 기본 false.
        /// </summary>
        internal bool SteppedOutside { get; set; }

        /// <summary>상태 효과용 최고 속도 배율. 기본 1.</summary>
        public float SpeedMultiplier { get; set; } = 1f;

        /// <summary>true인 동안 이동 의도의 점프를 무시한다(엠버의 돌진 중 등). 기본 false.</summary>
        public bool JumpBlocked { get; set; }

        /// <summary>
        /// true인 동안 이동 의도의 앉기를 무시한다(엠버의 돌진 중 등, #98). 앉아 있었으면 머리 위가 비는 대로 일어서고,
        /// false로 돌아왔을 때 앉기 의도가 남아 있으면 다시 앉는다. 기본 false.
        /// </summary>
        public bool CrouchBlocked { get; set; }

        public Vector3 Velocity => state.Velocity.ToUnity();

        public bool IsGrounded => state.IsGrounded;

        /// <summary>앉아 있는지. 몸 판정은 이미 낮아져 있다. 눈높이(PlayerLook)가 이걸 본다.</summary>
        public bool IsCrouched => state.IsCrouched;

        /// <summary>
        /// 다른 PC가 옮기는 유닛의 앉음을 받은 값으로 맞춘다(#190). 이 컴포넌트가 꺼져 있어도 몸 판정 높이와 IsCrouched가 바뀐다.
        /// 스스로 움직이는 유닛에는 부르지 않는다(앉기는 이동 의도로 정한다).
        /// </summary>
        public void SetRemoteCrouch(bool crouched)
        {
            if (controller == null)
            {
                controller = GetComponent<CharacterController>();
            }

            CaptureStandingShape();
            state = new MotorState(state.Velocity, state.IsGrounded, crouched);
            ApplyCrouchShape(crouched);
        }

        /// <summary>지금 자리에서 서 있을 수 있는지(#98). 서 있으면 true, 앉아 있으면 머리 위에 일어설 공간이 있을 때만 true.</summary>
        public bool CanStand
        {
            get
            {
                if (!state.IsCrouched)
                {
                    return true;
                }

                if (controller == null)
                {
                    controller = GetComponent<CharacterController>();
                }

                CaptureStandingShape();
                return HasHeadroom();
            }
        }

        /// <summary>띄워져 아직 착지하지 않았는지(#159). Launch로 시작하고 착지하거나 움직임을 버리면(ResetMotion 등) 끝난다.</summary>
        public bool IsLaunched => launched;

        /// <summary>
        /// 띄운다(#159). 다음 스텝에 세로 속도를 upSpeed(m/s, 위)로 바꾸고, 그때부터 gravityDuration초 동안은 유닛의 중력 대신
        /// gravity(m/s²)로 떨어뜨린다. 띄워진 동안의 세로 이동은 스텝 앞뒤 속도의 평균으로 옮겨, 스텝 끝의 높이가 프레임 길이가
        /// 들쭉날쭉해도 upSpeed × t − gravity × t² ÷ 2 위에 놓인다. 수평 이동은 건드리지 않는다(부르는 쪽이 Knockback으로 민다).
        /// gravityDuration이 지나도 공중이면(낭떠러지 등) 그때부터는 유닛의 중력으로 계속 떨어진다(세로 속도는 이어진다).
        /// 끝: 내려오다 발밑이 닿은 스텝(착지), ResetMotion, 컨트롤러나 이 컴포넌트가 꺼졌을 때, 다시 Launch했을 때(이전 것이 끝난다).
        /// 끝날 때 ended를 한 번 부른다. 천장에 닿으면 세로 속도만 0이 되고 띄움은 착지까지 이어진다.
        /// 이미 공중인 유닛도 띄울 수 있다(세로 속도를 바꾼다). 띄웠으면 true.
        /// 컨트롤러가 꺼져 있거나 upSpeed·gravity·gravityDuration이 유한한 양수가 아니면 아무 일도 하지 않고 false(ended도 부르지 않는다).
        /// </summary>
        public bool Launch(float upSpeed, float gravity, float gravityDuration, System.Action ended = null)
        {
            if (controller == null)
            {
                controller = GetComponent<CharacterController>();
            }

            if (!controller.enabled || !IsPositiveFinite(upSpeed) || !IsPositiveFinite(gravity)
                || !IsPositiveFinite(gravityDuration))
            {
                return false;
            }

            EndLaunch();
            launched = true;
            launchStarting = true;
            launchUpSpeed = upSpeed;
            launchGravity = gravity;
            launchGravityTime = gravityDuration;
            launchEnded = ended;
            return true;
        }

        // 띄움을 끝내고 알린다. 띄워져 있지 않으면 아무 일도 하지 않는다. 속도는 건드리지 않는다.
        private void EndLaunch()
        {
            if (!launched)
            {
                return;
            }

            launched = false;
            launchStarting = false;
            launchGravityTime = 0f;
            var ended = launchEnded;
            launchEnded = null;
            ended?.Invoke();
        }

        /// <summary>UnitDefinitionAsset 없이 이동 수치를 직접 넣는다. Awake 전후 언제 불러도 된다.</summary>
        public void Initialize(MotorSettings motorSettings)
        {
            settings = motorSettings ?? throw new System.ArgumentNullException(nameof(motorSettings));
        }

        /// <summary>다음 스텝들에 쓸 이동 의도. 플레이어 입력과 AI 모두 이것만 부른다. 다시 넣을 때까지 유지된다.</summary>
        public void SetIntent(MoveIntent moveIntent)
        {
            intent = moveIntent;
        }

        /// <summary>
        /// 쌓인 움직임을 버린다. 속도를 0으로, 아직 적용하지 않은 바깥 이동을 비운다. 접지는 다음 스텝에 다시 판정한다.
        /// 순간이동(부활 등) 직후에 불러 이전 낙하·이동 속도가 이어지지 않게 한다. 이동 의도와 앉은 자세는 그대로 둔다
        /// (낮은 곳에 내려놓였을 때 머리 위를 살피지 않고 일어서지 않게 한다). 띄워져 있었으면 띄움도 끝난다(#159).
        /// </summary>
        public void ResetMotion()
        {
            EndLaunch();
            state = new MotorState(System.Numerics.Vector3.Zero, false, state.IsCrouched);
            pendingDisplacement = Vector3.zero;
            pendingSelfDisplacement = Vector3.zero;
        }

        /// <summary>
        /// 다음 스텝 이동에 더할 바깥 이동(유닛끼리 밀어내기, 컨베이어 등). 여러 번 부르면 합쳐진다. 땅을 따라가지 않는다
        /// (밀려서 턱을 넘으면 그대로 떨어진다). 유닛이 스스로 하는 이동(돌진)은 AddSelfPropelledDisplacement를 쓴다.
        /// CharacterController가 꺼져 있는 동안 들어온 것은 다음 스텝에 버린다(나중에 켜졌을 때 몰아서 움직이지 않는다).
        /// </summary>
        public void AddDisplacement(Vector3 displacement)
        {
            // 숫자가 아닌 값이 섞이면 위치가 망가지므로 통째로 버린다.
            if (!IsFinite(displacement.x) || !IsFinite(displacement.y) || !IsFinite(displacement.z))
            {
                return;
            }

            pendingDisplacement += displacement;
        }

        /// <summary>
        /// 다음 스텝 이동에 더할, 유닛이 스스로 하는 바깥 이동(엠버의 돌진 등). 여러 번 부르면 합쳐진다. 꺼진 컨트롤러일 때는 AddDisplacement와 같이 버린다.
        /// AddDisplacement(밀려남)와 달리 땅을 따라간다(#109, 임시 규칙): 스텝을 시작할 때 땅에 있었고 이 이동이 수평으로 움직이면,
        /// 나눠 옮긴 조각마다 캡슐 중심 바로 아래의 땅을 살펴 발밑 낙차가 stepOffset(+약간의 여유) 이하이고 걸을 수 있는 면(slopeLimit 이하)이면
        /// 그 땅까지 내려 붙인다. 그래서 계단과 걸을 수 있는 내리막을 따라 내려간다.
        /// 낙차가 그보다 크거나(난간 없는 고지대 끝) 걸을 수 없는 면이면 붙이지 않고, 그 스텝의 남은 조각에서도 더 붙이지 않는다(그대로 나가 떨어진다).
        /// 위쪽 성분이 있으면 붙이지 않는다.
        /// </summary>
        public void AddSelfPropelledDisplacement(Vector3 displacement)
        {
            if (!IsFinite(displacement.x) || !IsFinite(displacement.y) || !IsFinite(displacement.z))
            {
                return;
            }

            pendingSelfDisplacement += displacement;
        }

        /// <summary>
        /// 다음 스텝을 기다리지 않고 지금 바로 옮긴다(#127, 뿔 들이받기가 적을 끌고 갈 때). Y는 버리고 수평으로만 옮긴다.
        /// 길면 스텝과 같은 기준(maxSubstepDistance, #104)으로 나눠 Move를 부르므로 조각마다 stepOffset 이하의 턱은 올라선다.
        /// 땅에 있는 동안은 스텝과 같이 턱 오르기 한도를 지킨다(#165).
        /// 거의 움직이지 못한 조각(벽·높은 턱)에서 그만둔다. 땅에 붙이지 않고 속도·접지 상태도 바꾸지 않는다
        /// (밀려남처럼, 턱 밖으로 나가면 다음 스텝부터 중력으로 떨어진다). 컨트롤러가 꺼져 있거나 숫자가 아닌 값이면 아무 일도 하지 않는다.
        /// 같은 프레임에 이 유닛과 부딪힐 다른 이동(엠버)보다 먼저 옮겨야 할 때 쓴다.
        /// </summary>
        internal void MoveNow(Vector3 displacement)
        {
            if (controller == null)
            {
                controller = GetComponent<CharacterController>();
            }

            displacement.y = 0f;
            if (!controller.enabled || !IsFinite(displacement.x) || !IsFinite(displacement.z))
            {
                return;
            }

            var count = SubstepCount(new Vector2(displacement.x, displacement.z).magnitude);
            var substep = displacement / count;
            for (var i = 0; i < count; i++)
            {
                var before = transform.position;
                if (controller.isGrounded)
                {
                    MoveLimitingStepUp(substep, StepLimitSplits);
                }
                else
                {
                    controller.Move(substep);
                }

                if (!controller.enabled || (transform.position - before).sqrMagnitude < StuckDistance * StuckDistance)
                {
                    break;
                }
            }
        }

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            CaptureStandingShape();
            if (settings == null)
            {
                settings = definition != null ? definition.ToDefinition().Movement : MotorSettings.Default;
            }
        }

        private void Update()
        {
            if (!SteppedOutside)
            {
                Step(Time.deltaTime);
            }
        }

        private void OnDisable()
        {
            // 꺼진 동안은 스텝이 돌지 않아 착지를 알 수 없으므로 띄움을 끝낸다(띄운 쪽이 건 상태가 남지 않게).
            EndLaunch();
        }

        /// <summary>한 스텝 움직인다. Update가 부른다. 테스트에서 직접 부를 수 있게 internal로 둔다.</summary>
        internal void Step(float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            // Awake가 돌지 않은 경우(에디트 모드 테스트)에도 쓸 수 있게 한다.
            if (controller == null)
            {
                controller = GetComponent<CharacterController>();
            }

            CaptureStandingShape();

            // 꺼진 컨트롤러로 Move하면 경고가 난다. 멈춰 있는 동안의 바깥 이동(진행 중이던 밀어내기 등)은 버린다.
            if (!controller.enabled)
            {
                pendingDisplacement = Vector3.zero;
                pendingSelfDisplacement = Vector3.zero;
                EndLaunch();
                return;
            }

            // 띄워진 동안(#159): 첫 스텝에 세로 속도를 넣고, 정한 시간 동안 넘겨받은 중력을 쓴다.
            float? gravityOverride = null;
            if (launched)
            {
                if (launchStarting)
                {
                    launchStarting = false;
                    var launchVelocity = state.Velocity;
                    launchVelocity.Y = launchUpSpeed;
                    state = new MotorState(launchVelocity, false, state.IsCrouched);
                }

                if (launchGravityTime > 0f)
                {
                    gravityOverride = launchGravity;
                    launchGravityTime -= dt;
                }
            }

            var launchedVerticalBefore = state.Velocity.Y;

            // 앉아 있을 때만 머리 위를 살핀다. 서 있으면 볼 필요가 없다.
            var canStand = !state.IsCrouched || HasHeadroom();
            var stepIntent = JumpBlocked || CrouchBlocked
                ? new MoveIntent(intent.Direction, intent.Jump && !JumpBlocked, intent.Crouch && !CrouchBlocked)
                : intent;
            state = UnitMotor.Step(state, stepIntent, settings, new GroundInfo(controller.isGrounded, canStand), dt,
                SpeedMultiplier, gravityOverride);
            ApplyCrouchShape(state.IsCrouched);

            var velocity = state.Velocity.ToUnity();
            var self = pendingSelfDisplacement;
            var external = pendingDisplacement + self;
            pendingDisplacement = Vector3.zero;
            pendingSelfDisplacement = Vector3.zero;

            // 스스로 하는 바깥 이동(돌진)은 스텝을 시작할 때 땅에 있었고 위로 가지 않을 때만 땅을 따라간다(#109).
            var followGround = state.IsGrounded && external.y <= 0f
                && new Vector2(self.x, self.z).sqrMagnitude > FollowGroundMinStep * FollowGroundMinStep;

            var own = velocity * dt;
            if (launched && !state.IsGrounded)
            {
                // 띄워진 동안의 세로 이동은 스텝 앞뒤 속도의 평균으로 옮긴다(일정한 중력에서 프레임 길이와 상관없이 정확하다).
                own.y = (launchedVerticalBefore + velocity.y) * 0.5f * dt;
            }

            var displacement = own + external;
            if (state.IsGrounded && external.y <= 0f)
            {
                // 내리막에서 떨어지지 않도록 자기 수평 이동 거리 이상 아래로 붙인다(45도 경사까지).
                // 바깥 이동은 넣지 않는다. 밀려서 턱을 넘을 때 한 번에 떨어지지 않게 하고, 위로 밀릴 때는 붙이지 않는다.
                var horizontalStep = new Vector2(own.x, own.z).magnitude;
                displacement.y -= Mathf.Max(groundSnapDistance, horizontalStep);
            }

            // 수평 길이로만 나눈다. 떨어지는 속도·땅에 붙이는 거리(세로)는 컨트롤러가 한 번에 쓸어 처리하므로 횟수를 늘리지 않는다.
            // 조각은 모두 같다(displacement / count). 그래서 땅에 붙이는 거리도 조각마다 같은 비율로 나뉜다. count가 1이면 나누기 전과 같다.
            var count = SubstepCount(new Vector2(displacement.x, displacement.z).magnitude);
            var substep = displacement / count;

            // 땅에서 걷는 이동(점프·낙하·위로 밀림이 아닌 것)은 턱 오르기 한도를 지킨다(#165).
            var limitStepUp = state.IsGrounded && external.y <= 0f;

            wallNormals.Clear();
            collectingHits = true;
            var flags = CollisionFlags.None;
            for (var i = 0; i < count; i++)
            {
                var before = transform.position;
                flags |= limitStepUp ? MoveLimitingStepUp(substep, StepLimitSplits) : controller.Move(substep);

                // 거의 움직이지 못했으면(벽·높은 턱에 정면으로 막힘) 남은 조각도 똑같이 막히므로 그만둔다.
                // 막혔어도 움직였으면(벽을 따라 미끄러짐, 턱을 올라섬) 남은 조각을 계속 옮긴다.
                // 부딪힌 면 처리 중에 컨트롤러가 꺼졌으면 더 옮기지 않는다.
                if (!controller.enabled || (transform.position - before).sqrMagnitude < StuckDistance * StuckDistance)
                {
                    break;
                }

                // 땅을 따라가는 중이면 이 조각 끝에서 발밑 땅으로 내려 붙인다. 붙일 땅이 없으면 남은 조각에서도 붙이지 않는다.
                // 붙이는 Move의 부딪힌 면 처리 중에 컨트롤러가 꺼졌으면 더 옮기지 않는다.
                if (followGround)
                {
                    followGround = SnapToGroundBelow(ref flags);
                    if (!controller.enabled)
                    {
                        break;
                    }
                }
            }

            collectingHits = false;

            if ((flags & CollisionFlags.Above) != 0 && velocity.y > 0f)
            {
                velocity.y = 0f;
            }

            // 부딪힌 벽 쪽으로 향하는 수평 속도 성분만 없앤다. 벽을 따라가는 성분은 그대로 둔다.
            // 두 벽이 만나는 모서리에서도 벽 안쪽 성분이 남지 않도록 두 번 돈다.
            var horizontal = new Vector3(velocity.x, 0f, velocity.z);
            for (var pass = 0; pass < 2; pass++)
            {
                for (var i = 0; i < wallNormals.Count; i++)
                {
                    var n = wallNormals[i];
                    horizontal -= Mathf.Min(0f, Vector3.Dot(horizontal, n)) * n;
                }
            }

            velocity.x = horizontal.x;
            velocity.z = horizontal.z;

            state = new MotorState(velocity.ToNumerics(), state.IsGrounded, state.IsCrouched);

            // 띄워진 유닛이 내려오다 발밑이 닿았으면(또는 땅에 선 것으로 계산됐으면) 착지다.
            if (launched && (state.IsGrounded || ((flags & CollisionFlags.Below) != 0 && velocity.y <= 0f)))
            {
                EndLaunch();
            }
        }

        /// <summary>
        /// 캡슐 중심 바로 아래의 땅을 살펴, 발(캡슐 바닥)에서 그 땅까지의 낙차(접촉 여유 제외)가 stepOffset + FollowGroundMargin 이하이고
        /// 걸을 수 있는 면(법선이 slopeLimit 안)이면 그 땅까지 내려 붙인다(컨트롤러가 접촉 여유에서 멈춘다). 붙였거나 이미 땅 위면 true.
        /// 땅이 없거나 더 멀거나 걸을 수 없는 면이면 움직이지 않고 false. 자기 몸(자식 포함)의 콜라이더와 트리거는 보지 않는다.
        /// 중심 아래만 보므로 모서리에 걸쳐 선 동안(중심은 이미 턱 밖)에는 그 아래 땅으로 낙차를 잰다. 그래서 큰 낙차의 끝에서 모서리를 타고 끌려 내려가지 않는다.
        /// 유닛은 크기를 바꾸지 않는다고 보고(lossyScale.y로 높이만 맞춘다) 단순하게 계산한다.
        /// </summary>
        private bool SnapToGroundBelow(ref CollisionFlags flags)
        {
            var scale = Mathf.Abs(transform.lossyScale.y);
            var foot = transform.TransformPoint(controller.center)
                - Vector3.up * (controller.height * 0.5f * scale);
            var skin = controller.skinWidth * scale;
            var maxDrop = (controller.stepOffset + FollowGroundMargin) * scale;
            var origin = foot + Vector3.up * FollowGroundProbeLift;
            var count = Physics.RaycastNonAlloc(origin, Vector3.down, GroundHits,
                FollowGroundProbeLift + skin + maxDrop, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var found = false;
            var nearest = default(RaycastHit);
            for (var i = 0; i < count; i++)
            {
                var hit = GroundHits[i];
                GroundHits[i] = default;
                // 다른 유닛의 몸(머리 위 등)은 땅으로 보지 않는다.
                if (hit.collider == null || hit.transform.IsChildOf(transform) || (found && hit.distance >= nearest.distance)
                    || hit.collider.GetComponentInParent<UnitLink>() != null)
                {
                    continue;
                }

                nearest = hit;
                found = true;
            }

            if (!found || nearest.normal.y < Mathf.Cos(controller.slopeLimit * Mathf.Deg2Rad) - 1e-4f)
            {
                return false;
            }

            // 발과 땅 사이(접촉 여유 포함). 이미 땅 위면 움직이지 않는다.
            var gap = foot.y - nearest.point.y;
            if (gap > skin + FollowGroundTolerance)
            {
                flags |= controller.Move(Vector3.down * gap);
            }

            return true;
        }

        /// <summary>
        /// 땅에서 걷는 Move 한 번. 컨트롤러(PhysX)는 Move마다 캡슐을 stepOffset만큼 들어 올린 채 옆으로 옮기는데, 그때 캡슐 아래 반구가
        /// stepOffset보다 높은 턱의 윗모서리에 얹힐 수 있다. 턱 면을 정면으로 밀 때는 컨트롤러가 스스로 취소하지만, 면을 따라 미끄러지다
        /// 상자의 세로 모서리 근처에 오면 취소하지 않아 프레임마다 조금씩 올라간다(#165: 대각선으로만 오르던 0.6m 턱).
        /// 그래서 옮긴 뒤 올라갔으면 발 받침(캡슐 아래 반구가 얹힌 곳)의 높이를 옮기기 전과 견준다(ExceedsStepLimit).
        /// 받침이 여럿이면 옮기기 전은 가장 낮은 것, 옮긴 뒤는 가장 높은 것으로 견준다(땅에 선 채 반구 밑으로 들어온 턱 꼭짓점을 받침으로 치지 않는다).
        /// 한도를 넘었으면 되돌리고 차례로 다시 해 본다: 반으로 나눠서(splits번까지) → stepOffset을 0으로 두고(올라서지 않는 이동).
        /// 그러면 높은 턱은 벽처럼 막고 그 면을 따라 미끄러진다.
        /// 계단은 받침이 한 단씩(stepOffset 이하) 올라가므로 그대로 오른다. 공중에서 턱 모서리에 내려앉은 뒤에는 그 모서리가 받침이라 계속 밀고 올라간다.
        /// 수평으로 움직이지 않거나, 옮기기 전의 받침을 찾지 못하면(견줄 것이 없다) 보통 Move와 같다.
        /// </summary>
        private CollisionFlags MoveLimitingStepUp(Vector3 move, int splits)
        {
            if (new Vector2(move.x, move.z).sqrMagnitude < FollowGroundMinStep * FollowGroundMinStep
                || !TryGetSupportHeight(out var supportBefore, out _))
            {
                return controller.Move(move);
            }

            var before = transform.position;
            var flags = controller.Move(move);
            if (!ExceedsStepLimit(before, supportBefore))
            {
                return flags;
            }

            Rewind(before);
            if (splits > 0)
            {
                var half = move * 0.5f;
                flags = MoveLimitingStepUp(half, splits - 1);
                if (controller.enabled)
                {
                    flags |= MoveLimitingStepUp(half, splits - 1);
                }

                return flags;
            }

            flags = MoveWithoutStepUp(move);
            if (!ExceedsStepLimit(before, supportBefore))
            {
                return flags;
            }

            // 올라서지 않는 이동으로도 넘으면(시험에서는 나오지 않았다) 수평으로는 움직이지 않는다. 세로 성분(땅에 붙이기)만 옮겨 접지를 잇는다.
            Rewind(before);
            return controller.Move(new Vector3(0f, move.y, 0f));
        }

        // 방금 Move가 턱 오르기 한도를 넘었는지: 올라갔고, 발 받침이 옮기기 전보다 stepOffset + StepLimitMargin 넘게 높아졌다.
        // 올라갔는데 받침을 찾지 못하면 반구 옆구리로 모서리에 걸친 것이라 넘은 것으로 본다. 컨트롤러가 꺼졌으면 넘지 않은 것으로 본다(더 옮기지 않는다).
        private bool ExceedsStepLimit(Vector3 before, float supportBefore)
        {
            if (!controller.enabled || transform.position.y - before.y < StepLimitMinRise)
            {
                return false;
            }

            var limit = (controller.stepOffset + StepLimitMargin) * Mathf.Abs(transform.lossyScale.y);
            return !TryGetSupportHeight(out _, out var supportAfter) || supportAfter - supportBefore > limit;
        }

        // Move를 되돌린다. 컨트롤러는 물리 쪽 위치를 따로 들고 있어 transform을 옮긴 뒤 맞춰 줘야 한다.
        private void Rewind(Vector3 position)
        {
            transform.position = position;
            Physics.SyncTransforms();
        }

        // stepOffset을 잠깐 0으로 두고 옮긴다(턱에 올라서지 않는다).
        private CollisionFlags MoveWithoutStepUp(Vector3 move)
        {
            suppressedStepOffset = controller.stepOffset;
            controller.stepOffset = 0f;
            try
            {
                return controller.Move(move);
            }
            finally
            {
                controller.stepOffset = suppressedStepOffset;
                suppressedStepOffset = -1f;
            }
        }

        /// <summary>
        /// 발 받침의 높이: 캡슐 아래 반구가 얹혀 있는 점의 Y. 평지에서는 땅 높이, 턱 모서리에 걸쳐 섰으면 그 모서리 높이다.
        /// 컨트롤러는 아래로 접촉 여유(skinWidth)만큼 떠서 멈추므로, 아래 반구와 같은 공을 조금 위에서 내려 접촉 여유 + SupportProbeReach 안에서
        /// 닿는 점들을 찾는다(콜라이더마다 하나). 그중 가장 낮은 것과 가장 높은 것을 돌려준다. 받침이 하나면 둘이 같다.
        /// 자기 몸(자식 포함)과 트리거, 옆에 스친 벽은 보지 않는다. 발밑 가까이에 받침이 없으면(공중) false.
        /// 유닛은 크기를 바꾸지 않는다고 보고(lossyScale.y로 높이만 맞춘다) 단순하게 계산한다.
        /// </summary>
        private bool TryGetSupportHeight(out float lowest, out float highest)
        {
            var scale = Mathf.Abs(transform.lossyScale.y);
            var radius = Mathf.Max(0.01f, controller.radius - SupportProbeShrink) * scale;
            var sphereCenter = transform.TransformPoint(controller.center)
                - Vector3.up * (Mathf.Max(0f, controller.height * 0.5f - controller.radius) * scale);
            var count = Physics.SphereCastNonAlloc(sphereCenter + Vector3.up * SupportProbeLift, radius, Vector3.down,
                SupportHits, SupportProbeLift + controller.skinWidth * scale + SupportProbeReach,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            lowest = float.PositiveInfinity;
            highest = float.NegativeInfinity;
            for (var i = 0; i < count; i++)
            {
                var hit = SupportHits[i];
                SupportHits[i] = default;

                // 처음부터 겹쳐 있던 것은 거리 0, 점 (0,0,0)으로 온다. 받침이 아니다.
                if (hit.collider == null || hit.distance <= 0f || hit.normal.y < SupportMinNormalY
                    || hit.transform.IsChildOf(transform))
                {
                    continue;
                }

                lowest = Mathf.Min(lowest, hit.point.y);
                highest = Mathf.Max(highest, hit.point.y);
            }

            return lowest <= highest;
        }

        // 수평 이동 길이를 maxSubstepDistance 이하 조각으로 나눌 횟수. 1 이상 maxSubstepsPerStep 이하.
        private int SubstepCount(float horizontalLength)
        {
            if (maxSubstepDistance <= 0f || horizontalLength <= maxSubstepDistance)
            {
                return 1;
            }

            return Mathf.Clamp(Mathf.CeilToInt(horizontalLength / maxSubstepDistance), 1, Mathf.Max(1, maxSubstepsPerStep));
        }

        private void CaptureStandingShape()
        {
            if (standingShapeCaptured || controller == null)
            {
                return;
            }

            standingShapeCaptured = true;

            // 컨트롤러는 바닥에서 접촉 여유(skinWidth)만큼 떠서 멈춘다(#224). 캡슐 바닥을 그만큼 올려 두면
            // 오브젝트 원점이 실제 바닥에 온다. 그래서 원점 기준인 보이는 몸, 머리 판정, 눈높이, 머리 위 표시가 프리팹 값대로 바닥에 선다.
            // 꼭대기는 프리팹에 적힌 높이 그대로 두고(#233) 높이를 접촉 여유만큼 줄인다. 그래야 몸 판정이 머리 위 빈 곳까지 늘지 않는다.
            // 프리팹에는 캡슐 바닥을 원점(center.y = height / 2)에 두고 만든다. 한 번만 바꾼다(풀에서 다시 꺼내도 그대로).
            var skin = controller.skinWidth;
            controller.height -= skin;
            controller.center += Vector3.up * (skin * 0.5f);
            standingHeight = controller.height;
            standingCenter = controller.center;
        }

        // 앉은 캡슐의 꼭대기가 원점에서 crouchHeight에 오는 높이(서 있을 때와 같이 캡슐 바닥은 원점에서 접촉 여유 위다, #233).
        private float CrouchedHeight()
        {
            var bottom = standingCenter.y - standingHeight * 0.5f;
            var min = Mathf.Min(controller.radius * 2f, standingHeight);
            return Mathf.Clamp(crouchHeight - bottom, min, standingHeight);
        }

        // 발 위치(캡슐 바닥)를 그대로 두고 높이만 바꾼다. 바뀔 때만 건드린다.
        private void ApplyCrouchShape(bool crouched)
        {
            if (crouched == controllerCrouched)
            {
                return;
            }

            controllerCrouched = crouched;
            var height = crouched ? CrouchedHeight() : standingHeight;
            var bottom = standingCenter.y - standingHeight * 0.5f;
            controller.height = height;
            controller.center = new Vector3(standingCenter.x, bottom + height * 0.5f, standingCenter.z);
        }

        /// <summary>
        /// 지금 자리에서 서 있는 높이로 펼 공간이 있는지. 앉은 캡슐의 위쪽 반구에서 선 캡슐의 위쪽 반구(접촉 여유만큼 더)까지를
        /// 조금 가는 캡슐로 살핀다. 자기 몸(자식 포함)의 콜라이더와 트리거는 보지 않는다.
        /// 유닛은 크기를 바꾸지 않는다고 보고(lossyScale.y로 높이만 맞춘다) 단순하게 계산한다.
        /// </summary>
        private bool HasHeadroom()
        {
            var radius = controller.radius;
            var bottom = standingCenter - Vector3.up * (standingHeight * 0.5f);
            var from = bottom + Vector3.up * (CrouchedHeight() - radius);
            var to = bottom + Vector3.up * (standingHeight - radius + controller.skinWidth);
            if (to.y <= from.y)
            {
                return true;
            }

            var scale = transform.lossyScale.y;
            var probeRadius = Mathf.Max(0.01f, radius - HeadroomSideMargin) * Mathf.Abs(scale);
            var count = Physics.OverlapCapsuleNonAlloc(transform.TransformPoint(from), transform.TransformPoint(to),
                probeRadius, HeadroomHits, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            var blocked = false;
            for (var i = 0; i < count; i++)
            {
                var hit = HeadroomHits[i];
                if (hit != null && !hit.transform.IsChildOf(transform))
                {
                    blocked = true;
                }

                // 다 본 칸은 비운다(지워진 콜라이더를 붙잡아 두지 않게).
                HeadroomHits[i] = null;
            }

            return !blocked;
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (!collectingHits || Mathf.Abs(hit.normal.y) >= WallNormalMaxY)
            {
                return;
            }

            // 캡슐 바닥에서 stepOffset 높이 안에 닿은 면은 컨트롤러가 올라설 수 있는 턱이므로 벽으로 보지 않는다.
            // 유닛은 크기를 바꾸지 않는다고 보고(lossyScale.y로 높이만 맞춘다) 단순하게 계산한다.
            var bottom = transform.TransformPoint(controller.center).y
                - controller.height * 0.5f * transform.lossyScale.y;
            var stepOffset = suppressedStepOffset >= 0f ? suppressedStepOffset : controller.stepOffset;
            if (hit.point.y <= bottom + stepOffset)
            {
                return;
            }

            if (IsAboveHead(hit.point.y, bottom, controller.height * Mathf.Abs(transform.lossyScale.y),
                controller.skinWidth * Mathf.Abs(transform.lossyScale.y)))
            {
                return;
            }

            var flat = new Vector3(hit.normal.x, 0f, hit.normal.z);
            if (flat.sqrMagnitude < 1e-6f)
            {
                return;
            }

            wallNormals.Add(flat.normalized);
        }

        /// <summary>
        /// 닿은 점이 캡슐 꼭대기(접촉 여유 포함)보다 위인지(#98). 그런 면은 벽으로 보지 않는다.
        /// 컨트롤러는 옆으로 가기 전에 stepOffset만큼 몸을 들어 올려 보는데, 머리 위 틈이 stepOffset보다 좁은 낮은 통로 입구에서는
        /// 들어 올린 몸이 천장의 앞 모서리에 닿는다(제자리 높이에서는 닿지 않는 곳이다). 이걸 벽으로 보면 매 스텝 속도가 0이 되어
        /// 입구에서 멈칫거리다 들어간다.
        /// </summary>
        internal static bool IsAboveHead(float hitY, float bottomY, float height, float skinWidth)
        {
            return hitY > bottomY + height + skinWidth;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsPositiveFinite(float value)
        {
            return value > 0f && !float.IsInfinity(value);
        }
    }
}
