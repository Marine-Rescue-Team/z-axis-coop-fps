namespace Game.Runtime
{
    /// <summary>
    /// HUD의 팀원 줄(#202)이 보는 팀원 한 명(내 플레이어가 아닌 플레이어). 이름과 유닛 상태(체력, 쓰러짐)의 읽기 전용 뷰다.
    /// 혼자 하는 판에는 팀원이 없다. 멀티플레이의 클라에서 네트워크 쪽이 서버가 보낸 값으로 채운다(MatchViews.Teammates).
    /// </summary>
    public interface ITeammateView
    {
        /// <summary>화면에 보일 이름.</summary>
        string Name { get; }

        /// <summary>그 팀원의 유닛 상태. 없으면 null(HUD에 보이지 않는다).</summary>
        IUnitView Unit { get; }
    }
}
