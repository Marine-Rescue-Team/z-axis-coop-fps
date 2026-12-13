using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// IFeedbackRadius의 임시 구현. 이 오브젝트의 localScale x·z를 지름(2 × radius)으로 맞춘다. y는 그대로 둔다.
    /// 그래서 이 오브젝트의 모양은 지름 1m(스케일 1일 때)로 만든다.
    /// </summary>
    public sealed class FeedbackRadiusScale : MonoBehaviour, IFeedbackRadius
    {
        public void SetRadius(float radius)
        {
            var diameter = Mathf.Max(0f, radius) * 2f;
            var scale = transform.localScale;
            transform.localScale = new Vector3(diameter, scale.y, diameter);
        }
    }
}
