using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 두 점이 필요한 표시(탄 궤적 등). 연결 컴포넌트가 프리팹을 띄운 직후, 인스턴스(자식 포함)의 모든 구현에 한 번 부른다.
    /// from, to는 월드 좌표다. 탄 궤적이면 from = 총구 위치, to = 맞은 지점(빗나가면 레이 원점 + 방향 × 최대 길이).
    /// </summary>
    public interface IFeedbackLine
    {
        void SetLine(Vector3 from, Vector3 to);
    }
}
