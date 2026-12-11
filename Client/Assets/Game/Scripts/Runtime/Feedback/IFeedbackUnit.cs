using Game.Core;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 유닛의 상태를 읽어 보이는 표시(체력바, 기절 남은 시간 등). UnitFeedback이 지속 표시 프리팹을 띄운 직후,
    /// 인스턴스(자식 포함)의 모든 구현에 한 번 부른다. 표시는 읽기만 하고 유닛을 바꾸지 않는다.
    /// </summary>
    public interface IFeedbackUnit
    {
        void SetUnit(Unit unit);
    }
}
