using Game.Core;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 화면 중앙의 임시 조준점(#134). 가운데 점과 상하좌우 네 선을 OnGUI로 그린다. 규칙은 바꾸지 않는다.
    /// 네 선은 다음 발의 탄 퍼짐(PlayerWeapon.View의 CurrentSpread)만큼 벌어진다. 퍼짐 원뿔이 화면에 닿는 반지름에 맞춘다(SpreadGap).
    /// 숨기는 때: 무기(PlayerWeapon)가 꺼졌을 때(판이 끝나면 EmberPlayer가 끈다), 무기 상태(View)가 없을 때,
    /// 주인 유닛(같은 오브젝트의 UnitLink.View, 무기의 주인과 같다)이 살아 있지 않을 때(쓰러짐).
    /// 모양과 크기는 임시 값이다. HUD(#36)와는 따로다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerWeapon))]
    public sealed class PlayerCrosshair : MonoBehaviour
    {
        [Tooltip("조준 카메라. 퍼짐 각도를 화면 픽셀로 바꿀 때 세로 시야각을 쓴다. 비우면 Camera.main.")]
        [SerializeField] private Camera viewCamera;

        [Tooltip("색. 임시 값.")]
        [SerializeField] private Color color = Color.white;

        [Tooltip("가운데 점의 한 변, 픽셀. 0이면 그리지 않는다. 임시 값.")]
        [SerializeField, Min(0f)] private float dotSize = 2f;

        [Tooltip("네 선의 길이, 픽셀. 임시 값.")]
        [SerializeField, Min(0f)] private float lineLength = 8f;

        [Tooltip("선 굵기, 픽셀. 임시 값.")]
        [SerializeField, Min(0f)] private float thickness = 2f;

        [Tooltip("퍼짐이 0일 때 중앙에서 선 안쪽 끝까지의 거리, 픽셀. 임시 값.")]
        [SerializeField, Min(0f)] private float baseGap = 4f;

        // 탄 퍼짐이 이 각도를 넘으면 이 각도로 본다(tan이 무한히 커지지 않게).
        private const float MaxSpreadDegrees = 89f;

        private PlayerWeapon weapon;
        private UnitLink link;

        // Awake가 불리지 않는 경우(에디트 모드 테스트)에도 쓸 수 있게 처음 쓸 때 찾는다.
        private PlayerWeapon Weapon => weapon != null ? weapon : weapon = GetComponent<PlayerWeapon>();

        private UnitLink Link => link != null ? link : link = GetComponent<UnitLink>();

        /// <summary>조준점을 그리는지. 무기가 켜져 있고, 무기 상태가 있고, 주인이 살아 있을 때만.</summary>
        internal bool IsVisible
        {
            get
            {
                var currentWeapon = Weapon;
                if (currentWeapon == null || !currentWeapon.enabled)
                {
                    return false;
                }

                var owner = Link != null ? Link.View : null;
                return currentWeapon.View != null && owner != null && owner.State == UnitLifeState.Alive && !owner.IsRemoved;
            }
        }

        /// <summary>지금 중앙에서 선 안쪽 끝까지의 거리, 픽셀. 화면 높이 screenHeight 기준. 무기 상태가 없으면 baseGap.</summary>
        internal float CurrentGap(float screenHeight)
        {
            var view = Weapon != null ? Weapon.View : null;
            if (view == null)
            {
                return baseGap;
            }

            var cam = viewCamera != null ? viewCamera : Camera.main;
            var fov = cam != null ? cam.fieldOfView : 0f;
            return SpreadGap(view.CurrentSpread, fov, screenHeight, baseGap);
        }

        /// <summary>
        /// 탄 퍼짐 spreadDegrees(조준선에서 벗어나는 최대 각도)가 화면에 닿는 반지름에 baseGap을 더한 거리, 픽셀.
        /// 반지름 = tan(퍼짐) / tan(세로 시야각 / 2) × (화면 높이 / 2). 퍼짐이 0 이하이거나 시야각을 모르면(0 이하) baseGap.
        /// </summary>
        internal static float SpreadGap(float spreadDegrees, float verticalFovDegrees, float screenHeight, float baseGap)
        {
            if (!(spreadDegrees > 0f) || !(verticalFovDegrees > 0f) || !(screenHeight > 0f))
            {
                return baseGap;
            }

            var spread = Mathf.Min(spreadDegrees, MaxSpreadDegrees) * Mathf.Deg2Rad;
            var halfFov = Mathf.Min(verticalFovDegrees, 179f) * 0.5f * Mathf.Deg2Rad;
            return baseGap + Mathf.Tan(spread) / Mathf.Tan(halfFov) * (screenHeight * 0.5f);
        }

        private void Awake()
        {
            weapon = GetComponent<PlayerWeapon>();
            link = GetComponent<UnitLink>();
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || !IsVisible)
            {
                return;
            }

            var center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            var gap = CurrentGap(Screen.height);
            var halfThickness = thickness * 0.5f;
            var previousColor = GUI.color;
            GUI.color = color;
            var texture = Texture2D.whiteTexture;

            if (dotSize > 0f)
            {
                GUI.DrawTexture(new Rect(center.x - dotSize * 0.5f, center.y - dotSize * 0.5f, dotSize, dotSize), texture);
            }

            if (lineLength > 0f && thickness > 0f)
            {
                // 위, 아래, 왼쪽, 오른쪽. GUI 좌표는 y가 아래로 커진다.
                GUI.DrawTexture(new Rect(center.x - halfThickness, center.y - gap - lineLength, thickness, lineLength), texture);
                GUI.DrawTexture(new Rect(center.x - halfThickness, center.y + gap, thickness, lineLength), texture);
                GUI.DrawTexture(new Rect(center.x - gap - lineLength, center.y - halfThickness, lineLength, thickness), texture);
                GUI.DrawTexture(new Rect(center.x + gap, center.y - halfThickness, lineLength, thickness), texture);
            }

            GUI.color = previousColor;
        }
    }
}
