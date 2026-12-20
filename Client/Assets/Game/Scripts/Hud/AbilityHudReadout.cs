using System;
using Game.Core;
using Game.Runtime;

namespace Game.Hud
{
    /// <summary>
    /// 스킬 칸 HUD(#212)에 그릴 값. 내 캐릭터의 스킬 뷰(IAbilitiesView)에서 그 순간의 값만 읽어 만든다. 규칙은 바꾸지 않는다.
    /// 모든 캐릭터가 스킬 1, 스킬 2, 궁극기 세 자리를 가지므로 캐릭터 종류와 상관없이 같은 세 칸이다. 이름은 뷰가 주는 캐릭터 데이터의 값이다.
    /// 화면과 상관없는 계산이라 UnityEngine을 쓰지 않는다.
    /// </summary>
    public readonly struct AbilityHudReadout
    {
        /// <summary>그릴 것이 있는지. 스킬 뷰가 없으면 false.</summary>
        public bool Visible { get; }

        public AbilityHudSlot Skill1 { get; }
        public AbilityHudSlot Skill2 { get; }
        public AbilityHudSlot Ultimate { get; }

        private AbilityHudReadout(AbilityHudSlot skill1, AbilityHudSlot skill2, AbilityHudSlot ultimate)
        {
            Visible = true;
            Skill1 = skill1;
            Skill2 = skill2;
            Ultimate = ultimate;
        }

        /// <summary>그 자리의 칸.</summary>
        public AbilityHudSlot this[AbilitySlot slot]
        {
            get
            {
                switch (slot)
                {
                    case AbilitySlot.Skill1:
                        return Skill1;
                    case AbilitySlot.Skill2:
                        return Skill2;
                    case AbilitySlot.Ultimate:
                        return Ultimate;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(slot));
                }
            }
        }

        /// <param name="view">내 캐릭터의 스킬. null이면 아무것도 그리지 않는다.</param>
        /// <param name="match">
        /// 지금 판의 상태(#202). 판이 끝났으면 모든 칸을 사용 불가(Blocked)로 보인다. 끝난 판에서는 스킬 입력이 꺼지기 때문이다.
        /// null이면 보지 않는다.
        /// </param>
        public static AbilityHudReadout From(IAbilitiesView view, IMatchStateView match = null)
        {
            if (view == null)
            {
                return default;
            }

            var ended = match != null && match.IsEnded;
            var gaugePercent = Percent(view.GaugeCurrent, view.GaugeMax);
            var gaugeFull = view.GaugeMax > 0 && view.GaugeCurrent >= view.GaugeMax;
            return new AbilityHudReadout(
                AbilityHudSlot.From(AbilitySlot.Skill1, view.Get(AbilitySlot.Skill1), 0, true, ended),
                AbilityHudSlot.From(AbilitySlot.Skill2, view.Get(AbilitySlot.Skill2), 0, true, ended),
                AbilityHudSlot.From(AbilitySlot.Ultimate, view.Get(AbilitySlot.Ultimate), gaugePercent, gaugeFull,
                    ended));
        }

        /// <summary>
        /// 자리의 키 이름. 모든 캐릭터가 같다. 기획서 "조작키와 화면 구성"과 PlayerControls 입력 에셋의 Skill1(왼쪽 Shift),
        /// Skill2(E), Ultimate(Q)와 같아야 한다(테스트가 입력 에셋과 맞는지 본다). 키 바꾸기가 생기면 입력 에셋에서 읽게 바꾼다.
        /// </summary>
        public static string KeyOf(AbilitySlot slot)
        {
            switch (slot)
            {
                case AbilitySlot.Skill1:
                    return "Shift";
                case AbilitySlot.Skill2:
                    return "E";
                case AbilitySlot.Ultimate:
                    return "Q";
                default:
                    throw new ArgumentOutOfRangeException(nameof(slot));
            }
        }

        /// <summary>current / max를 0~100 정수 퍼센트로 내림한 값. 가득 찼을 때만 100이다. max가 0 이하이면 0.</summary>
        public static int Percent(int current, int max)
        {
            if (max <= 0)
            {
                return 0;
            }

            return (int)Math.Clamp((long)current * 100 / max, 0L, 100L);
        }

