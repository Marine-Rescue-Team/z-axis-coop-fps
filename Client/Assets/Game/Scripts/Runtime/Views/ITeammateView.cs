namespace Game.Runtime
{
    /// <summary>
    /// HUD의 팀원 줄(#202)이 보는 팀원 한 명(내 플레이어가 아닌 플레이어). 이름과 유닛 상태(체력, 쓰러짐)의 읽기 전용 뷰다.
    /// 혼자 하는 판에는 팀원이 없다. 유닛이 이어진 남의 캐릭터(EmberPlayer)가 스스로 MatchViews.Teammates에 넣는다(#194).
    /// </summary>
    public interface ITeammateView
    {
        /// <summary>화면에 보일 이름.</summary>
        string Name { get; }

        /// <summary>그 팀원의 유닛 상태. 없으면 null(HUD에 보이지 않는다).</summary>
        IUnitView Unit { get; }
    }
}
