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
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class UnitMotorDriver : MonoBehaviour
    {
        [Tooltip("Initialize를 부르지 않았을 때 Awake에서 이동 수치를 가져올 유닛 데이터. 비우면 MotorSettings.Default.")]
        [SerializeField] private UnitDefinitionAsset definition;

        [Tooltip("땅에 있을 때 매 스텝 아래로 붙이는 최소 거리(m). 경사·계단에서 접지가 끊기지 않게 한다.")]
        [SerializeField, Min(0f)] private float groundSnapDistance = 0.1f;

        private CharacterController controller;
        private MotorSettings settings;
        private MotorState state;
        private MoveIntent intent;
        private Vector3 pendingDisplacement;

        // 이 드라이버의 Move 한 번 동안 부딪힌 벽의 법선. 매 프레임 비우고 다시 쓴다.
        private readonly List<Vector3> wallNormals = new List<Vector3>(4);
        private bool collectingHits;

        // 법선의 Y 절댓값이 이보다 작으면 벽으로 본다(약 45도보다 가파른 면). 바닥·천장은 제외한다.
        private const float WallNormalMaxY = 0.7f;

        /// <summary>상태 효과용 최고 속도 배율. 기본 1.</summary>
        public float SpeedMultiplier { get; set; } = 1f;

        public Vector3 Velocity => state.Velocity.ToUnity();

        public bool IsGrounded => state.IsGrounded;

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
        /// 순간이동(부활 등) 직후에 불러 이전 낙하·이동 속도가 이어지지 않게 한다. 이동 의도는 그대로 둔다.
        /// </summary>
        public void ResetMotion()
        {
            state = default;
            pendingDisplacement = Vector3.zero;
        }

        /// <summary>
        /// 다음 스텝 이동에 더할 바깥 이동(유닛끼리 밀어내기, 컨베이어 등). 여러 번 부르면 합쳐진다.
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

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            if (settings == null)
            {
                settings = definition != null ? definition.ToDefinition().Movement : MotorSettings.Default;
            }
        }

        private void Update()
        {
            Step(Time.deltaTime);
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

            // 꺼진 컨트롤러로 Move하면 경고가 난다. 멈춰 있는 동안의 바깥 이동(진행 중이던 밀어내기 등)은 버린다.
            if (!controller.enabled)
            {
                pendingDisplacement = Vector3.zero;
                return;
            }

            state = UnitMotor.Step(state, intent, settings, new GroundInfo(controller.isGrounded), dt,
                SpeedMultiplier);

            var velocity = state.Velocity.ToUnity();
            var external = pendingDisplacement;
            pendingDisplacement = Vector3.zero;

            var own = velocity * dt;
            var displacement = own + external;
            if (state.IsGrounded && external.y <= 0f)
            {
                // 내리막에서 떨어지지 않도록 자기 수평 이동 거리 이상 아래로 붙인다(45도 경사까지).
                // 바깥 이동은 넣지 않는다. 밀려서 턱을 넘을 때 한 번에 떨어지지 않게 하고, 위로 밀릴 때는 붙이지 않는다.
                var horizontalStep = new Vector2(own.x, own.z).magnitude;
                displacement.y -= Mathf.Max(groundSnapDistance, horizontalStep);
            }

            wallNormals.Clear();
            collectingHits = true;
            var flags = controller.Move(displacement);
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

            state = new MotorState(velocity.ToNumerics(), state.IsGrounded);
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
            if (hit.point.y <= bottom + controller.stepOffset)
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

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
