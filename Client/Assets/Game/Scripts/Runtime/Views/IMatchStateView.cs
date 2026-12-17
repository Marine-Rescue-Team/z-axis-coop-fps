using System;
using Game.Core;

namespace Game.Runtime
{
    /// <summary>
    /// 표시 코드(HUD, 결과 화면)가 보는 판 상태(#202, network-boundary.md 3.6의 A안). 지금은 코어 Match를 감싼 CoreMatchStateView가 채운다
    /// (MatchViews.Match). 멀티플레이의 클라에서는 서버가 보낸 값으로 채운다. 그래서 이벤트는 코어 객체를 넘기지 않는다.
    /// </summary>
    public interface IMatchStateView
    {
        MatchState State { get; }

        /// <summary>승리나 패배로 끝났는지.</summary>
        bool IsEnded { get; }

        /// <summary>상태가 바뀌었다. 지금 상태는 State에서 읽는다.</summary>
        event Action StateChanged;
    }
}
