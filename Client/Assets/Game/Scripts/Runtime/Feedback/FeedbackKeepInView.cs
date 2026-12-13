using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 머리 위 표시가 가까이에서 화면 위로 나가거나 화면을 덮지 않게 한다. 표시 프리팹 맨 위 오브젝트에 붙인다.
    /// 기준은 Camera.main이고, 없으면 띄운 자리 그대로 둔다. 띄운 자리(부모 기준)를 기억해 두고 매 프레임 거기서부터 다시 계산한다.
    /// <para>
    /// 가까울 때 줄이기(Limit Near Size): 카메라가 Near Full Size Distance보다 가까우면 거리에 비례해 줄여,
    /// 화면에서 그 거리일 때의 크기보다 커지지 않게 한다. 띄운 자리를 중심으로 줄어든다.
    /// </para>
    /// <para>
    /// 화면 안에 두기(Keep In View): 표시의 꼭대기(띄운 자리에서 위로 Content Height)가 화면 높이의 Max Viewport Y보다 위로 나가면
    /// 월드 아래쪽으로 내려 그 높이에 맞춘다. Max Drop(m)까지만 내리므로, 유닛의 머리 근처가 화면에 없으면 따라오지 않는다.
    /// 옆으로 벗어났거나 카메라 뒤에 있는 유닛의 표시는 건드리지 않는다.
    /// 내린 표시는 몸과 겹쳐 가려질 수 있어 카메라 쪽으로 Pull Toward Camera(m)만큼 당기고 같은 비율로 줄인다
    /// (카메라에서 보면 크기와 자리가 그대로라 튀지 않는다).
    /// </para>
    /// 한 유닛에 뜨는 표시들(체력바, 기절, 붙잡힘)은 값을 같게 둔다. 그래야 함께 움직인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FeedbackKeepInView : MonoBehaviour
    {
        [Tooltip("켜면 가까이에서 화면을 덮지 않게 줄인다.")]
        [SerializeField] private bool limitNearSize = true;

        [Tooltip("이 거리(m)보다 가까우면 화면에서 이 거리일 때의 크기로 보이게 줄인다.")]
        [SerializeField, Min(0.1f)] private float nearFullSizeDistance = 4f;

        [Tooltip("켜면 표시가 화면 위로 나갈 때 화면 안으로 내린다.")]
        [SerializeField] private bool keepInView = true;

        [Tooltip("표시 꼭대기가 넘지 않을 화면 높이(0 아래 끝 ~ 1 위 끝).")]
        [SerializeField, Range(0.5f, 1f)] private float maxViewportY = 0.92f;

        [Tooltip("띄운 자리에서 표시 꼭대기까지의 높이, m(줄이기 전 프리팹 크기 기준).")]
        [SerializeField, Min(0f)] private float contentHeight = 0.6f;

        [Tooltip("가장 많이 내리는 높이, m. 이보다 더 내려야 하면(유닛 머리 근처가 화면에 없으면) 여기서 멈춘다.")]
        [SerializeField, Min(0f)] private float maxDrop = 1f;

        [Tooltip("내릴 때 몸에 가려지지 않게 카메라 쪽으로 당기는 거리, m. 몸 반지름보다 크게.")]
        [SerializeField, Min(0f)] private float pullTowardCamera = 0.8f;

        // 내릴 수 있는 가장 가파른 시선. 이보다 위를 올려다보면(분모가 작아지면) 내리지 않는다.
        private const float MinDropSlope = 0.2f;

        // 당긴 뒤에도 카메라에서 이 비율만큼은 떨어져 있게 한다(가까운 절단면에 잘리지 않게).
        private const float MinPullRatio = 0.4f;

        private Vector3 restLocalPosition;
        private Vector3 restLocalScale;
        private bool hasRest;

        private void LateUpdate()
        {
            Apply(Camera.main);
        }

        /// <summary>camera 기준으로 자리와 크기를 다시 맞춘다. 씬에서는 LateUpdate가 Camera.main으로 매 프레임 부른다.</summary>
        internal void Apply(Camera camera)
        {
            if (!hasRest)
            {
                // 띄운 쪽(UnitOverheadFeedback)이 부모에 붙인 뒤의 자리와 크기.
                restLocalPosition = transform.localPosition;
                restLocalScale = transform.localScale;
                hasRest = true;
            }

            if (camera == null)
            {
                transform.localPosition = restLocalPosition;
                transform.localScale = restLocalScale;
                return;
            }

            var parent = transform.parent;
            var rest = parent != null ? parent.TransformPoint(restLocalPosition) : restLocalPosition;
            var cameraTransform = camera.transform;
            var cameraPosition = cameraTransform.position;
            var distance = Vector3.Distance(cameraPosition, rest);
            var scale = limitNearSize ? NearScale(distance, nearFullSizeDistance) : 1f;

            var position = rest;
            if (keepInView && distance > 0f)
            {
                var top = cameraTransform.InverseTransformPoint(rest + Vector3.up * (contentHeight * scale));
                var up = cameraTransform.InverseTransformDirection(Vector3.up);
                var tanLimit = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * (2f * maxViewportY - 1f);
                var drop = DropFor(top.y, top.z, up.y, up.z, tanLimit, maxDrop);
                if (drop > 0f)
                {
                    // 카메라를 중심으로 한 닮음 변환: 화면에서의 자리와 크기는 그대로, 깊이만 가까워진다.
                    var ratio = Mathf.Max(MinPullRatio, (distance - pullTowardCamera) / distance);
                    position = cameraPosition + (rest - Vector3.up * drop - cameraPosition) * ratio;
                    scale *= ratio;
                }
            }

            transform.position = position;
            transform.localScale = restLocalScale * scale;
        }

        /// <summary>가까울 때의 배율. fullSizeDistance 이상이면 1, 더 가까우면 거리에 비례해 줄어든다.</summary>
        internal static float NearScale(float distance, float fullSizeDistance)
        {
            if (!(fullSizeDistance > 0f) || !(distance < fullSizeDistance))
            {
                return 1f;
            }

            return Mathf.Max(0f, distance) / fullSizeDistance;
        }

        /// <summary>
        /// 꼭대기를 화면 상한에 맞추려면 월드 아래로 얼마나 내려야 하는지, m. 값은 카메라 공간 기준이다.
        /// topY·topZ: 꼭대기의 위쪽·앞쪽 좌표. upY·upZ: 월드 위 방향의 위쪽·앞쪽 성분. tanLimit: 상한의 기울기(위쪽 / 앞쪽).
        /// 상한 아래에 있거나, 카메라 뒤에 있거나, 너무 가파르게 올려다보는 중이면 0. maxDrop을 넘지 않는다.
        /// </summary>
        internal static float DropFor(float topY, float topZ, float upY, float upZ, float tanLimit, float maxDrop)
        {
            if (!(topZ > 0f))
            {
                return 0f;
            }

            var slope = upY - tanLimit * upZ;
            if (slope < MinDropSlope)
            {
                return 0f;
            }

            var drop = (topY - tanLimit * topZ) / slope;
            return Mathf.Clamp(drop, 0f, Mathf.Max(0f, maxDrop));
        }
    }
}
