using System;
using System.Collections.Generic;
using Game.Core;
using Game.Runtime;
using UnityEngine;

namespace Game.Hud
{
    /// <summary>
    /// 최소 HUD(#36). 내 체력(왼쪽 아래), 거점 체력(위 가운데), 현재 웨이브(오른쪽 위)를 OnGUI로 그린다. 규칙은 바꾸지 않는다.
    /// 모양과 배치는 임시다. 정식 화면 배치는 기획에서 아직 정하지 않았다(기획서 02-game-design.md 244줄).
    /// Match 씬에 붙이는 일은 #84에서 한다.
    /// 이벤트를 구독하지 않고 그릴 때마다 MatchViews(내 플레이어, 거점, 웨이브 진행의 읽기 전용 뷰)의 지금 값을 읽는다(#192).
    /// 특정 MatchRunner나 WaveSpawner를 보지 않으므로 어느 씬에 놓아도 참조를 이을 필요가 없다(#169).
    /// 재시작으로 판과 웨이브 진행이 바뀌어도 따로 다시 붙을 필요가 없고, 구독을 끊지 못해 남는 일도 없다.
    /// 크기는 1920×1080 화면 기준 픽셀 값이고, 폭과 높이 중 좁은 쪽 비율에 맞춰 함께 늘리고 줄인다.
    /// 라운드 진행이 있으면(#211) 현재 라운드(왼쪽 위)와 라운드 시작·종료 연출(화면 위쪽 가운데)도 그린다.
    /// 이 배치도 임시다. 기획서는 "현재 라운드와 시작·종료 연출"을 필요한 표시 항목으로만 적고 화면 배치는 정하지 않았다.
    /// 팀원(#202): MatchViews.Teammates의 팀원마다 이름과 체력(쓰러졌으면 "쓰러짐")을 내 체력 막대 위에 한 줄씩 쌓는다.
    /// 목록은 그릴 때마다 읽는다(접속이 끊기면 바뀐다). 팀원이 없으면(혼자 하는 판) 아무것도 그리지 않는다. 배치는 임시다.
    /// 판이 끝나면(MatchViews.Match) 라운드 시작·종료 연출을 그리지 않는다. 결과는 MatchResultScreen이 보인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MatchHud : MonoBehaviour
    {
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

        [Tooltip("현재 라운드 표시 칸의 크기.")]
        [SerializeField] private Vector2 roundBoxSize = new Vector2(280f, 48f);

        [Tooltip("라운드 시작·종료 연출의 글자 크기.")]
        [SerializeField, Min(1)] private int announcementFontSize = 44;

        [Tooltip("라운드 시작·종료 연출 칸의 크기. 종료 연출은 두 줄이다.")]
        [SerializeField] private Vector2 announcementSize = new Vector2(720f, 150f);

        [Tooltip("내 체력 막대 색. 임시 값.")]
        [SerializeField] private Color playerColor = new Color(0.3f, 0.75f, 0.35f);

        [Tooltip("거점 체력 막대 색. 임시 값.")]
        [SerializeField] private Color baseColor = new Color(0.85f, 0.6f, 0.2f);

        [Tooltip("팀원 한 줄(이름과 체력)의 크기. 내 체력 막대 위에 쌓는다.")]
        [SerializeField] private Vector2 teammateRowSize = new Vector2(380f, 36f);

        [Tooltip("팀원 줄의 글자 크기.")]
        [SerializeField, Min(1)] private int teammateFontSize = 22;

        [Tooltip("팀원 체력 막대 색. 임시 값.")]
        [SerializeField] private Color teammateColor = new Color(0.3f, 0.6f, 0.85f);

        /// <summary>크기 값의 기준 화면, 픽셀.</summary>
        internal const float ReferenceWidth = 1920f;
        internal const float ReferenceHeight = 1080f;

        // 웨이브 칸에서 글자 양옆에 두는 여백, 그리고 웨이브 칸을 아랫줄로 내릴 때 위 칸과의 간격. 기준 픽셀.
        internal const float WaveTextPadding = 16f;
        internal const float RowGap = 8f;

        internal const string DownedText = "쓰러짐";
        internal const string WaveReadyText = "웨이브 준비";

        // 연출 칸의 세로 가운데를 화면 높이의 이 비율에 둔다(위쪽 가운데). 임시 값.
        internal const float AnnouncementCenterY = 0.3f;

        // 막대와 글자 뒤의 바탕. 밝은 배경 위에서도 글자가 읽히게 어둡고 반투명하게 깐다.
        private static readonly Color BackgroundColor = new Color(0f, 0f, 0f, 0.55f);
        private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.9f);

        private GUIStyle textStyle;
        private GUIStyle shadowStyle;

