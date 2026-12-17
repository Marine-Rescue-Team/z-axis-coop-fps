using Game.Runtime;
using UnityEngine;

namespace Game.Hud
{
    /// <summary>
    /// 승리·패배 화면(#202). 판이 끝나면(MatchViews.Match가 Won이나 Lost) 화면을 어둡게 덮고 가운데에 결과와 버튼을 OnGUI로 그린다.
    /// 패배: "패배"와 [재시작] [메인으로]. 승리: "승리"와 [메인으로]. 요청 쪽(MatchViews.Requests)이 할 수 없다고 답한 버튼은 그리지 않는다.
    /// 버튼은 요청만 보낸다(IMatchRequests). 지금은 MatchRunner가 바로 실행하고, 멀티플레이에서는 네트워크 쪽이 서버에 요청한다.
    /// 그릴 때마다 MatchViews의 지금 값을 읽으므로(MatchHud와 같다) 어느 씬에 놓아도 참조를 이을 필요가 없다. MatchHud 프리팹에 함께 붙는다.
    /// <para>
    /// 커서: 화면이 떠 있는 동안 매 프레임(LateUpdate) 커서를 풀어 버튼을 누를 수 있게 한다. 커서 잠금은 플레이어의 PlayerLook이 맡는데,
    /// 풀린 상태에서 마우스 버튼을 떼면 다시 잠그므로 여기서 매 프레임 다시 푼다(모든 Update 뒤라 그 프레임 안에 풀린다).
    /// 버튼은 누르는 순간(MouseDown) 요청한다. 떼는 순간에는 PlayerLook이 커서를 잠가 위치가 화면 가운데로 옮겨질 수 있기 때문이다.
    /// 새 판이 시작되면(판이 다시 끝나지 않은 상태가 되면) 화면이 뜨기 전의 잠금 상태로 되돌린다. 판이 없어지면(메인으로 등) 되돌리지 않는다.
    /// </para>
    /// 모양과 배치는 임시다. 크기는 MatchHud와 같이 1920×1080 화면 기준 픽셀 값이고 MatchHud.Scale로 함께 늘리고 줄인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MatchResultScreen : MonoBehaviour
    {
        [Header("배치 (1920×1080 기준 픽셀, 임시 값)")]
        [Tooltip("가운데 판의 크기.")]
        [SerializeField] private Vector2 panelSize = new Vector2(720f, 380f);

        [Tooltip("버튼 하나의 크기.")]
        [SerializeField] private Vector2 buttonSize = new Vector2(260f, 80f);

        [Tooltip("버튼 사이 간격과 판 아래 여백.")]
        [SerializeField, Min(0f)] private float buttonGap = 32f;

        [Tooltip("제목(승리, 패배) 글자 크기.")]
        [SerializeField, Min(1)] private int titleFontSize = 96;

        [Tooltip("버튼 글자 크기.")]
        [SerializeField, Min(1)] private int buttonFontSize = 30;

        [Header("색 (임시 값)")]
        [SerializeField] private Color wonColor = new Color(0.95f, 0.8f, 0.3f);

        [SerializeField] private Color lostColor = new Color(0.9f, 0.3f, 0.25f);

        [SerializeField] private Color buttonColor = new Color(0.25f, 0.25f, 0.3f, 0.95f);

        [SerializeField] private Color buttonHoverColor = new Color(0.4f, 0.4f, 0.5f, 0.95f);

        internal const string RestartText = "재시작";
        internal const string LeaveToMainText = "메인으로";

        // 다른 OnGUI(HUD, 시험용 표시)보다 위에 그린다. 작을수록 위다.
        private const int GuiDepth = -100;

        private static readonly Color OverlayColor = new Color(0f, 0f, 0f, 0.6f);
        private static readonly Color PanelColor = new Color(0f, 0f, 0f, 0.75f);
        private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.9f);

        private readonly GUIContent titleContent = new GUIContent();
        private readonly GUIContent restartContent = new GUIContent(RestartText);
        private readonly GUIContent leaveToMainContent = new GUIContent(LeaveToMainText);

