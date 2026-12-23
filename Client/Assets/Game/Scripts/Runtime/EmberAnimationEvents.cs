using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 엠버 몸과 1인칭 팔 모델(애니메이터가 있는 오브젝트)에 붙어 클립의 애니메이션 이벤트를 받는다(#219, #261).
    /// HornCallRelease는 방울 호령 클립(Ember_HornCall, Ember_FirstPerson_HornCall)에서 팔이 내려오는 순간의 표시다. 효과를 걸지 않는다(#195):
    /// 효과는 코어가 같은 시각(EmberKitAsset.hornCallWindUp)에 건다. 애니메이션이 없는 서버와 화면이 있는 PC가 같은 때에 걸리게 하기 위해서다.
    /// 받는 함수가 없으면 Unity가 이벤트마다 오류를 남기므로 이 컴포넌트를 둔다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EmberAnimationEvents : MonoBehaviour
    {
        /// <summary>Ember_HornCall 클립의 이벤트 함수 이름. 클립 이벤트와 같아야 한다(테스트가 본다).</summary>
        public const string HornCallReleaseEvent = nameof(HornCallRelease);

        /// <summary>애니메이션 이벤트가 부른다. 아무 일도 하지 않는다.</summary>
        public void HornCallRelease()
        {
        }
    }
}
