using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 뿔 들이받기로 돌진하는 동안 내 화면을 줌아웃 3인칭(ThirdPersonZoomView)으로 바꿔 엠버 몸의 돌진 동작을 보인다(#246).
    /// 돌진 중인 프레임마다 settings로 요청할 뿐이다. 돌진이 끝나면(끝까지 감, 벽, 쓰러짐, 새 판) 요청이 끊겨 settings.hold 뒤 1인칭으로 돌아온다.
    /// 내 화면의 표시일 뿐 규칙(돌진 거리·시간·피해, 시점 고정, 조준)은 바꾸지 않는다. 돌진 중에는 시점이 돌진 방향에 고정돼(ChargeLookLock)
    /// 카메라도 그 방향 뒤에 선다. 내 캐릭터(PlayerLocality.IsLocalPlayer)일 때만 요청한다. 남의 엠버가 돌진해도 내 화면은 바뀌지 않는다.
    /// </summary>
    [DefaultExecutionOrder(900)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(EmberKitDriver), typeof(PlayerLocality))]
    public sealed class ChargeThirdPersonView : MonoBehaviour
    {
        /// <summary>ThirdPersonZoomView.Request의 우선순위.</summary>
        public const int Priority = 0;

        [Tooltip("줌아웃 3인칭. 비우면 같은 오브젝트에서 찾는다.")]
        [SerializeField] private ThirdPersonZoomView zoom;

        [SerializeField] private ThirdPersonZoomSettings settings = ThirdPersonZoomSettings.Default;

        private EmberKitDriver driver;
        private PlayerLocality locality;

        /// <summary>수치.</summary>
        public ThirdPersonZoomSettings Settings => settings;

        /// <summary>줌아웃 3인칭.</summary>
        public ThirdPersonZoomView Zoom => zoom != null ? zoom : zoom = GetComponent<ThirdPersonZoomView>();

        private void LateUpdate()
        {
            Step();
        }

        /// <summary>돌진 중이면 이번 프레임 3인칭을 요청한다. LateUpdate가 부른다. 테스트에서 직접 부를 수 있게 internal로 둔다.</summary>
        internal void Step()
        {
            if (driver == null)
            {
                driver = GetComponent<EmberKitDriver>();
            }

            if (locality == null)
            {
                locality = GetComponent<PlayerLocality>();
            }

            // 내 화면은 내 캐릭터의 돌진만 따른다(엠버가 여럿이어도 오브젝트마다 PlayerLocality로 정한다).
            if (locality == null || !locality.IsLocalPlayer)
            {
                return;
            }

            var kit = driver != null && driver.enabled && driver.gameObject.activeInHierarchy ? driver.View : null;
            if (kit != null && kit.IsCharging && Zoom != null)
            {
                Zoom.Request(settings, Priority);
            }
        }
    }
}
