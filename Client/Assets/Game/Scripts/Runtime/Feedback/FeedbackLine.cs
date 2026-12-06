using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>IFeedbackLine의 임시 구현. 같은 오브젝트의 LineRenderer를 월드 좌표 두 점(from → to)으로 맞춘다.</summary>
    [RequireComponent(typeof(LineRenderer))]
    public sealed class FeedbackLine : MonoBehaviour, IFeedbackLine
    {
        public void SetLine(Vector3 from, Vector3 to)
        {
            var line = GetComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
        }
    }
}
