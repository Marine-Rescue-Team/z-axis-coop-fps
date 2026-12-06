using Game.Core;
using Game.Data;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// UnitMotor의 계산 결과를 CharacterController로 옮겨 벽·바닥 충돌을 푸는 얇은 연결부.
    /// 두뇌(플레이어 입력, AI)는 SetIntent로 의도만 넣는다. 이동 규칙은 여기가 아니라 UnitMotor에 있다.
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

        /// <summary>다음 스텝 이동에 더할 바깥 이동(유닛끼리 밀어내기, 컨베이어 등). 여러 번 부르면 합쳐진다.</summary>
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
            var dt = Time.deltaTime;
            if (dt <= 0f)
            {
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

            var before = transform.position;
            var flags = controller.Move(displacement);
            var moved = transform.position - before;

            if ((flags & CollisionFlags.Above) != 0 && velocity.y > 0f)
            {
                velocity.y = 0f;
            }

            if ((flags & CollisionFlags.Sides) != 0)
            {
                // 벽에 막힌 만큼 수평 속도를 실제로 간 만큼으로 줄인다. 축마다 0 쪽으로만 줄이고 늘리거나 뒤집지 않는다.
                velocity.x = ReduceToward(velocity.x, (moved.x - external.x) / dt);
                velocity.z = ReduceToward(velocity.z, (moved.z - external.z) / dt);
            }

            state = new MotorState(velocity.ToNumerics(), state.IsGrounded);
        }

        /// <summary>current를 achieved 쪽으로 줄인다. 결과는 0과 current 사이다.</summary>
        private static float ReduceToward(float current, float achieved)
        {
            if (current > 0f)
            {
                return Mathf.Clamp(achieved, 0f, current);
            }

            if (current < 0f)
            {
                return Mathf.Clamp(achieved, current, 0f);
            }

            return 0f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
