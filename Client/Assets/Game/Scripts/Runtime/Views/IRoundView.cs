using Game.Core;

namespace Game.Runtime
{
    /// <summary>
    /// 표시 코드(HUD)가 보는 라운드 진행(#211). 지금은 코어 RoundFlow를 감싼 CoreRoundView가 채운다(MatchViews.Rounds).
    /// 멀티플레이의 클라에서는 서버가 보낸 값으로 채운다. 시작·종료 연출을 언제 보일지는 HUD가 이 값으로 정한다.
    /// </summary>
    public interface IRoundView
    {
        /// <summary>지금 라운드 번호. 1부터. 전환 중에는 끝난 라운드의 번호다.</summary>
        int Round { get; }

        int RoundCount { get; }

        /// <summary>지금 라운드의 구간. 전환(Transition)은 1, 2라운드처럼 마지막이 아닌 라운드의 보스를 처치한 뒤에만 온다.</summary>
        RoundSection Section { get; }

        /// <summary>
        /// 지금 라운드의 일반 구간이 시작된 뒤 흐른 시간, 초. 일반 구간이 아니면 0.
        /// 라운드는 일반 구간으로 시작하므로 일반 구간 동안은 라운드 시작부터 흐른 시간과 같다.
        /// </summary>
        float NormalElapsed { get; }
    }
}
