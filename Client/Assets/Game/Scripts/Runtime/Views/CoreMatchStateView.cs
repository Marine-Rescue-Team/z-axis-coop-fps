using System;
using Game.Core;

namespace Game.Runtime
{
    /// <summary>코어 Match로 채우는 IMatchStateView. 값은 읽을 때마다 Match에서 읽는다. 규칙은 바꾸지 않는다.</summary>
    public sealed class CoreMatchStateView : IMatchStateView
    {
        private readonly Match match;

        public CoreMatchStateView(Match match)
        {
            this.match = match ?? throw new ArgumentNullException(nameof(match));
        }

        public MatchState State => match.State;

        public bool IsEnded => match.IsEnded;
    }
}
