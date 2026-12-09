using Game.MatchFlow;
using Game.Waves;
using UnityEngine;

namespace Game.Hud
{
    /// <summary>
    /// 최소 HUD(#36). 내 체력(왼쪽 아래), 거점 체력(위 가운데), 현재 웨이브(오른쪽 위)를 OnGUI로 그린다. 규칙은 바꾸지 않는다.
    /// 모양과 배치는 임시다. 정식 화면 배치는 기획에서 아직 정하지 않았다(기획서 02-game-design.md 244줄).
    /// Match 씬에 붙이는 일은 #84에서 한다.
    /// 이벤트를 구독하지 않고 그릴 때마다 MatchRunner와 WaveSpawner의 지금 값을 읽는다.
    /// 재시작으로 판과 웨이브 진행이 바뀌어도 따로 다시 붙을 필요가 없고, 구독을 끊지 못해 남는 일도 없다.
    /// 크기는 1920×1080 화면 기준 픽셀 값이고, 폭과 높이 중 좁은 쪽 비율에 맞춰 함께 늘리고 줄인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MatchHud : MonoBehaviour
    {
        [Tooltip("판과 내 플레이어를 읽을 MatchRunner. 비어 있거나 파괴되면 씬에서 찾는다. 없으면 내 체력과 거점을 그리지 않는다.")]
        [SerializeField] private MatchRunner matchRunner;

        [Tooltip("웨이브 진행을 읽을 WaveSpawner. 비어 있거나 파괴되면 씬에서 찾는다. 없으면 웨이브를 그리지 않는다.")]
        [SerializeField] private WaveSpawner waveSpawner;

        [Header("배치 (1920×1080 기준 픽셀, 임시 값)")]
        [Tooltip("글자 크기.")]
        [SerializeField, Min(1)] private int fontSize = 26;

        [Tooltip("화면 가장자리에서 띄우는 거리. x는 좌우, y는 위아래.")]
        [SerializeField] private Vector2 margin = new Vector2(40f, 32f);

        [Tooltip("내 체력 막대의 크기.")]
        [SerializeField] private Vector2 playerBarSize = new Vector2(380f, 40f);

        [Tooltip("거점 체력 막대의 크기.")]
        [SerializeField] private Vector2 baseBarSize = new Vector2(640f, 40f);

        [Tooltip("웨이브 표시 칸의 크기. 글자가 더 길면 글자에 맞춰 넓힌다.")]
        [SerializeField] private Vector2 waveBoxSize = new Vector2(280f, 48f);

        [Tooltip("내 체력 막대 색. 임시 값.")]
        [SerializeField] private Color playerColor = new Color(0.3f, 0.75f, 0.35f);

        [Tooltip("거점 체력 막대 색. 임시 값.")]
        [SerializeField] private Color baseColor = new Color(0.85f, 0.6f, 0.2f);

        /// <summary>크기 값의 기준 화면, 픽셀.</summary>
        internal const float ReferenceWidth = 1920f;
        internal const float ReferenceHeight = 1080f;

        /// <summary>참조가 비어 있을 때 씬에서 다시 찾는 간격, 초. 매 프레임 찾지 않게 한다.</summary>
        internal const float FindInterval = 0.5f;

        // 웨이브 칸에서 글자 양옆에 두는 여백, 그리고 웨이브 칸을 아랫줄로 내릴 때 위 칸과의 간격. 기준 픽셀.
        internal const float WaveTextPadding = 16f;
        internal const float RowGap = 8f;

        internal const string DownedText = "쓰러짐";
        internal const string WaveReadyText = "웨이브 준비";

        // 막대와 글자 뒤의 바탕. 밝은 배경 위에서도 글자가 읽히게 어둡고 반투명하게 깐다.
        private static readonly Color BackgroundColor = new Color(0f, 0f, 0f, 0.55f);
        private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.9f);

        private GUIStyle textStyle;
        private GUIStyle shadowStyle;
        private float nextFindTime = float.NegativeInfinity;

        // 문자열은 값이 바뀔 때만 다시 만든다. GUI.Label에 문자열을 넘기면 호출마다 임시 문자열이 생기므로
        // 항목마다 GUIContent를 갖고 있다가 문자열이 바뀔 때만 text를 바꾼다.
        private readonly GUIContent playerContent = new GUIContent();
        private readonly GUIContent baseContent = new GUIContent();
        private readonly GUIContent waveContent = new GUIContent();
        private string playerText;
        private int playerTextCurrent;
        private int playerTextMax;
        private bool playerTextDowned;
        private string baseText;
        private int baseTextCurrent;
        private int baseTextMax;
        private string waveText;
        private int waveTextNumber;
        private int waveTextCount;
        private int waveTextCycle;

        // 웨이브 글자의 폭(기준 픽셀). 글자가 바뀔 때만 다시 잰다.
        private string measuredWaveText;
        private float measuredWaveWidth;

        internal MatchRunner MatchRunner => matchRunner;
        internal WaveSpawner WaveSpawner => waveSpawner;