        // 문자열은 값이 바뀔 때만 다시 만든다. GUI.Label에 문자열을 넘기면 호출마다 임시 문자열이 생기므로
        // 항목마다 GUIContent를 갖고 있다가 문자열이 바뀔 때만 text를 바꾼다.
        private readonly GUIContent playerContent = new GUIContent();
        private readonly GUIContent baseContent = new GUIContent();
        private readonly GUIContent waveContent = new GUIContent();
        private readonly GUIContent roundContent = new GUIContent();
        private readonly GUIContent announcementContent = new GUIContent();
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
        private string roundText;
        private int roundTextNumber;
        private int roundTextCount;
        private string announcementText;
        private int announcementTextNumber;
        private HudRoundAnnouncement announcementTextKind;

        // 웨이브 글자의 폭(기준 픽셀). 글자가 바뀔 때만 다시 잰다.
        private string measuredWaveText;
        private float measuredWaveWidth;

        // 이번에 그릴 팀원과 줄마다의 글자 캐시. 팀원이 늘 때만 커진다.
        private readonly List<HudTeammate> teammates = new List<HudTeammate>();
        private readonly List<TeammateLabel> teammateTexts = new List<TeammateLabel>();

        private void Awake()
        {
            // GUILayout을 쓰지 않으므로 Layout 이벤트 처리를 건너뛴다.
            useGUILayout = false;
        }

        /// <summary>지금 그릴 값. MatchViews에서 비어 있는 항목은 보이지 않는다.</summary>
        internal HudReadout Read()
        {
            return HudReadout.From(MatchViews.Base, MatchViews.LocalPlayer, MatchViews.Waves, MatchViews.Rounds,
                MatchViews.Match);
        }

        /// <summary>지금 그릴 팀원(MatchViews.Teammates에서 보일 팀원만). 돌려주는 목록은 다음 호출에서 다시 쓴다.</summary>
        internal List<HudTeammate> ReadTeammates()
        {
            HudReadout.ReadTeammates(MatchViews.Teammates, teammates);
            return teammates;
        }

