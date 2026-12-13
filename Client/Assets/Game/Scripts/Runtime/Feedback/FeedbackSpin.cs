using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>표시를 제자리에서 돌린다(기절 표시의 머리 위를 도는 조각 등). 로컬 Y축 기준.</summary>
    [DisallowMultipleComponent]
    public sealed class FeedbackSpin : MonoBehaviour
    {
        [Tooltip("1초에 도는 각도. 음수면 반대로 돈다.")]
        [SerializeField] private float degreesPerSecond = 240f;

        private void Update()
        {
            transform.Rotate(0f, degreesPerSecond * Time.deltaTime, 0f, Space.Self);
        }
    }
}