        private void Awake()
        {
            // GUILayout을 쓰지 않으므로 Layout 이벤트 처리를 건너뛴다.
            useGUILayout = false;
        }

        private void OnEnable()
        {
            nextFindTime = float.NegativeInfinity;
            FindMissingReferences(Time.unscaledTime);
        }

        private void Update()
        {
            FindMissingReferences(Time.unscaledTime);
        }

        /// <summary>
        /// 비어 있거나 파괴된 참조를 씬에서 찾는다. 지정돼 있는 참조는 그대로 둔다.
        /// 지난번 찾은 뒤 FindInterval이 지나지 않았으면 찾지 않는다. 찾았으면 true.
        /// HUD가 켜진 뒤에 MatchRunner나 WaveSpawner가 생겨도(다시 켜짐, 씬 추가) 따라가게 한다.
        /// </summary>
        internal bool FindMissingReferences(float now)
        {
            if ((matchRunner != null && waveSpawner != null) || now < nextFindTime)
            {
                return false;
            }

            nextFindTime = now + FindInterval;
            if (matchRunner == null)
            {
                matchRunner = FindFirstObjectByType<MatchRunner>();
            }

            if (waveSpawner == null)
            {
                waveSpawner = FindFirstObjectByType<WaveSpawner>();
            }

            return true;
        }

        /// <summary>지금 그릴 값. 참조가 비었거나 파괴됐으면 그 항목은 보이지 않는다.</summary>
        internal HudReadout Read()
        {
            // Unity의 == null은 파괴된 오브젝트도 걸러 낸다.
            var runner = matchRunner != null ? matchRunner : null;
            var spawner = waveSpawner != null ? waveSpawner : null;
            return HudReadout.From(runner?.Current, runner?.Player, spawner?.Runner);
        }

        internal string PlayerText(HudBar bar, bool downed)
        {
            if (playerText == null || bar.Current != playerTextCurrent || bar.Max != playerTextMax
                || downed != playerTextDowned)
            {
                playerTextCurrent = bar.Current;
                playerTextMax = bar.Max;
                playerTextDowned = downed;
                playerText = downed ? DownedText : $"체력 {bar.Current} / {bar.Max}";
                playerContent.text = playerText;
            }

            return playerText;
        }

        internal string BaseText(HudBar bar)
        {
            if (baseText == null || bar.Current != baseTextCurrent || bar.Max != baseTextMax)
            {
                baseTextCurrent = bar.Current;
                baseTextMax = bar.Max;
                baseText = $"거점 {bar.Current} / {bar.Max}";
                baseContent.text = baseText;
            }

            return baseText;
        }

        internal string WaveText(HudWave wave)
        {
            if (waveText == null || wave.Number != waveTextNumber || wave.Count != waveTextCount
                || wave.Cycle != waveTextCycle)
            {
                waveTextNumber = wave.Number;
                waveTextCount = wave.Count;
                waveTextCycle = wave.Cycle;
                var progress = wave.IsBeforeFirstWave ? WaveReadyText : $"웨이브 {wave.Number} / {wave.Count}";

                // 회차는 1부터 센다. 처음 회차에는 붙이지 않는다.
                waveText = wave.Cycle > 0 ? $"{progress} ({wave.Cycle + 1}회차)" : progress;
                waveContent.text = waveText;
            }

            return waveText;
        }

        /// <summary>세 항목의 화면 사각형. GUI 좌표(y가 아래로 커진다).</summary>
        internal readonly struct Layout
        {
            public readonly Rect Player;
            public readonly Rect Base;
            public readonly Rect Wave;

            public Layout(Rect player, Rect baseBar, Rect wave)
            {
                Player = player;
                Base = baseBar;
                Wave = wave;
            }
        }

        /// <summary>기준 화면(1920×1080)에 대한 크기 배율. 폭과 높이 중 좁은 쪽 비율을 쓴다. 화면 크기를 모르면 0.</summary>
        internal static float Scale(float screenWidth, float screenHeight)
        {
            if (!(screenWidth > 0f) || !(screenHeight > 0f))
            {
                return 0f;
            }

            return Mathf.Min(screenWidth / ReferenceWidth, screenHeight / ReferenceHeight);
        }

        /// <summary>글자 크기를 화면에 맞춘다. 1보다 작아지지 않는다.</summary>
        internal static int ScaledFontSize(int fontSize, float screenWidth, float screenHeight)
        {
            return Mathf.Max(1, Mathf.RoundToInt(fontSize * Scale(screenWidth, screenHeight)));
        }

