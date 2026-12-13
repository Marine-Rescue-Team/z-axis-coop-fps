using UnityEngine;
using UnityEngine.InputSystem;

namespace Proto
{
    public enum CameraMode { TopDown, Follow, FirstPerson }

    /// <summary>
    /// 클라이언트 카메라. V 키로 탑뷰 → 3인칭 추적 → 1인칭 순서로 바꾼다.
    /// - 탑뷰: 맵 전체가 보이는 고정 시점. 마우스 위치로 조준
    /// - 3인칭: 내 캐릭터 뒤 위에서 따라감. 오른쪽 버튼을 누른 채 마우스로 회전, 마우스 위치로 조준
    /// - 1인칭: 눈높이. 마우스로 시점 회전(커서 잠금), 화면 가운데로 조준. Esc로 커서 풀기
    /// 이동은 항상 카메라가 보는 방향 기준이다.
    /// </summary>
    public class ProtoCamera : MonoBehaviour
    {
        public static CameraMode Mode { get; private set; } = CameraMode.TopDown;
        public static float Yaw { get; private set; }
        static float pitch;

        static readonly Vector3 TopDownPosition = new Vector3(0f, 45f, -50f);
        static readonly Quaternion TopDownRotation = Quaternion.Euler(45f, 0f, 0f);

        public static string ModeName => Mode switch
        {
            CameraMode.TopDown => "탑뷰",
            CameraMode.Follow => "3인칭",
            _ => "1인칭",
        };

        /// <summary>조준 광선. 1인칭은 화면 가운데, 나머지는 마우스 위치.</summary>
        public static bool TryGetAimRay(out Ray ray)
        {
            var cam = Camera.main;
            ray = default;
            if (cam == null) return false;
            if (Mode == CameraMode.FirstPerson)
            {
                ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                return true;
            }

            var mouse = Mouse.current;
            if (mouse == null) return false;
            ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            return true;
        }

        /// <summary>카메라 방향 기준 이동 벡터 (y=0).</summary>
        public static Vector3 ToWorld(Vector3 input) => Quaternion.Euler(0f, Yaw, 0f) * input;

        void LateUpdate()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb != null && kb.vKey.wasPressedThisFrame) Next();
            if (kb != null && kb.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;

            var me = ProtoPlayer.Local;
            switch (Mode)
            {
                case CameraMode.TopDown:
                    Yaw = 0f;
                    transform.SetPositionAndRotation(TopDownPosition, TopDownRotation);
                    break;

                case CameraMode.Follow:
                    if (mouse != null && mouse.rightButton.isPressed) Yaw += mouse.delta.ReadValue().x * 0.2f;
                    if (me == null) break;
                    var rot = Quaternion.Euler(0f, Yaw, 0f);
                    transform.position = me.transform.position + rot * new Vector3(0f, 9f, -9f);
                    transform.LookAt(me.transform.position + Vector3.up * 1f);
                    break;

                case CameraMode.FirstPerson:
                    if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
                    {
                        var d = mouse.delta.ReadValue();
                        Yaw += d.x * 0.15f;
                        pitch = Mathf.Clamp(pitch - d.y * 0.15f, -80f, 80f);
                    }
                    if (mouse != null && mouse.leftButton.wasPressedThisFrame) Cursor.lockState = CursorLockMode.Locked;
                    if (me == null) break;
                    transform.SetPositionAndRotation(me.transform.position + Vector3.up * 1.6f, Quaternion.Euler(pitch, Yaw, 0f));
                    break;
            }
        }

        static void Next()
        {
            Mode = (CameraMode)(((int)Mode + 1) % 3);
            pitch = 0f;
            Cursor.lockState = Mode == CameraMode.FirstPerson ? CursorLockMode.Locked : CursorLockMode.None;
            ProtoDemoUI.AddEvent($"시점: {ModeName}");
        }

        void OnGUI()
        {
            if (Mode != CameraMode.FirstPerson) return;
            // 1인칭 조준점
            GUI.Label(new Rect(Screen.width / 2f - 6f, Screen.height / 2f - 12f, 20f, 24f), "+");
        }
    }
}
