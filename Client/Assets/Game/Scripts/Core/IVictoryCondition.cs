namespace Game.Core
{
    /// <summary>
    /// 한 판의 승리 조건(예: 3라운드에서 보스 3명 처치). Match.Tick이 진행 중일 때만 묻는다.
    /// 거점이 남아 있는지는 Match가 따로 보장하므로 조건에 넣지 않아도 된다.
    /// </summary>
    public interface IVictoryCondition
    {
        /// <summary>지금 승리 조건을 채웠는지. 상태를 바꾸지 않고 답만 한다.</summary>
        bool IsMet(Match match);
    }
}