        /// <summary>
        /// 세 항목을 화면에 놓는다. 크기와 여백은 기준 픽셀이고 Scale만큼 늘리고 줄인다.
        /// 내 체력은 왼쪽 아래, 거점은 위 가운데, 웨이브는 오른쪽 위. 웨이브 칸이 거점 막대와 겹치면 거점 막대 아랫줄로 내린다.
        /// 어느 칸도 화면 밖으로 나가지 않게 크기를 화면에 맞추고 화면 안으로 민다.
        /// </summary>
        internal static Layout Arrange(float screenWidth, float screenHeight, Vector2 margin, Vector2 playerSize,
            Vector2 baseSize, Vector2 waveSize)
        {
            var scale = Scale(screenWidth, screenHeight);
            var screenW = Mathf.Max(0f, screenWidth);
            var screenH = Mathf.Max(0f, screenHeight);
            var marginX = Mathf.Max(0f, margin.x * scale);
            var marginY = Mathf.Max(0f, margin.y * scale);

            var playerScaled = playerSize * scale;
            var player = Fit(marginX, screenH - playerScaled.y - marginY, playerScaled, screenW, screenH);

            var baseScaled = baseSize * scale;
            var baseBar = Fit((screenW - baseScaled.x) * 0.5f, marginY, baseScaled, screenW, screenH);

            var waveScaled = waveSize * scale;
            var wave = Fit(screenW - waveScaled.x - marginX, marginY, waveScaled, screenW, screenH);
            if (wave.Overlaps(baseBar))
            {
                wave = Fit(wave.x, baseBar.yMax + RowGap * scale, wave.size, screenW, screenH);
            }

            return new Layout(player, baseBar, wave);
        }

        /// <summary>웨이브 칸의 폭(기준 픽셀). 글자 폭에 양옆 여백을 더한 값이 기본 폭보다 크면 그 값.</summary>
        internal static float WaveBoxWidth(float baseWidth, float textWidth)
        {
            return Mathf.Max(baseWidth, textWidth + WaveTextPadding * 2f);
        }

        // 크기를 화면에 맞추고 화면 안으로 민 사각형.
        private static Rect Fit(float x, float y, Vector2 size, float screenWidth, float screenHeight)
        {
            var width = Mathf.Clamp(size.x, 0f, screenWidth);
            var height = Mathf.Clamp(size.y, 0f, screenHeight);
            return new Rect(Mathf.Clamp(x, 0f, screenWidth - width), Mathf.Clamp(y, 0f, screenHeight - height),
                width, height);
        }

        private void OnGUI()
        {
            // 값을 한 프레임에 한 번만 읽고 그리게 Repaint에서만 그린다.
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            var readout = Read();
            if (!readout.Player.Visible && !readout.Base.Visible && !readout.Wave.Visible)
            {
                return;
            }

            EnsureStyles();
            float screenWidth = Screen.width;
            float screenHeight = Screen.height;
            var waveSize = waveBoxSize;
            if (readout.Wave.Visible)
            {
                WaveText(readout.Wave);
                waveSize.x = WaveBoxWidth(waveBoxSize.x, MeasureWaveText());
            }

            var layout = Arrange(screenWidth, screenHeight, margin, playerBarSize, baseBarSize, waveSize);
            var scale = Scale(screenWidth, screenHeight);
            var scaledFontSize = ScaledFontSize(fontSize, screenWidth, screenHeight);
            textStyle.fontSize = scaledFontSize;
            shadowStyle.fontSize = scaledFontSize;
            var previousColor = GUI.color;

            if (readout.Player.Visible)
            {
                // 쓰러졌으면 막대를 비운다.
                PlayerText(readout.Player, readout.PlayerDowned);
                var ratio = readout.PlayerDowned ? 0f : readout.Player.Ratio;
                DrawPanel(layout.Player, ratio, playerColor, playerContent, scale);
            }

            if (readout.Base.Visible)
            {
                BaseText(readout.Base);
                DrawPanel(layout.Base, readout.Base.Ratio, baseColor, baseContent, scale);
            }

            if (readout.Wave.Visible)
            {
                DrawPanel(layout.Wave, 0f, Color.clear, waveContent, scale);
            }

            GUI.color = previousColor;
        }

        // 웨이브 글자의 폭을 기준 글자 크기로 잰다. 글자가 바뀔 때만 잰다.
        private float MeasureWaveText()
        {
            if (!ReferenceEquals(measuredWaveText, waveText))
            {
                measuredWaveText = waveText;
                textStyle.fontSize = fontSize;
                measuredWaveWidth = textStyle.CalcSize(waveContent).x;
            }

            return measuredWaveWidth;
        }

        // 어두운 바탕, 비율만큼 채운 막대, 그림자를 깐 글자 순으로 그린다.
        private void DrawPanel(Rect rect, float fillRatio, Color fillColor, GUIContent content, float scale)
        {
            // 조준점과 같이 Unity가 가진 흰 텍스처를 색만 바꿔 쓴다.
            var texture = Texture2D.whiteTexture;
            GUI.color = BackgroundColor;
            GUI.DrawTexture(rect, texture);
            if (fillRatio > 0f)
            {
                GUI.color = fillColor;
                GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * fillRatio, rect.height), texture);
            }

            GUI.color = Color.white;
            var shadowOffset = Mathf.Max(1f, 2f * scale);
            GUI.Label(new Rect(rect.x + shadowOffset, rect.y + shadowOffset, rect.width, rect.height), content, shadowStyle);
            GUI.Label(rect, content, textStyle);
        }

        // 스타일은 처음 그릴 때 한 번만 만든다.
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
