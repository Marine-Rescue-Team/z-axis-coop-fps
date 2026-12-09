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
    /// 크기는 화면 높이 1080을 기준으로 한 픽셀 값이고, 실제 화면 높이에 비례해 늘리고 줄인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MatchHud : MonoBehaviour
    {
        [Tooltip("판과 내 플레이어를 읽을 MatchRunner. 비우면 켜질 때 씬에서 찾는다. 없으면 내 체력과 거점을 그리지 않는다.")]
        [SerializeField] private MatchRunner matchRunner;

        [Tooltip("웨이브 진행을 읽을 WaveSpawner. 비우면 켜질 때 씬에서 찾는다. 없으면 웨이브를 그리지 않는다.")]
        [SerializeField] private WaveSpawner waveSpawner;

        [Header("배치 (화면 높이 1080 기준 픽셀, 임시 값)")]
        [Tooltip("글자 크기.")]
        [SerializeField, Min(1)] private int fontSize = 26;

        [Tooltip("화면 가장자리에서 띄우는 거리. x는 좌우, y는 위아래.")]
        [SerializeField] private Vector2 margin = new Vector2(40f, 32f);

        [Tooltip("내 체력 막대의 크기.")]
        [SerializeField] private Vector2 playerBarSize = new Vector2(380f, 40f);

        [Tooltip("거점 체력 막대의 크기.")]
        [SerializeField] private Vector2 baseBarSize = new Vector2(640f, 40f);

        [Tooltip("웨이브 표시 칸의 크기.")]
        [SerializeField] private Vector2 waveBoxSize = new Vector2(280f, 48f);

        [Tooltip("내 체력 막대 색. 임시 값.")]
        [SerializeField] private Color playerColor = new Color(0.3f, 0.75f, 0.35f);

        [Tooltip("거점 체력 막대 색. 임시 값.")]
        [SerializeField] private Color baseColor = new Color(0.85f, 0.6f, 0.2f);

        /// <summary>크기 값의 기준 화면 높이, 픽셀.</summary>
        internal const float ReferenceHeight = 1080f;

        internal const string DownedText = "쓰러짐";
        internal const string WaveReadyText = "웨이브 준비";

        // 막대와 글자 뒤의 바탕. 밝은 배경 위에서도 글자가 읽히게 어둡고 반투명하게 깐다.
        private static readonly Color BackgroundColor = new Color(0f, 0f, 0f, 0.55f);
        private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.9f);

        private Texture2D texture;
        private GUIStyle textStyle;
        private GUIStyle shadowStyle;

        // 문자열은 값이 바뀔 때만 다시 만든다. 매 프레임 새 문자열을 만들지 않게 마지막 값을 기억한다.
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

        internal MatchRunner MatchRunner => matchRunner;
        internal WaveSpawner WaveSpawner => waveSpawner;

        private void OnEnable()
        {
            FindMissingReferences();
        }

        private void OnDestroy()
        {
            if (texture == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(texture);
            }
            else
            {
                DestroyImmediate(texture);
            }

            texture = null;
        }

        /// <summary>비어 있는(또는 파괴된) 참조를 씬에서 한 번 찾는다. 못 찾으면 비워 둔다.</summary>
        internal void FindMissingReferences()
        {
            if (matchRunner == null)
            {
                matchRunner = FindFirstObjectByType<MatchRunner>();
            }

            if (waveSpawner == null)
            {
                waveSpawner = FindFirstObjectByType<WaveSpawner>();
            }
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
            }

            return waveText;
        }

        internal enum Anchor
        {
            BottomLeft,
            TopCenter,
            TopRight,
        }

        /// <summary>화면 높이에 맞춘 크기 배율. 높이 1080이면 1.</summary>
        internal static float Scale(float screenHeight)
        {
            return screenHeight > 0f ? screenHeight / ReferenceHeight : 0f;
        }

        /// <summary>글자 크기를 화면 높이에 맞춘다. 1보다 작아지지 않는다.</summary>
        internal static int ScaledFontSize(int fontSize, float screenHeight)
        {
            return Mathf.Max(1, Mathf.RoundToInt(fontSize * Scale(screenHeight)));
        }

        /// <summary>
        /// 기준 크기(size)와 여백(margin)을 화면 높이에 맞춰 늘리고 anchor 자리에 놓은 사각형. GUI 좌표(y가 아래로 커진다).
        /// 화면이 좁아도 밖으로 나가지 않게 크기를 화면에 맞추고 화면 안으로 민다.
        /// </summary>
        internal static Rect Place(Anchor anchor, Vector2 size, Vector2 margin, float screenWidth, float screenHeight)
        {
            var scale = Scale(screenHeight);
            var screenW = Mathf.Max(0f, screenWidth);
            var screenH = Mathf.Max(0f, screenHeight);
            var width = Mathf.Clamp(size.x * scale, 0f, screenW);
            var height = Mathf.Clamp(size.y * scale, 0f, screenH);
            var marginX = Mathf.Max(0f, margin.x * scale);
            var marginY = Mathf.Max(0f, margin.y * scale);

            float x;
            switch (anchor)
            {
                case Anchor.TopCenter:
                    x = (screenW - width) * 0.5f;
                    break;
                case Anchor.TopRight:
                    x = screenW - width - marginX;
                    break;
                default:
                    x = marginX;
                    break;
            }

            var y = anchor == Anchor.BottomLeft ? screenH - height - marginY : marginY;
            x = Mathf.Clamp(x, 0f, screenW - width);
            y = Mathf.Clamp(y, 0f, screenH - height);
            return new Rect(x, y, width, height);
        }

        private void OnGUI()
        {
            // Layout 이벤트에서는 그리지 않는다. 같은 프레임에 값을 두 번 읽지 않게 Repaint에서만 그린다.
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            var readout = Read();
            if (!readout.Player.Visible && !readout.Base.Visible && !readout.Wave.Visible)
            {
                return;
            }

            EnsureResources();
            float screenWidth = Screen.width;
            float screenHeight = Screen.height;
            var scale = Scale(screenHeight);
            var scaledFontSize = ScaledFontSize(fontSize, screenHeight);
            textStyle.fontSize = scaledFontSize;
            shadowStyle.fontSize = scaledFontSize;
            var previousColor = GUI.color;

            if (readout.Player.Visible)
            {
                // 쓰러졌으면 막대를 비운다.
                var ratio = readout.PlayerDowned ? 0f : readout.Player.Ratio;
                DrawPanel(Place(Anchor.BottomLeft, playerBarSize, margin, screenWidth, screenHeight), ratio,
                    playerColor, PlayerText(readout.Player, readout.PlayerDowned), scale);
            }

            if (readout.Base.Visible)
            {
                DrawPanel(Place(Anchor.TopCenter, baseBarSize, margin, screenWidth, screenHeight), readout.Base.Ratio,
                    baseColor, BaseText(readout.Base), scale);
            }

            if (readout.Wave.Visible)
            {
                DrawPanel(Place(Anchor.TopRight, waveBoxSize, margin, screenWidth, screenHeight), 0f,
                    Color.clear, WaveText(readout.Wave), scale);
            }

            GUI.color = previousColor;
        }

        // 어두운 바탕, 비율만큼 채운 막대, 그림자를 깐 글자 순으로 그린다.
        private void DrawPanel(Rect rect, float fillRatio, Color fillColor, string text, float scale)
        {
            GUI.color = BackgroundColor;
            GUI.DrawTexture(rect, texture);
            if (fillRatio > 0f)
            {
                GUI.color = fillColor;
                GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * fillRatio, rect.height), texture);
            }

            GUI.color = Color.white;
            var shadowOffset = Mathf.Max(1f, 2f * scale);
            GUI.Label(new Rect(rect.x + shadowOffset, rect.y + shadowOffset, rect.width, rect.height), text, shadowStyle);
            GUI.Label(rect, text, textStyle);
        }

        // 텍스처와 스타일은 처음 그릴 때 한 번만 만든다. 텍스처는 OnDestroy에서 지운다.
        private void EnsureResources()
        {
            if (texture == null)
            {
                texture = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                texture.SetPixel(0, 0, Color.white);
                texture.Apply();
            }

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