        private GUIStyle textStyle;
        private GUIStyle shadowStyle;

        // 화면 때문에 커서를 풀었는지와 풀기 전의 상태.
        private bool cursorReleased;
        private CursorLockMode savedLockState;
        private bool savedCursorVisible;

        private void Awake()
        {
            // GUILayout을 쓰지 않으므로 Layout 이벤트 처리를 건너뛴다.
            useGUILayout = false;
        }

        /// <summary>지금 그릴 값.</summary>
        internal static MatchResultReadout Read()
        {
            return MatchResultReadout.From(MatchViews.Match, MatchViews.Requests);
        }

        /// <summary>결과 화면의 화면 사각형. 보이지 않는 버튼은 빈 사각형이다. GUI 좌표.</summary>
        internal readonly struct Layout
        {
            public readonly Rect Panel;
            public readonly Rect Title;
            public readonly Rect Restart;
            public readonly Rect LeaveToMain;

            public Layout(Rect panel, Rect title, Rect restart, Rect leaveToMain)
            {
                Panel = panel;
                Title = title;
                Restart = restart;
                LeaveToMain = leaveToMain;
            }
        }

        /// <summary>
        /// 판을 화면 가운데에 놓고, 보이는 버튼을 판 아래쪽에 가운데 맞춰 한 줄로(재시작, 메인으로 순) 놓는다. 제목은 판에서 버튼 줄 위의 남은 곳이다.
        /// 크기는 기준 픽셀이고 MatchHud.Scale만큼 늘리고 줄인다. 판은 화면 안으로 민다.
        /// </summary>
        internal static Layout Arrange(float screenWidth, float screenHeight, Vector2 panelSize, Vector2 buttonSize,
            float buttonGap, bool showRestart, bool showLeaveToMain)
        {
            var scale = MatchHud.Scale(screenWidth, screenHeight);
            var screenW = Mathf.Max(0f, screenWidth);
            var screenH = Mathf.Max(0f, screenHeight);
            var panelScaled = panelSize * scale;
            var panelW = Mathf.Clamp(panelScaled.x, 0f, screenW);
            var panelH = Mathf.Clamp(panelScaled.y, 0f, screenH);
            var panel = new Rect((screenW - panelW) * 0.5f, (screenH - panelH) * 0.5f, panelW, panelH);

            var count = (showRestart ? 1 : 0) + (showLeaveToMain ? 1 : 0);
            if (count == 0)
            {
                return new Layout(panel, panel, default, default);
            }

            var gap = Mathf.Max(0f, buttonGap * scale);
            var size = new Vector2(Mathf.Max(0f, buttonSize.x * scale), Mathf.Max(0f, buttonSize.y * scale));
            var rowWidth = size.x * count + gap * (count - 1);
            var top = panel.yMax - gap - size.y;
            var left = panel.center.x - rowWidth * 0.5f;
            var restart = default(Rect);
            var leaveToMain = default(Rect);
            if (showRestart)
            {
                restart = new Rect(left, top, size.x, size.y);
                left += size.x + gap;
            }

            if (showLeaveToMain)
            {
                leaveToMain = new Rect(left, top, size.x, size.y);
            }

            var title = new Rect(panel.x, panel.y, panel.width, Mathf.Max(0f, top - panel.y));
            return new Layout(panel, title, restart, leaveToMain);
        }

        private void LateUpdate()
        {
            UpdateCursor(Read().Visible, MatchViews.Match != null);
        }

        private void OnDisable()
        {
            // 꺼진 뒤에는 커서를 맡지 않는다. 판이 남아 있으면 PlayerLook이 클릭으로 다시 잠근다.
            cursorReleased = false;
        }

        // 화면이 떠 있으면 커서를 풀고(처음 풀 때 이전 상태를 기억), 판이 다시 끝나지 않은 상태가 되면 기억한 상태로 되돌린다.
        private void UpdateCursor(bool shown, bool hasMatch)
        {
            if (shown)
            {
                if (!cursorReleased)
                {
                    cursorReleased = true;
                    savedLockState = Cursor.lockState;
                    savedCursorVisible = Cursor.visible;
                }

                if (Cursor.lockState != CursorLockMode.None)
                {
                    Cursor.lockState = CursorLockMode.None;
                }

                if (!Cursor.visible)
                {
                    Cursor.visible = true;
                }

                return;
            }

            if (cursorReleased && hasMatch)
            {
                cursorReleased = false;
                Cursor.lockState = savedLockState;
                Cursor.visible = savedCursorVisible;
            }
        }

