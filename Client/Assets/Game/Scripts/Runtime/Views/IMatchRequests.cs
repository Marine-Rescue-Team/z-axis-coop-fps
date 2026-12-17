namespace Game.Runtime
{
    /// <summary>
    /// 결과 화면(#202)의 버튼이 판에 보내는 요청. 뷰는 읽기 전용이라 요청은 따로 둔다(MatchViews.Requests).
    /// 지금은 MatchRunner가 채워 바로 실행한다. 멀티플레이에서는 클라의 네트워크 쪽이 "서버에 요청"하는 구현으로 바꿔 넣는다.
    /// </summary>
    public interface IMatchRequests
    {
        /// <summary>지금 재시작을 요청할 수 있는지(패배로 끝난 판). false면 재시작 버튼을 보이지 않는다.</summary>
        bool CanRestart { get; }

        /// <summary>새 판을 요청한다. CanRestart가 false면 아무 일도 하지 않는다.</summary>
        void RequestRestart();

        /// <summary>메인 화면으로 갈 수 있는지. false면 메인으로 버튼을 보이지 않는다.</summary>
        bool CanLeaveToMain { get; }

        /// <summary>메인 화면으로 간다. CanLeaveToMain이 false면 아무 일도 하지 않는다.</summary>
        void RequestLeaveToMain();
    }
}
