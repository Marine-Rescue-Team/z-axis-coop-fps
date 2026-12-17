using System.Collections.Generic;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 뿔 들이받기로 돌진하는 동안 내 화면을 3인칭으로 바꿔 엠버 몸의 돌진 동작을 보이고, 끝나면 1인칭으로 되돌린다(#246).
    /// 내 화면의 표시일 뿐 규칙(돌진 거리·시간·피해, 시점 고정, 조준)은 바꾸지 않는다. 다른 플레이어는 원래 내 몸을 3인칭으로 본다.
    /// <para>
    /// 매 프레임(LateUpdate) EmberKitDriver.View의 IsCharging을 읽어 진행(ChargeViewBlend)을 돌리고, 3인칭 차례면
    /// ThirdPersonViewRig.Request로 그 프레임의 카메라 자리를 넘긴다. 요청하지 않은 프레임은 1인칭이라,
    /// 돌진이 어떻게 끝나든(끝까지 감, 벽, 쓰러짐, 새 판) 이 컴포넌트·드라이버·오브젝트가 꺼지든 1인칭으로 돌아온다.
    /// </para>
    /// <para>
    /// 카메라: 1인칭 카메라(눈) 자리에서 끝 자리(몸이 보는 수평 방향 기준 뒤·위·옆, settings) 쪽으로 물러난다. 방향은 1인칭 카메라 방향에서
    /// 조금 더 내려다본다. 돌진 중에는 시점이 돌진 방향에 고정돼(ChargeLookLock) 카메라도 그 방향을 따르고, 돌아오는 동안 마우스로 돌린
    /// 시점도 그대로 따른다. 그래서 1인칭으로 돌아온 프레임의 방향이 그 프레임의 1인칭 시점과 같다.
    /// </para>
    /// <para>
    /// 바꿈을 숨기는 방법: 1인칭 팔·무기와 3인칭 몸은 같은 프레임(ThirdPersonViewRig.Apply)에 함께 바뀐다. 3인칭으로 그리는 모든 프레임의
    /// 카메라는 눈에서 swapDistance 이상 떨어진 몸 밖이다(눈 자리 = 머리 속에서 3인칭으로 그리지 않는다). 그래서 바꾸는 프레임은 눈에서 몸 밖으로
    /// 한 번에 옮기는 컷이고, 그 뒤로는 끝 자리까지 부드럽게 물러난다. 돌아올 때는 거꾸로다.
    /// </para>
    /// <para>
    /// 벽·지형: 눈에서 카메라 쪽으로 구(collisionRadius)를 쓸어 막히면 그 앞까지 당긴다. 내 몸의 콜라이더, 트리거, 다른 유닛(CharacterController),
    /// 움직이는 Rigidbody(부서진 상자 조각)는 막지 않는 것으로 본다. 당긴 거리가 swapDistance보다 짧으면(등 뒤가 바로 벽) 몸에 너무 가까우므로
    /// 1인칭으로 두고, 이번 돌진의 3인칭 보기를 거기서 끝낸다(새 돌진까지 다시 3인칭이 되지 않아, 오가며 깜박이지 않는다).
    /// </para>
    /// 다른 3인칭 요청(개발용 DevThirdPersonView, 우선순위가 높다)이 있으면 그쪽이 화면을 쓴다.
    /// 시점 고정(ChargeLookLock)과 시점(PlayerLook)의 눈높이 옮기기가 끝난 뒤, ThirdPersonViewRig보다 먼저 돈다.
    /// </summary>
    [DefaultExecutionOrder(900)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(EmberKitDriver))]
    public sealed class ChargeThirdPersonView : MonoBehaviour
    {
        /// <summary>ThirdPersonViewRig.Request의 우선순위.</summary>
        public const int Priority = 0;

        [Tooltip("화면을 바꾸는 곳. 비우면 같은 오브젝트에서 찾는다.")]
        [SerializeField] private ThirdPersonViewRig rig;

        [Tooltip("카메라를 막는 층.")]
        [SerializeField] private LayerMask obstacleMask = ~0;

        [SerializeField] private ChargeViewSettings settings = ChargeViewSettings.Default;

        private readonly RaycastHit[] hits = new RaycastHit[16];
        private readonly HashSet<Collider> ownColliders = new HashSet<Collider>();
        private EmberKitDriver driver;
        private ChargeViewBlend blend;
        private bool wasCharging;
        private bool blocked;

        /// <summary>진행. 테스트와 확인용.</summary>
        internal ChargeViewBlend Blend => blend ??= new ChargeViewBlend(settings);

        /// <summary>수치.</summary>
        public ChargeViewSettings Settings => settings;

        /// <summary>진행, 0~1(0이면 1인칭). 확인용.</summary>
        public float Progress => Blend.Progress;

        /// <summary>마지막 Step에서 3인칭을 요청했는지.</summary>
        public bool IsRequesting { get; private set; }

        /// <summary>마지막 Step에서 벽에 막혀 당긴 뒤의 카메라 거리, m(요청하지 않았으면 0).</summary>
        public float LastDistance { get; private set; }

        private void OnEnable()
        {
            Blend.Reset();
            wasCharging = false;
            blocked = false;
        }

        private void OnDisable()
        {
            IsRequesting = false;
        }

        private void LateUpdate()
        {
            Step(Time.deltaTime);
        }

        /// <summary>한 프레임 진행하고, 3인칭 차례면 요청한다. LateUpdate가 부른다. 테스트에서 직접 부를 수 있게 internal로 둔다.</summary>
        internal void Step(float dt)
        {
            if (driver == null)
            {
                driver = GetComponent<EmberKitDriver>();
            }

            if (rig == null)
            {
                rig = GetComponent<ThirdPersonViewRig>();
            }

            var kit = driver != null && driver.enabled && driver.gameObject.activeInHierarchy ? driver.View : null;
            var charging = kit != null && kit.IsCharging;
            // 새 돌진이 시작되면 막혀 있던 것을 잊는다.
            if (charging && !wasCharging)
            {
                blocked = false;
            }

            wasCharging = charging;
            Blend.Step(dt, charging);
            IsRequesting = false;
            LastDistance = 0f;
            if (!Blend.IsOut)
            {
                blocked = false;
                return;
            }

            if (blocked || rig == null || !rig.enabled || !rig.gameObject.activeInHierarchy || rig.FirstPersonCamera == null)
            {
                return;
            }

            var eye = rig.FirstPersonCamera.transform;
            var eased = Blend.Eased;
            ChargeViewBlend.Aim(settings, eye.rotation, eased, out var direction, out var rotation);
            var distance = Clear(eye.position, direction, Blend.Distance);
            if (distance < Mathf.Min(settings.swapDistance, settings.Offset.magnitude) - 1e-4f)
            {
                // 한 번 막히면 이번 돌진이 끝날 때까지(진행이 0이 되거나 새 돌진) 1인칭으로 둔다. 1인칭과 3인칭을 오가며 깜박이지 않게.
                blocked = true;
                return;
            }

            IsRequesting = true;
            LastDistance = distance;
            rig.Request(eye.position + direction * distance, rotation, Priority);
        }

        // 눈에서 direction으로 distance만큼 구를 쓸어, 막히면 막힌 곳까지의 거리를 돌려준다. 내 몸과 트리거는 보지 않는다.
        private float Clear(Vector3 origin, Vector3 direction, float distance)
        {
            if (ownColliders.Count == 0)
            {
                foreach (var own in GetComponentsInChildren<Collider>(true))
                {
                    ownColliders.Add(own);
                }
            }

            var count = Physics.SphereCastNonAlloc(origin, settings.collisionRadius, direction, hits, distance,
                obstacleMask, QueryTriggerInteraction.Ignore);
            var nearest = distance;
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
