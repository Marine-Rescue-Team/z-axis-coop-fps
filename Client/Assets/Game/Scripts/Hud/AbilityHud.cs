using Game.Core;
using Game.Runtime;
using UnityEngine;

namespace Game.Hud
{
    /// <summary>
    /// 내 캐릭터의 스킬 1, 스킬 2, 궁극기 칸(#212). MatchHud와 같은 프리팹에 붙어 같은 모양(어두운 바탕, 채운 막대, 그림자 글자)으로 OnGUI에 그린다.
    /// 규칙은 바꾸지 않는다. 그릴 때마다 MatchViews.LocalAbilities(읽기 전용 뷰)의 지금 값을 읽으므로 새 판의 새 캐릭터에 따로 다시 붙을 필요가 없다.
    /// 캐릭터 종류를 모른다. 세 칸의 이름은 뷰가 주는 캐릭터 데이터의 값이고 키 이름은 모든 캐릭터가 같다(AbilityHudReadout.KeyOf).
    /// 칸마다 키와 이름, 그리고 상태를 보인다: 사용 가능 / 사용 중(남은 지속) / 대기(남은 재사용 대기, 효과가 끝난 순간부터) /
    /// 궁극기 게이지 0~100% / 사용 불가(쓰러짐 등).
    /// 배치는 임시다. 정식 화면 배치는 기획에서 아직 정하지 않았다(기획서 "조작키와 화면 구성"). 지금은 오른쪽 아래에 세 칸을 나란히 둔다.
    /// 크기는 MatchHud와 같이 1920×1080 화면 기준 픽셀 값이고 MatchHud.Scale로 함께 늘리고 줄인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AbilityHud : MonoBehaviour
    {
        [Header("배치 (1920×1080 기준 픽셀, 임시 값)")]
        [Tooltip("글자 크기.")]
        [SerializeField, Min(1)] private int fontSize = 22;

        [Tooltip("화면 가장자리에서 띄우는 거리. x는 오른쪽, y는 아래. MatchHud의 여백과 맞춘다.")]
        [SerializeField] private Vector2 margin = new Vector2(40f, 32f);

        [Tooltip("칸 하나의 크기.")]
        [SerializeField] private Vector2 slotSize = new Vector2(240f, 72f);

        [Tooltip("칸 사이 간격.")]
        [SerializeField, Min(0f)] private float slotGap = 8f;

        [Header("막대 색 (임시 값)")]
        [Tooltip("쓸 수 있을 때.")]
        [SerializeField] private Color readyColor = new Color(0.25f, 0.6f, 0.85f);

        [Tooltip("효과가 켜져 있을 때(남은 지속만큼 줄어든다).")]
        [SerializeField] private Color activeColor = new Color(0.95f, 0.75f, 0.2f);

        [Tooltip("재사용 대기 중일 때(지난 만큼 늘어난다).")]
        [SerializeField] private Color cooldownColor = new Color(0.45f, 0.45f, 0.5f);

        [Tooltip("궁극기 게이지가 차는 중일 때.")]
        [SerializeField] private Color chargingColor = new Color(0.75f, 0.3f, 0.3f);

        internal const string ReadyText = "사용 가능";
        internal const string BlockedText = "사용 불가";

        private static readonly Color BackgroundColor = new Color(0f, 0f, 0f, 0.55f);
        private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.9f);

        private static readonly AbilitySlot[] Slots = { AbilitySlot.Skill1, AbilitySlot.Skill2, AbilitySlot.Ultimate };

        private GUIStyle textStyle;
        private GUIStyle shadowStyle;

        // 칸마다 글자를 값이 바뀔 때만 다시 만든다(MatchHud와 같은 이유).
        private readonly SlotText[] texts = { new SlotText(), new SlotText(), new SlotText() };

        private void Awake()
        {
            // GUILayout을 쓰지 않으므로 Layout 이벤트 처리를 건너뛴다.
            useGUILayout = false;
        }

        /// <summary>지금 그릴 값. 스킬 뷰가 없으면 보이지 않는다. 판이 끝났으면 모든 칸이 사용 불가다(#202).</summary>
        internal static AbilityHudReadout Read()
        {
            return AbilityHudReadout.From(MatchViews.LocalAbilities, MatchViews.Match);
        }

        /// <summary>칸 하나의 글자. 첫 줄은 키와 이름, 둘째 줄은 상태.</summary>
        internal string SlotLabel(AbilityHudSlot slot)
        {
            return texts[(int)slot.Slot].Get(slot);
        }

