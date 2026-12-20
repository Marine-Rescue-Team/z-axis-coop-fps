using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 재장전에서 버린 탄창(#263). 프리팹 맨 위에 Rigidbody, 콜라이더와 함께 붙인다. 표시 전용이다.
    /// 켜지면 holdTime 동안 물리로 떨어져 바닥에 놓여 있다가, shrinkTime 동안 크기를 0으로 줄이며 사라지고 스스로 파괴된다.
    /// <list type="bullet">
    /// <item>사격·돌진·접지 판정: 프리팹의 레이어를 Ignore Raycast로 둔다. 이 판정들은 Physics.DefaultRaycastLayers로 보므로 탄창을 보지 않는다.</item>
    /// <item>이동: 플레이어와 적은 모두 CharacterController로 움직이는데 지형과 같은 레이어(Default)라 레이어로는 가를 수 없다.
    /// 그래서 켜질 때 씬의 CharacterController 모두와 충돌을 끈다(Physics.IgnoreCollision). 탄창은 지형(그 밖의 콜라이더)과만 부딪친다.
    /// 그 뒤에 새로 생긴 캐릭터와 부딪치면(OnCollisionEnter) 그때 끈다.</item>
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

        private void Awake()
        {
            ownCollider = GetComponentInChildren<Collider>();
            if (ownCollider == null)
            {
                return;
            }

            foreach (var controller in FindObjectsByType<CharacterController>(FindObjectsSortMode.None))
            {
                Physics.IgnoreCollision(ownCollider, controller, true);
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
