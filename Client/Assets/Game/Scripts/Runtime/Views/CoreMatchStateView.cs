using System;
using Game.Core;

namespace Game.Runtime
{
    /// <summary>
    /// 코어 Match로 채우는 IMatchStateView. 값은 읽을 때마다 Match에서 읽는다. 규칙은 바꾸지 않는다.
    /// 이벤트는 첫 구독자가 생길 때 Match 이벤트에 붙고 마지막 구독자가 빠지면 떨어진다(CoreGateView와 같다).
    /// </summary>
    public sealed class CoreMatchStateView : IMatchStateView
    {
        private readonly Match match;
        private Action stateChanged;

        public CoreMatchStateView(Match match)
        {
            this.match = match ?? throw new ArgumentNullException(nameof(match));
        }

        public MatchState State => match.State;

        public bool IsEnded => match.IsEnded;

        public event Action StateChanged
        {
            add
            {
                if (value == null)
                {
                    return;
                }

                if (stateChanged == null)
                {
                    match.StateChanged += OnStateChanged;
                }

                stateChanged += value;
            }
            remove
            {
                if (stateChanged == null || value == null)
                {
                    return;
                }

                stateChanged -= value;
                if (stateChanged == null)
                {
                    match.StateChanged -= OnStateChanged;
                }
            }
        }

        private void OnStateChanged(Match source, MatchState state)
        {
            stateChanged?.Invoke();
        }
    }
}
