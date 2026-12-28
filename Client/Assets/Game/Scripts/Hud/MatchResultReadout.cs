using Game.Core;
using Game.Runtime;

namespace Game.Hud
{
    /// <summary>결과 화면의 종류(#202).</summary>
    public enum MatchResultKind
    {
        /// <summary>판이 없거나 진행 중. 결과 화면을 보이지 않는다.</summary>
        None,

        Won,

        Lost,
    }

    /// <summary>결과 화면의 버튼(#202).</summary>
    public enum MatchResultButton
    {
        Restart,
        LeaveToMain,
    }

    /// <summary>
    /// 결과 화면(#202)에 그릴 값. 판 상태 뷰와 판 요청에서 그 순간의 값만 읽어 만든다. 규칙은 바꾸지 않는다.
    /// 기획서: 패배 화면은 재시작과 메인으로, 승리 화면은 메인으로. 요청 쪽이 할 수 없다고 답한 버튼(Can... false)은 보이지 않는다.
    /// 화면과 상관없는 계산이라 UnityEngine을 쓰지 않는다.
    /// </summary>
    public readonly struct MatchResultReadout
    {
        public const string WonTitle = "승리";
        public const string LostTitle = "패배";

        public MatchResultKind Kind { get; }

        /// <summary>결과 화면을 보이는지. 판이 승리나 패배로 끝났을 때만.</summary>
        public bool Visible => Kind != MatchResultKind.None;

        /// <summary>제목. 보이지 않으면 null.</summary>
        public string Title => Kind == MatchResultKind.Won ? WonTitle : Kind == MatchResultKind.Lost ? LostTitle : null;

        /// <summary>재시작 버튼. 패배 화면이고 재시작을 요청할 수 있을 때만.</summary>
        public bool ShowRestart { get; }

        /// <summary>메인으로 버튼. 결과 화면이고 메인으로 갈 수 있을 때만.</summary>
        public bool ShowLeaveToMain { get; }

        private MatchResultReadout(MatchResultKind kind, bool showRestart, bool showLeaveToMain)
        {
            Kind = kind;
            ShowRestart = showRestart;
            ShowLeaveToMain = showLeaveToMain;
        }

        /// <summary>그 버튼을 보이는지.</summary>
        public bool Shows(MatchResultButton button)
        {
            return button == MatchResultButton.Restart ? ShowRestart : ShowLeaveToMain;
        }

        /// <param name="match">지금 판의 상태. null이거나 끝나지 않았으면 보이지 않는다.</param>
        /// <param name="requests">버튼이 보낼 요청. null이면 버튼 없이 제목만 보인다.</param>
        public static MatchResultReadout From(IMatchStateView match, IMatchRequests requests)
        {
            if (match == null)
            {
                return default;
            }

            switch (match.State)
            {
                case MatchState.Lost:
                    return new MatchResultReadout(MatchResultKind.Lost, requests != null && requests.CanRestart,
                        requests != null && requests.CanLeaveToMain);
                case MatchState.Won:
                    return new MatchResultReadout(MatchResultKind.Won, false, requests != null && requests.CanLeaveToMain);
                default:
                    return default;
            }
        }

        /// <summary>
        /// 버튼을 누른 것을 요청으로 보낸다. 지금 화면에 그 버튼이 있고 요청 쪽이 지금도 할 수 있다고 답할 때만 보내고 true.
        /// </summary>
        public static bool Press(MatchResultButton button, MatchResultReadout readout, IMatchRequests requests)
        {
            if (requests == null || !readout.Shows(button))
            {
                return false;
            }

            if (button == MatchResultButton.Restart)
            {
                if (!requests.CanRestart)
                {
                    return false;
                }

                requests.RequestRestart();
                return true;
            }

            if (!requests.CanLeaveToMain)
            {
                return false;
            }

            requests.RequestLeaveToMain();
            return true;
        }
    }
}