        private void OnGUI()
        {
            GUI.depth = GuiDepth;
            var current = Event.current;
            if (current.type != EventType.Repaint && current.type != EventType.MouseDown)
            {
                return;
            }

            var readout = Read();
            if (!readout.Visible)
            {
                return;
            }

            float screenWidth = Screen.width;
            float screenHeight = Screen.height;
            var layout = Arrange(screenWidth, screenHeight, panelSize, buttonSize, buttonGap, readout.ShowRestart,
                readout.ShowLeaveToMain);

            if (current.type == EventType.MouseDown)
            {
                if (current.button == 0)
                {
                    HandleClick(current.mousePosition, readout, layout);
                    current.Use();
                }

                return;
            }

            EnsureStyles();
            var scale = MatchHud.Scale(screenWidth, screenHeight);
            var previousColor = GUI.color;
            var texture = Texture2D.whiteTexture;
            GUI.color = OverlayColor;
            GUI.DrawTexture(new Rect(0f, 0f, screenWidth, screenHeight), texture);
            GUI.color = PanelColor;
            GUI.DrawTexture(layout.Panel, texture);

            titleContent.text = readout.Title;
            SetFontSize(MatchHud.ScaledFontSize(titleFontSize, screenWidth, screenHeight));
            textStyle.normal.textColor = readout.Kind == MatchResultKind.Won ? wonColor : lostColor;
            DrawLabel(layout.Title, titleContent, scale);

            textStyle.normal.textColor = Color.white;
            SetFontSize(MatchHud.ScaledFontSize(buttonFontSize, screenWidth, screenHeight));
            var mouse = current.mousePosition;
            if (readout.ShowRestart)
            {
                DrawButton(layout.Restart, restartContent, mouse, scale);
            }

            if (readout.ShowLeaveToMain)
            {
                DrawButton(layout.LeaveToMain, leaveToMainContent, mouse, scale);
            }

            GUI.color = previousColor;
        }

        private static void HandleClick(Vector2 position, MatchResultReadout readout, Layout layout)
        {
            if (readout.ShowRestart && layout.Restart.Contains(position))
            {
                MatchResultReadout.Press(MatchResultButton.Restart, readout, MatchViews.Requests);
            }
            else if (readout.ShowLeaveToMain && layout.LeaveToMain.Contains(position))
            {
                MatchResultReadout.Press(MatchResultButton.LeaveToMain, readout, MatchViews.Requests);
            }
        }

        private void DrawButton(Rect rect, GUIContent content, Vector2 mouse, float scale)
        {
            GUI.color = rect.Contains(mouse) ? buttonHoverColor : buttonColor;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            DrawLabel(rect, content, scale);
        }

        // 그림자를 깐 글자(MatchHud.DrawPanel의 글자와 같은 모양).
        private void DrawLabel(Rect rect, GUIContent content, float scale)
        {
            GUI.color = Color.white;
            var shadowOffset = Mathf.Max(1f, 2f * scale);
            GUI.Label(new Rect(rect.x + shadowOffset, rect.y + shadowOffset, rect.width, rect.height), content, shadowStyle);
            GUI.Label(rect, content, textStyle);
        }

        private void SetFontSize(int size)
        {
            textStyle.fontSize = size;
            shadowStyle.fontSize = size;
        }

        private void EnsureStyles()
        {
            if (textStyle == null)
            {
                textStyle = NewTextStyle(Color.white);
                shadowStyle = NewTextStyle(ShadowColor);
            }
        }

        private static GUIStyle NewTextStyle(Color color)
        {
            var style = new GUIStyle
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                clipping = TextClipping.Overflow,
            };
            style.normal.textColor = color;
            return style;
        }
    }
}