        /// <summary>
        /// 남은 초를 0.1초 단위로 올림한 값(×10). 아직 남아 있으면 0이 되지 않는다(0.0초로 보이며 기다리는 일이 없게).
        /// 0 이하나 NaN이면 0.
        /// </summary>
        public static int Tenths(float seconds)
        {
            if (!(seconds > 0f))
            {
                return 0;
            }

            // float 오차로 3.0이 3.0000002가 되어 3.1로 올라가는 일을 막는다.
            return (int)Math.Ceiling(Math.Round(seconds * 10.0, 3));
        }
    }

    /// <summary>스킬 칸 하나의 상태. 위에서부터 먼저 맞는 것이다.</summary>
    public enum AbilityHudPhase
    {
        /// <summary>효과가 켜져 있다. 남은 지속 시간을 보인다. 재사용 대기는 끝난 뒤부터 세므로 이때는 보이지 않는다.</summary>
        Active,

        /// <summary>재사용 대기 중이다. 남은 대기 시간을 보인다.</summary>
        Cooldown,

        /// <summary>궁극기 게이지가 차는 중이다.</summary>
        Charging,

        /// <summary>지금 쓸 수 있다.</summary>
        Ready,

        /// <summary>준비는 됐지만 지금은 쓸 수 없다(쓰러짐, 공용 간격). 판이 끝났으면 모든 칸이 이것이다(#202).</summary>
        Blocked,
    }

    /// <summary>스킬 칸 하나의 값. default는 보이지 않는 칸이다(그 자리에 스킬이 없다).</summary>
    public readonly struct AbilityHudSlot
    {
        public bool Visible { get; }
        public AbilitySlot Slot { get; }

        /// <summary>스킬 이름(캐릭터 데이터).</summary>
        public string Name { get; }

        /// <summary>키 이름(AbilityHudReadout.KeyOf).</summary>
        public string Key { get; }

        public AbilityHudPhase Phase { get; }

        /// <summary>Active면 남은 지속, Cooldown이면 남은 대기, 초. 그 밖에는 0.</summary>
        public float Remaining { get; }

        /// <summary>Remaining을 0.1초 단위로 올림한 값(×10). 글자에 쓴다.</summary>
        public int RemainingTenths { get; }

        /// <summary>
        /// 막대를 채울 비율, 0~1. Active는 남은 지속의 비율(줄어든다), Cooldown은 대기가 지난 비율(늘어난다),
        /// Charging은 게이지 비율, Ready는 1, Blocked는 0.
        /// </summary>
        public float Fill { get; }

        public bool IsUltimate => Slot == AbilitySlot.Ultimate;

        /// <summary>궁극기 게이지, 0~100(내림). 궁극기 칸에서만 의미 있다.</summary>
        public int GaugePercent { get; }

        private AbilityHudSlot(AbilitySlot slot, string name, AbilityHudPhase phase, float remaining, float fill,
            int gaugePercent)
        {
            Visible = true;
            Slot = slot;
            Name = name ?? string.Empty;
            Key = AbilityHudReadout.KeyOf(slot);
            Phase = phase;
            Remaining = Math.Max(0f, remaining);
            RemainingTenths = AbilityHudReadout.Tenths(remaining);
            Fill = float.IsNaN(fill) ? 0f : Math.Clamp(fill, 0f, 1f);
            GaugePercent = gaugePercent;
        }

        /// <param name="gaugePercent">궁극기 게이지 퍼센트. 스킬 칸은 0.</param>
        /// <param name="gaugeFull">궁극기 게이지가 가득인지. 스킬 칸은 true(게이지와 상관없다).</param>
        /// <param name="matchEnded">판이 끝났는지. 끝났으면 다른 상태와 상관없이 Blocked다.</param>
        internal static AbilityHudSlot From(AbilitySlot slot, AbilitySlotState state, int gaugePercent, bool gaugeFull,
            bool matchEnded = false)
        {
            if (!state.IsAssigned)
            {
                return default;
            }

            if (matchEnded)
            {
                return new AbilityHudSlot(slot, state.Name, AbilityHudPhase.Blocked, 0f, 0f, gaugePercent);
            }

            // 켜져 있는 동안 CooldownRemaining은 대기 전체 그대로라(#106) 켜짐을 먼저 본다.
            if (state.IsActive)
            {
                return new AbilityHudSlot(slot, state.Name, AbilityHudPhase.Active, state.ActiveRemaining,
                    Ratio(state.ActiveRemaining, state.Duration), gaugePercent);
            }

            if (state.CooldownRemaining > 0f)
            {
                return new AbilityHudSlot(slot, state.Name, AbilityHudPhase.Cooldown, state.CooldownRemaining,
                    1f - Ratio(state.CooldownRemaining, state.Cooldown), gaugePercent);
            }

            if (!gaugeFull)
            {
                return new AbilityHudSlot(slot, state.Name, AbilityHudPhase.Charging, 0f, gaugePercent / 100f,
                    gaugePercent);
            }

            return state.CanUse
                ? new AbilityHudSlot(slot, state.Name, AbilityHudPhase.Ready, 0f, 1f, gaugePercent)
                : new AbilityHudSlot(slot, state.Name, AbilityHudPhase.Blocked, 0f, 0f, gaugePercent);
        }

        // part / whole을 0~1로. whole이 0 이하이면 0.
        private static float Ratio(float part, float whole)
        {
            return whole > 0f ? Math.Clamp(part / whole, 0f, 1f) : 0f;
        }
    }
}
