using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 표시를 화면과 나란하게 돌린다(월드 공간 체력바 등). 프리팹 맨 위가 아니라 그 자식에 붙인다
    /// (맨 위는 UnitFeedback이 유닛에 붙이는 자리라 그대로 둔다). 기준은 Camera.main이고, 없으면 아무 일도 하지 않는다.
    /// <para>
    /// 거리 보정(Scale With Distance): 카메라가 Full Size Distance보다 멀면 거리에 비례해 키워 화면에서 같은 크기로 보이게 한다.
    /// Max Scale배까지만 키우고 그보다 멀면 다시 작아진다. 이 오브젝트의 자리를 중심으로 커지므로, 머리 위 표시는
    /// 이 오브젝트를 머리 높이에 두고 그림을 그 위(자식의 로컬 y)에 두면 커질 때 몸을 가리지 않고 위로 올라간다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FeedbackBillboard : MonoBehaviour
    {
        [Tooltip("켜면 멀리서도 읽히도록 거리에 따라 키운다. 끄면 항상 프리팹 크기 그대로(멀수록 작게 보인다).")]
        [SerializeField] private bool scaleWithDistance = true;

        [Tooltip("이 거리(m)까지는 프리팹 크기 그대로. 더 멀면 화면에서 이 거리일 때의 크기로 보이게 키운다.")]
        [SerializeField, Min(0.1f)] private float fullSizeDistance = 15f;

        [Tooltip("가장 크게 키우는 배율. 1이면 키우지 않는다.")]
        [SerializeField, Min(1f)] private float maxScale = 2.5f;

        private Vector3 baseScale;
        private bool hasBaseScale;

        private void LateUpdate()
        {
            Face(Camera.main);
        }

        /// <summary>camera를 향해 돌리고 거리 보정을 한다. 씬에서는 LateUpdate가 Camera.main으로 매 프레임 부른다.</summary>
        internal void Face(Camera camera)
        {
            if (camera == null)
            {
                return;
            }

            if (!hasBaseScale)
            {
                baseScale = transform.localScale;
                hasBaseScale = true;
            }

            var cameraTransform = camera.transform;
            transform.rotation = cameraTransform.rotation;
            var scale = scaleWithDistance
                ? ScaleFor(Vector3.Distance(cameraTransform.position, transform.position), fullSizeDistance, maxScale)
                : 1f;
            transform.localScale = baseScale * scale;
        }

        /// <summary>거리 보정 배율. fullSizeDistance까지 1, 그 뒤로 거리에 비례, maxScale에서 멈춘다.</summary>
        internal static float ScaleFor(float distance, float fullSizeDistance, float maxScale)
        {
            if (!(fullSizeDistance > 0f) || !(distance > fullSizeDistance))
            {
                return 1f;
            }

            return Mathf.Min(distance / fullSizeDistance, Mathf.Max(1f, maxScale));
        }
    }
}
