using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 엠버 몸 모델(애니메이터가 있는 오브젝트)에 붙어 클립의 애니메이션 이벤트를 받는다(#219).
    /// 받은 이벤트는 부모의 EmberKitDriver에 넘기기만 한다. 규칙은 EmberKit에 있다.
    /// <list type="bullet">
    /// <item>HornCallRelease: Ember_HornCall 클립에서 든 팔이 내려오는 순간. 방울 호령 효과를 건다(EmberKitDriver.ReleaseHornCall).
    /// 이벤트 시각은 모델 임포트 설정(Animation 탭의 Events)에서 옮길 수 있다. 이벤트가 오지 않아도(애니메이터가 꺼짐, 동작이 미뤄짐·끊김)
    /// 코어가 최대 시전 시간(EmberKitAsset.hornCallWindUp)에 스스로 걸고, 이미 걸린 뒤의 이벤트는 아무 일도 하지 않는다.
    /// 몸의 CharacterAnimationDriver가 그 동작을 끊었으면(돌진, 시전 취소, 새 판) 클립이 아직 돌며 보낸 이벤트는 넘기지 않는다.
    /// 끊긴 동작은 지금 시전의 동작이 아니므로, 그 이벤트가 새 시전을 앞당기면 안 된다.</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EmberAnimationEvents : MonoBehaviour
    {
        /// <summary>Ember_HornCall 클립의 이벤트 함수 이름. 클립 이벤트와 같아야 한다(테스트가 본다).</summary>
        public const string HornCallReleaseEvent = nameof(HornCallRelease);

        private EmberKitDriver driver;
        private Feedback.CharacterAnimationDriver animationDriver;

        /// <summary>애니메이션 이벤트가 부른다. 방울 호령 시전을 마치고 효과를 건다.</summary>
        public void HornCallRelease()
        {
            if (driver == null)
            {
                driver = GetComponentInParent<EmberKitDriver>();
            }

            if (animationDriver == null)
            {
                animationDriver = GetComponentInParent<Feedback.CharacterAnimationDriver>();
            }

            // 끊긴 동작(앞 판, 돌진, 취소)의 이벤트는 버린다. 효과는 코어가 최대 시전 시간에 건다.
            if (animationDriver != null && !animationDriver.IsHornCallGesturePlaying)
            {
                return;
            }

            if (driver != null)
            {
                driver.ReleaseHornCall();
            }
        }
    }
}