        /// <summary>row번째 팀원 줄의 글자. 이름과 체력, 쓰러졌으면 이름과 "쓰러짐".</summary>
        internal string TeammateText(int row, HudTeammate teammate)
        {
            while (teammateTexts.Count <= row)
            {
                teammateTexts.Add(new TeammateLabel());
            }

            return teammateTexts[row].Get(teammate);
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

        internal string RoundText(HudRound round)
        {
            if (roundText == null || round.Number != roundTextNumber || round.Count != roundTextCount)
            {
                roundTextNumber = round.Number;
                roundTextCount = round.Count;
                roundText = $"라운드 {round.Number} / {round.Count}";
                roundContent.text = roundText;
            }

            return roundText;
        }

        /// <summary>지금 보일 연출의 글자. 연출이 없으면 null.</summary>
        internal string AnnouncementText(HudRound round)
        {
            if (round.Announcement == HudRoundAnnouncement.None)
            {
                return null;
            }

            if (announcementText == null || round.Number != announcementTextNumber
                || round.Announcement != announcementTextKind)
            {
                announcementTextNumber = round.Number;
                announcementTextKind = round.Announcement;
                announcementText = round.Announcement == HudRoundAnnouncement.Start
                    ? $"{round.Number}라운드 시작"
                    : $"{round.Number}라운드 종료\n곧 {round.Number + 1}라운드 시작";
                announcementContent.text = announcementText;
            }

            return announcementText;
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

        /// <summary>라운드 표시와 연출 칸의 화면 사각형. GUI 좌표.</summary>
        internal readonly struct RoundLayout
        {
            public readonly Rect Round;
            public readonly Rect Announcement;

            public RoundLayout(Rect round, Rect announcement)
            {
                Round = round;
                Announcement = announcement;
            }
        }

        /// <summary>
        /// 라운드 표시는 왼쪽 위, 연출 칸은 가운데에서 세로 가운데가 화면 높이의 AnnouncementCenterY인 곳에 놓는다.
        /// 라운드 칸이 거점 막대와 겹치면 거점 막대 아랫줄로 내린다. 크기와 여백은 Arrange와 같이 기준 픽셀이고 화면 안으로 민다.
        /// </summary>
        internal static RoundLayout ArrangeRound(float screenWidth, float screenHeight, Vector2 margin, Layout layout,
            Vector2 roundSize, Vector2 announcementSize)
        {
            var scale = Scale(screenWidth, screenHeight);
            var screenW = Mathf.Max(0f, screenWidth);
            var screenH = Mathf.Max(0f, screenHeight);
            var marginX = Mathf.Max(0f, margin.x * scale);
            var marginY = Mathf.Max(0f, margin.y * scale);

            var round = Fit(marginX, marginY, roundSize * scale, screenW, screenH);
            if (round.Overlaps(layout.Base))
            {
                round = Fit(round.x, layout.Base.yMax + RowGap * scale, round.size, screenW, screenH);
            }

            var announcementScaled = announcementSize * scale;
            var announcement = Fit((screenW - announcementScaled.x) * 0.5f,
                screenH * AnnouncementCenterY - announcementScaled.y * 0.5f, announcementScaled, screenW, screenH);
            return new RoundLayout(round, announcement);
        }

        /// <summary>
        /// row번째(0부터) 팀원 줄의 화면 사각형. 내 체력 막대 바로 위부터 RowGap을 두고 위로 쌓는다. 왼쪽은 내 체력 막대와 맞춘다.
        /// 크기는 기준 픽셀이고 Scale만큼 늘리고 줄이며 화면 안으로 민다. GUI 좌표.
        /// </summary>
        internal static Rect ArrangeTeammate(float screenWidth, float screenHeight, Layout layout, Vector2 rowSize,
            int row)
        {
            var scale = Scale(screenWidth, screenHeight);
            var screenW = Mathf.Max(0f, screenWidth);
            var screenH = Mathf.Max(0f, screenHeight);
            var size = rowSize * scale;
            var gap = RowGap * scale;
            var y = layout.Player.yMin - (size.y + gap) * (Mathf.Max(0, row) + 1);
            return Fit(layout.Player.xMin, y, size, screenW, screenH);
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

        /// <summary>방에서 시작을 기다리는 중. 대기 화면(Game.Connect)이 화면을 덮으므로 HUD를 그리지 않는다. OnGUI는 늘 그 위에 그려진다.</summary>
        internal static bool IsWaiting => MatchViews.Match != null && MatchViews.Match.State == MatchState.Waiting;

        private void OnGUI()
        {
            // 값을 한 프레임에 한 번만 읽고 그리게 Repaint에서만 그린다.
            if (Event.current.type != EventType.Repaint || IsWaiting)
            {
                return;
            }

            var readout = Read();
            var visibleTeammates = ReadTeammates();
            if (!readout.Player.Visible && !readout.Base.Visible && !readout.Wave.Visible && !readout.Round.Visible
                && visibleTeammates.Count == 0)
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

            if (visibleTeammates.Count > 0)
            {
                // 팀원 줄은 작은 글자로 그리고, 뒤에 그리는 항목을 위해 글자 크기를 되돌린다. 쓰러졌으면 막대를 비운다.
                var teammateScaledSize = ScaledFontSize(teammateFontSize, screenWidth, screenHeight);
                textStyle.fontSize = teammateScaledSize;
                shadowStyle.fontSize = teammateScaledSize;
                for (var row = 0; row < visibleTeammates.Count; row++)
                {
                    var teammate = visibleTeammates[row];
                    TeammateText(row, teammate);
                    var rect = ArrangeTeammate(screenWidth, screenHeight, layout, teammateRowSize, row);
                    DrawPanel(rect, teammate.Downed ? 0f : teammate.Health.Ratio, teammateColor,
                        teammateTexts[row].Content, scale);
                }

                textStyle.fontSize = scaledFontSize;
                shadowStyle.fontSize = scaledFontSize;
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

            if (readout.Round.Visible)
            {
                var roundLayout = ArrangeRound(screenWidth, screenHeight, margin, layout, roundBoxSize, announcementSize);
                RoundText(readout.Round);
                DrawPanel(roundLayout.Round, 0f, Color.clear, roundContent, scale);
                if (AnnouncementText(readout.Round) != null)
                {
                    // 연출은 큰 글자로 그리고, 뒤에 그리는 항목을 위해 글자 크기를 되돌린다.
                    var announcementScaledSize = ScaledFontSize(announcementFontSize, screenWidth, screenHeight);
                    textStyle.fontSize = announcementScaledSize;
                    shadowStyle.fontSize = announcementScaledSize;
                    DrawPanel(roundLayout.Announcement, 0f, Color.clear, announcementContent, scale);
                    textStyle.fontSize = scaledFontSize;
                    shadowStyle.fontSize = scaledFontSize;
                }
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

        // 팀원 줄 하나의 글자 캐시. 이름, 체력, 쓰러짐이 바뀔 때만 다시 만든다(다른 항목과 같은 이유).
        // 이름은 내용으로 비교한다. 네트워크 뷰가 같은 이름을 매번 새 문자열로 줘도 다시 만들지 않는다.
        private sealed class TeammateLabel
        {
            public readonly GUIContent Content = new GUIContent();
            private string text;
            private string name;
            private int current;
            private int max;
            private bool downed;

            public string Get(HudTeammate teammate)
            {
                if (text == null || !string.Equals(teammate.Name, name, StringComparison.Ordinal)
                    || teammate.Health.Current != current || teammate.Health.Max != max || teammate.Downed != downed)
                {
                    name = teammate.Name;
                    current = teammate.Health.Current;
                    max = teammate.Health.Max;
                    downed = teammate.Downed;
                    text = downed ? $"{name}  {DownedText}" : $"{name}  {current} / {max}";
                    Content.text = text;
                }

                return text;
            }
        }
    }
}
