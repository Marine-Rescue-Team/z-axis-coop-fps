namespace Game.Hud
{
    /// <summary>
    /// 결과 화면(#202)이 클릭을 받기 시작하는 때를 정한다. 화면이 보이기 시작한 뒤 delay초(unscaled)가 지난 뒤
    /// 새로 눌린 클릭(누른 순간)만 받는다. 그래서 화면이 뜨기 전(예: Esc로 커서를 푼 채 쏘던 클릭)이나 기다리는 동안 눌러
    /// 계속 누르고 있는 버튼은 버튼 입력이 되지 않는다. 그 버튼은 떼고 다시 눌러야 한다.
    /// 화면이 보이기 시작한 때를 알도록 매 프레임 부른다.
    /// </summary>
    internal sealed class MatchResultClickGate
    {
        private bool shown;
        private float shownAt;

        /// <summary>한 프레임. 이번 프레임의 클릭을 버튼 입력으로 받으면 true.</summary>
        /// <param name="visible">결과 화면이 보이는지.</param>
        /// <param name="now">지금 시각(unscaled 초).</param>
        /// <param name="delay">보이기 시작한 뒤 클릭을 받지 않는 초.</param>
        /// <param name="pressedThisFrame">이번 프레임에 새로 눌렸는지(누르고 있는 것은 아니다).</param>
        public bool Accept(bool visible, float now, float delay, bool pressedThisFrame)
        {
            if (!visible)
            {
                shown = false;
                return false;
            }

            if (!shown)
            {
                shown = true;
                shownAt = now;
            }

            return pressedThisFrame && now - shownAt >= delay;
        }
    }
}
