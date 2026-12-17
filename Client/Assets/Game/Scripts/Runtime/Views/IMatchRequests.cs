namespace Game.Runtime
{
    /// <summary>
    /// 결과 화면(#202)의 버튼과 재시작 키(MatchRestartInput)가 판에 보내는 요청. 뷰는 읽기 전용이라 요청은 따로 둔다(MatchViews.Requests).
    /// 지금은 MatchRunner가 채워 바로 실행한다. 멀티플레이에서는 클라의 네트워크 쪽이 "서버에 요청"하는 구현으로 바꿔 넣는다.
    /// 그때는 그 PC에서 로컬 MatchRunner가 돌지 않아야 한다(돌면 새 판마다 이 자리를 자기 것으로 덮어쓴다).
    /// 재시작 권한(방장만 / 전원 / 투표, 기획 미정)과 "요청을 보내고 답을 기다리는 중" 같은 상태는 그 구현의 CanRestart가 정한다.
    /// 결과 화면은 같은 버튼을 판 상태가 바뀌거나 1초가 지날 때까지 다시 보내지 않으므로, 요청이 비동기여도 연타로 겹쳐 보내지 않는다.
    /// </summary>
    public interface IMatchRequests
    {
        /// <summary>지금 재시작을 요청할 수 있는지(지금은 패배로 끝난 판). false면 재시작 버튼을 보이지 않는다.</summary>
        bool CanRestart { get; }

        /// <summary>새 판을 요청한다. CanRestart가 false면 아무 일도 하지 않는다.</summary>
        void RequestRestart();

        /// <summary>메인 화면으로 갈 수 있는지. false면 메인으로 버튼을 보이지 않는다.</summary>
        bool CanLeaveToMain { get; }

        /// <summary>메인 화면으로 간다. CanLeaveToMain이 false면 아무 일도 하지 않는다.</summary>
        void RequestLeaveToMain();
    }
}
