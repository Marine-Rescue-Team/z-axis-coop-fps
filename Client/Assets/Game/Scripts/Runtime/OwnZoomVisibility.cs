using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 이 오브젝트와 그 아래 렌더러(파티클, 나중에 생긴 자식 포함)를 내 화면의 줌아웃 3인칭(ThirdPersonZoomView) 동안 어떻게 그릴지(#246).
    /// showWhenBodyVisible이면 3인칭 몸이 다 나타난 뒤(카메라가 bodyFadeEnd보다 멀 때)에만 그리고, 카메라가 가까운 동안은 그리지 않는다
    /// (눈 앞에서 화면을 가리지 않게). 아니면 줌아웃 동안 내내 그리지 않는다. 다른 사람의 화면, 개발용 3인칭, 1인칭에는 그대로 보인다.
    /// 플레이어 아래에 붙는 표시를 띄우는 쪽이 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OwnZoomVisibility : MonoBehaviour
    {
        [Tooltip("3인칭 몸이 다 나타난 뒤에는 내 화면에도 그린다. 끄면 줌아웃 동안 내 화면에서는 그리지 않는다.")]
        public bool showWhenBodyVisible = true;
    }
}
