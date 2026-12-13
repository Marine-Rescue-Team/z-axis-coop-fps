using System.Runtime.CompilerServices;

// EmberPlayer.Attach처럼 Unity 콜백(Awake)에서만 불리는 연결을 EditMode 테스트에서 직접 부르기 위해 연다.
[assembly: InternalsVisibleTo("Game.MatchFlow.Tests")]
