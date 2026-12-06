namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 범위 표시(방울 호령 범위 등). 연결 컴포넌트가 프리팹을 띄운 직후, 인스턴스(자식 포함)의 모든 구현에 한 번 부른다.
    /// radius는 반경, m(코어 정의의 값, 예: EmberKitDefinition.HornCallRadius).
    /// </summary>
    public interface IFeedbackRadius
    {
        void SetRadius(float radius);
    }
}
