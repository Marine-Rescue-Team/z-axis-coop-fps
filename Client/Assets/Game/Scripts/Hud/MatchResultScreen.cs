using Game.Runtime;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Hud
{
    /// <summary>
    /// 승리·패배 화면(#202). 판이 끝나면(MatchViews.Match가 Won이나 Lost) 화면을 어둡게 덮고 가운데에 결과와 버튼을 OnGUI로 그린다.
    /// 패배: "패배"와 [재시작] [메인으로]. 승리: "승리"와 [메인으로]. 요청 쪽(MatchViews.Requests)이 할 수 없다고 답한 버튼은 그리지 않는다.
    /// 버튼은 요청만 보낸다(IMatchRequests). 지금은 MatchRunner가 바로 실행하고, 멀티플레이에서는 네트워크 쪽이 서버에 요청한다.
    /// 같은 버튼은 판 상태가 바뀌거나 1초가 지날 때까지 다시 보내지 않는다(MatchResultPressGuard).
    /// 그릴 때마다 MatchViews의 지금 값을 읽으므로(MatchHud와 같다) 어느 씬에 놓아도 참조를 이을 필요가 없다. MatchHud 프리팹에 함께 붙는다.
    /// <para>
    /// 클릭: 이 프로젝트는 새 Input System만 쓰므로(Active Input Handling) 빌드에서 OnGUI는 마우스 이벤트를 받지 않는다.
    /// 그래서 Update에서 Input System의 마우스(Mouse.current)를 읽어 누른 순간의 위치를 버튼 사각형(Arrange)에 맞춰 본다(HitTest).
    /// 화면이 보이기 시작한 뒤 clickDelay초가 지나 새로 눌린 클릭만 받는다(MatchResultClickGate). 화면이 뜨기 전에 누른 클릭은 받지 않는다.
    /// OnGUI는 그리기만 한다. 키보드: 패배 화면의 재시작은 Enter(MatchRestartInput)가 같은 요청 경로로 한다.
    /// </para>
    /// <para>
    /// 커서: 화면이 뜨기 시작하면 CursorClaims를 쥐고 커서를 푼다. 쥐고 있는 동안 PlayerLook은 클릭으로 커서를 다시 잠그지 않는다.
    /// 새 판이 시작돼 화면이 사라지면 쥠을 놓고 뜨기 전의 커서로 되돌린다. 자세한 전이는 ResultCursorHold.
    /// 판의 승패가 정해지는 MatchRunner.LateUpdate(실행 순서 0) 뒤에 같은 프레임 안에 커서를 바꾸도록 실행 순서를 늦춘다.
    /// </para>
    /// 모양과 배치는 임시다. 크기는 MatchHud와 같이 1920×1080 화면 기준 픽셀 값이고 MatchHud.Scale로 함께 늘리고 줄인다.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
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

        [Header("입력")]
        [Tooltip("화면이 보이기 시작한 뒤 클릭을 받지 않는 초(unscaled). 화면이 뜨기 전에 누른 클릭이 버튼으로 처리되지 않게 한다.")]
        [SerializeField, Min(0f)] private float clickDelay = 0.4f;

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
        private readonly ResultCursorHold cursorHold = new ResultCursorHold();
        private readonly MatchResultPressGuard pressGuard = new MatchResultPressGuard();
        private readonly MatchResultClickGate clickGate = new MatchResultClickGate();

        private GUIStyle textStyle;
        private GUIStyle shadowStyle;

        // 마지막으로 읽은 마우스 위치(GUI 좌표). 버튼 강조에 쓴다. 마우스가 없으면 화면 밖.
        private Vector2 pointer = new Vector2(-1f, -1f);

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

        /// <summary>지금 화면 크기와 인스펙터 값으로 놓은 배치.</summary>
        internal Layout ArrangeOnScreen(MatchResultReadout readout)
        {
            return Arrange(Screen.width, Screen.height, panelSize, buttonSize, buttonGap, readout.ShowRestart,
                readout.ShowLeaveToMain);
        }

        /// <summary>Input System의 화면 좌표(왼쪽 아래가 0)를 GUI 좌표(왼쪽 위가 0)로 바꾼다.</summary>
        internal static Vector2 ToGuiPoint(Vector2 screenPoint, float screenHeight)
        {
            return new Vector2(screenPoint.x, screenHeight - screenPoint.y);
        }

        /// <summary>GUI 좌표의 점이 보이는 버튼 위에 있으면 그 버튼. 아니면 null.</summary>
        internal static MatchResultButton? HitTest(Layout layout, MatchResultReadout readout, Vector2 guiPoint)
        {
            if (readout.ShowRestart && layout.Restart.Contains(guiPoint))
            {
                return MatchResultButton.Restart;
            }

            if (readout.ShowLeaveToMain && layout.LeaveToMain.Contains(guiPoint))
            {
                return MatchResultButton.LeaveToMain;
            }

            return null;
        }

        /// <summary>
        /// 버튼 하나를 누른다. 같은 버튼을 막 보냈으면(MatchResultPressGuard) 보내지 않는다. 보냈으면 true.
        /// </summary>
        internal bool Press(MatchResultButton button, MatchResultReadout readout, float now)
        {
            var match = MatchViews.Match;
            if (match == null || !pressGuard.CanSend(button, match.State, now))
            {
                return false;
            }

            if (!MatchResultReadout.Press(button, readout, MatchViews.Requests))
            {
                return false;
            }

            pressGuard.Sent(button, match.State, now);
            return true;
        }

        private void Update()
        {
            var readout = Read();
            var mouse = Mouse.current;
            pointer = mouse != null ? ToGuiPoint(mouse.position.ReadValue(), Screen.height) : new Vector2(-1f, -1f);
            var pressed = mouse != null && mouse.leftButton.wasPressedThisFrame;
            if (!clickGate.Accept(readout.Visible, Time.unscaledTime, clickDelay, pressed))
            {
                if (!readout.Visible)
                {
                    pressGuard.Reset();
                }

                return;
            }

            var hit = HitTest(ArrangeOnScreen(readout), readout, pointer);
            if (hit.HasValue)
            {
                Press(hit.Value, readout, Time.unscaledTime);
            }
        }

        private void LateUpdate()
        {
            var cursor = CursorState.Current;
            if (cursorHold.Update(Read().Visible, MatchViews.Match != null, ref cursor))
            {
                Cursor.lockState = cursor.LockState;
                Cursor.visible = cursor.Visible;
            }
        }

        private void OnDisable()
        {
            // 꺼진 동안은 커서를 쥐지 않는다. 뜨기 전의 커서는 기억해 두었다가 다시 켜질 때 쓴다(ResultCursorHold).
            cursorHold.Suspend();
        }

        private void OnDestroy()
        {
            cursorHold.Dispose();
        }

        private void OnGUI()
        {
            GUI.depth = GuiDepth;
            if (Event.current.type != EventType.Repaint)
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
            var layout = ArrangeOnScreen(readout);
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
            if (readout.ShowRestart)
            {
                DrawButton(layout.Restart, restartContent, scale);
            }

            if (readout.ShowLeaveToMain)
            {
                DrawButton(layout.LeaveToMain, leaveToMainContent, scale);
            }

            GUI.color = previousColor;
        }

        private void DrawButton(Rect rect, GUIContent content, float scale)
        {
            GUI.color = rect.Contains(pointer) ? buttonHoverColor : buttonColor;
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
