using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 뿔 들이받기로 돌진하는 동안 시점을 돌진 방향에 고정한다(#157). 시점 입력은 돌진이 끝날 때까지 먹지 않는다.
    /// 잠그고 푸는 이벤트를 쓰지 않는다. 매 프레임 스킬 상태(EmberKitDriver.View)의 IsCharging을 읽어 참이면 PlayerLook.HoldLook을 부르고, 아니면 아무것도 하지
    /// 않는다. 그래서 돌진이 어떻게 끝나든(끝까지 감, 벽, 쓰러짐·제거, 새 판, 이 컴포넌트나 오브젝트가 꺼짐) 다음 프레임에 풀린다.
    /// EmberKitDriver가 꺼져 있으면(판이 끝나 스킬 시간이 멈춤) 돌진 상태가 남아 있어도 고정하지 않는다.
    /// 보기(PlayerLook, -20)보다 먼저 돌아 이번 프레임의 시점에 반영된다. 돌진은 스킬 입력(-15)에서 시작하므로 고정은 그 다음 프레임부터다.
    /// </summary>
    [DefaultExecutionOrder(-25)]
    [RequireComponent(typeof(EmberKitDriver))]
    public sealed class ChargeLookLock : MonoBehaviour
    {
        [Tooltip("고정할 시점. 비우면 같은 오브젝트에서 찾는다.")]
        [SerializeField] private PlayerLook look;

        [Tooltip("돌진이 시작되고 시점이 돌진 방향에 닿기까지 걸리는 시간, 초. 0이면 바로 돌린다. 임시 값(#157).")]
        [SerializeField, Min(0f)] private float turnTime = 0.08f;

        [Tooltip("켜면 위아래 시점도 수평으로 돌린다. 끄면 좌우만 돌진 방향에 맞추고 위아래는 그대로 둔다(입력은 똑같이 막는다).")]
        [SerializeField] private bool levelPitch = true;

        private EmberKitDriver driver;

        private void Update()
        {
            Request();
        }

        /// <summary>돌진 중이면 이번 프레임의 시점 고정을 요청한다. Update가 부른다. 테스트에서 직접 부를 수 있게 internal로 둔다.</summary>
        internal void Request()
        {
            // Awake가 돌지 않은 경우(에디트 모드 테스트)에도 쓸 수 있게 여기서 찾는다.
            if (driver == null)
            {
                driver = GetComponent<EmberKitDriver>();
            }

            if (look == null)
            {
                look = GetComponent<PlayerLook>();
            }

            if (driver == null || look == null || !driver.enabled || !driver.gameObject.activeInHierarchy)
            {
                return;
            }

            var kit = driver.View;
            if (kit == null || !kit.IsCharging)
            {
                return;
            }

            look.HoldLook(kit.ChargeDirection, turnTime, levelPitch);
        }
    }
}
