using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 재장전에서 버린 탄창(#263). 프리팹 맨 위에 Rigidbody, 콜라이더와 함께 붙인다. 표시 전용이다.
    /// 켜지면 holdTime 동안 물리로 떨어져 바닥에 놓여 있다가, shrinkTime 동안 크기를 0으로 줄이며 사라지고 스스로 파괴된다.
    /// <list type="bullet">
    /// <item>사격·돌진·접지 판정: 프리팹의 레이어를 Ignore Raycast로 둔다. 이 판정들은 Physics.DefaultRaycastLayers로 보므로 탄창을 보지 않는다.</item>
    /// <item>이동: 플레이어와 적은 모두 CharacterController로 움직이는데 지형과 같은 레이어(Default)라 레이어로는 가를 수 없다.
    /// 그래서 살아 있는 동안 매 프레임 characterScanRadius 안의 CharacterController와 충돌을 끈다(Physics.IgnoreCollision). 탄창은 지형(그 밖의 콜라이더)과만 부딪친다.
    /// 나중에 생기거나 껐다 켠(그러면 무시가 풀린다) 캐릭터도 닿기 전에 잡히도록, 반경은 가장 빠른 캐릭터(돌진 20 m/s)가 긴 프레임(0.1초)에 오는 거리에
    /// 캐릭터 반지름과 탄창 크기를 더한 것보다 크게 둔다. CharacterController.Move는 OnCollisionEnter를 부르지 않으므로 닿은 뒤에 끄는 것으로는 늦다.</item>
    /// <item>떨어질 때 spinOnDrop(탄창 자신의 축 기준 각속도)으로 돌아 길쭉한 탄창이 선 채로 놓이지 않는다.</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class DroppedMagazine : MonoBehaviour
    {
        [Tooltip("초. 떨어져 놓여 있는 시간.")]
        [SerializeField, Min(0f)] private float holdTime = 4f;

        [Tooltip("초. 그 뒤 크기를 줄이며 사라지는 시간. 0이면 유지 시간이 끝나면 바로 사라진다.")]
        [SerializeField, Min(0f)] private float shrinkTime = 0.5f;

        [Tooltip("m. 매 프레임 이 반경 안의 CharacterController와 충돌을 끈다. 가장 빠른 캐릭터가 한 프레임(긴 프레임 포함)에 오는 거리보다 크게 둔다.")]
        [SerializeField, Min(0f)] private float characterScanRadius = 3f;

        [Tooltip("rad/s. 떨어지기 시작할 때의 각속도(탄창 자신의 축 기준). 선 채로 놓이지 않고 쓰러지게 한다.")]
        [SerializeField] private Vector3 spinOnDrop = new Vector3(5f, 0f, 3f);

        private static Collider[] nearby = new Collider[32];
        private Vector3 startScale;
        private bool hasStartScale;
        private float elapsed;
        private Collider ownCollider;

        /// <summary>떨어져 놓여 있는 시간, 초.</summary>
        public float HoldTime => holdTime;

        /// <summary>줄어들며 사라지는 시간, 초.</summary>
        public float ShrinkTime => shrinkTime;

        /// <summary>켜진 뒤 지난 시간, 초. 확인용.</summary>
        public float Elapsed => elapsed;

        /// <summary>CharacterController와 충돌을 끄는 반경, m.</summary>
        public float CharacterScanRadius => characterScanRadius;

        /// <summary>떨어지기 시작할 때의 각속도, rad/s, 탄창 자신의 축 기준.</summary>
        public Vector3 SpinOnDrop => spinOnDrop;

        private void Awake()
        {
            ownCollider = GetComponentInChildren<Collider>();
            var body = GetComponent<Rigidbody>();
            if (body != null && !body.isKinematic)
            {
                body.angularVelocity = transform.rotation * spinOnDrop;
            }

            IgnoreNearbyCharacters();
        }

        /// <summary>반경 안의 CharacterController와 충돌을 끈다. Update가 부르고, 테스트는 직접 부른다.</summary>
        internal void IgnoreNearbyCharacters()
        {
            if (ownCollider == null)
            {
                return;
            }

            var count = Physics.OverlapSphereNonAlloc(transform.position, characterScanRadius, nearby, Physics.AllLayers,
                QueryTriggerInteraction.Ignore);
            while (count == nearby.Length)
            {
                // 가득 찼으면 빠진 콜라이더가 있을 수 있다. 늘려서 다시 모은다.
                nearby = new Collider[nearby.Length * 2];
                count = Physics.OverlapSphereNonAlloc(transform.position, characterScanRadius, nearby, Physics.AllLayers,
                    QueryTriggerInteraction.Ignore);
            }

            for (var i = 0; i < count; i++)
            {
                if (nearby[i] is CharacterController controller && !Physics.GetIgnoreCollision(ownCollider, controller))
                {
                    Physics.IgnoreCollision(ownCollider, controller, true);
                }

                nearby[i] = null;
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (ownCollider != null && collision.collider is CharacterController)
            {
                Physics.IgnoreCollision(ownCollider, collision.collider, true);
            }
        }

        private void Update()
        {
            IgnoreNearbyCharacters();
            Advance(Time.deltaTime);
        }

        /// <summary>시간을 진행한다. Update가 부르고, 테스트는 직접 부른다. 다 사라지면 파괴하고 true.</summary>
        internal bool Advance(float dt)
        {
            if (dt > 0f)
            {
                elapsed += dt;
            }

            var shrink = elapsed - holdTime;
            if (shrink <= 0f)
            {
                return false;
            }

            if (shrink >= shrinkTime)
            {
                if (Application.isPlaying)
                {
                    Destroy(gameObject);
                }
                else
                {
                    DestroyImmediate(gameObject);
                }

                return true;
            }

            if (!hasStartScale)
            {
                // 띄운 쪽이 Instantiate 뒤에 크기를 맞추므로 줄이기 시작할 때의 크기를 기준으로 잡는다.
                hasStartScale = true;
                startScale = transform.localScale;
            }

            var t = shrink / shrinkTime;
            // 처음엔 천천히, 끝에서 빨리 줄어든다(1 - t²).
            transform.localScale = startScale * (1f - t * t);
            return false;
        }
    }
}
