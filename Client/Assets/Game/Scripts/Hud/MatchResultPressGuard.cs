using Game.Core;

namespace Game.Hud
{
    /// <summary>
    /// 결과 화면(#202)의 버튼을 한 번 누르면, 판 상태가 바뀌거나 Cooldown초가 지날 때까지 같은 버튼을 다시 보내지 않게 막는다.
    /// 멀티플레이의 요청은 비동기라 답이 오기 전까지 CanRestart가 그대로일 수 있고, 씬 불러오기는 프레임 끝에 일어나므로 그 사이 연타가 겹쳐 가지 않게 한다.
    /// 화면이 사라지면(Reset) 막음을 지운다.
    /// </summary>
    internal sealed class MatchResultPressGuard
    {
        /// <summary>같은 버튼을 다시 보낼 수 있기까지의 초.</summary>
        public const float Cooldown = 1f;

        private bool hasLast;
        private MatchResultButton lastButton;
        private MatchState lastState;
        private float lastTime;

        /// <summary>지금 button을 보내도 되는지.</summary>
        public bool CanSend(MatchResultButton button, MatchState state, float now)
        {
            return !hasLast || button != lastButton || state != lastState || now - lastTime >= Cooldown;
        }

        /// <summary>button을 보냈다.</summary>
        public void Sent(MatchResultButton button, MatchState state, float now)
        {
            hasLast = true;
            lastButton = button;
            lastState = state;
            lastTime = now;
        }

        public void Reset()
        {
            hasLast = false;
        }
    }
}