        /// <summary>칸의 둘째 줄(상태).</summary>
        internal static string StatusText(AbilityHudSlot slot)
        {
            switch (slot.Phase)
            {
                case AbilityHudPhase.Active:
                    return $"사용 중 {Seconds(slot.RemainingTenths)}초";
                case AbilityHudPhase.Cooldown:
                    return $"대기 {Seconds(slot.RemainingTenths)}초";
                case AbilityHudPhase.Charging:
                    return $"{slot.GaugePercent}%";
                case AbilityHudPhase.Ready:
                    return slot.IsUltimate ? $"{slot.GaugePercent}% {ReadyText}" : ReadyText;
                default:
                    return slot.IsUltimate ? $"{slot.GaugePercent}% {BlockedText}" : BlockedText;
            }
        }

        private static string Seconds(int tenths)
        {
            return $"{tenths / 10}.{tenths % 10}";
        }

        /// <summary>
        /// 세 칸(스킬 1, 스킬 2, 궁극기 순, 왼쪽부터)을 오른쪽 아래에 나란히 놓는다. 크기는 기준 픽셀이고 MatchHud.Scale만큼 늘리고 줄인다.
        /// 배율이 폭과 높이 중 좁은 쪽을 따르므로 기본 값이면 어느 화면 비율에서도 왼쪽 아래의 내 체력 막대(MatchHud)와 겹치지 않는다.
        /// 화면 밖으로 나가지 않게 왼쪽·위로 민다. GUI 좌표.
        /// </summary>
        internal static Rect[] Arrange(float screenWidth, float screenHeight, Vector2 margin, Vector2 slotSize,
            float slotGap)
        {
            var scale = MatchHud.Scale(screenWidth, screenHeight);
            var screenW = Mathf.Max(0f, screenWidth);
            var screenH = Mathf.Max(0f, screenHeight);
            var marginX = Mathf.Max(0f, margin.x * scale);
            var marginY = Mathf.Max(0f, margin.y * scale);
            var gap = Mathf.Max(0f, slotGap * scale);
            var size = new Vector2(Mathf.Max(0f, slotSize.x * scale), Mathf.Max(0f, slotSize.y * scale));
            var count = Slots.Length;
            var rowWidth = size.x * count + gap * (count - 1);
            var left = Mathf.Max(0f, screenW - marginX - rowWidth);
            var top = Mathf.Max(0f, screenH - marginY - size.y);

            var rects = new Rect[count];
            for (var i = 0; i < count; i++)
            {
                rects[i] = new Rect(left + (size.x + gap) * i, top, size.x, size.y);
            }

            return rects;
        }

        private Color FillColor(AbilityHudPhase phase)
        {
            switch (phase)
            {
                case AbilityHudPhase.Active:
                    return activeColor;
                case AbilityHudPhase.Cooldown:
                    return cooldownColor;
                case AbilityHudPhase.Charging:
                    return chargingColor;
                case AbilityHudPhase.Ready:
                    return readyColor;
                default:
                    return Color.clear;
            }
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || MatchHud.IsWaiting)
            {
                return;
            }

            var readout = Read();
            if (!readout.Visible)
            {
                return;
            }

            EnsureStyles();
            float screenWidth = Screen.width;
            float screenHeight = Screen.height;
            var rects = Arrange(screenWidth, screenHeight, margin, slotSize, slotGap);
            var scale = MatchHud.Scale(screenWidth, screenHeight);
            var scaledFontSize = MatchHud.ScaledFontSize(fontSize, screenWidth, screenHeight);
            textStyle.fontSize = scaledFontSize;
            shadowStyle.fontSize = scaledFontSize;
            var previousColor = GUI.color;

            for (var i = 0; i < Slots.Length; i++)
            {
                var slot = readout[Slots[i]];
                if (!slot.Visible)
                {
                    continue;
                }

                SlotLabel(slot);
                DrawPanel(rects[i], slot.Fill, FillColor(slot.Phase), texts[i].Content, scale);
            }

            GUI.color = previousColor;
        }

        // MatchHud.DrawPanel과 같은 모양: 어두운 바탕, 비율만큼 채운 막대, 그림자를 깐 글자.
        private void DrawPanel(Rect rect, float fillRatio, Color fillColor, GUIContent content, float scale)
        {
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

        // 칸 하나의 글자 캐시. 이름, 상태, 남은 시간(0.1초 단위), 게이지 퍼센트가 바뀔 때만 다시 만든다.
        private sealed class SlotText
        {
            public readonly GUIContent Content = new GUIContent();
            private string text;
            private string name;
            private AbilityHudPhase phase;
            private int tenths;
            private int percent;

            public string Get(AbilityHudSlot slot)
            {
                if (text == null || !ReferenceEquals(slot.Name, name) || slot.Phase != phase
                    || slot.RemainingTenths != tenths || slot.GaugePercent != percent)
                {
                    name = slot.Name;
                    phase = slot.Phase;
                    tenths = slot.RemainingTenths;
                    percent = slot.GaugePercent;
                    text = $"[{slot.Key}] {slot.Name}\n{StatusText(slot)}";
                    Content.text = text;
                }

                return text;
            }
        }
    }
}
