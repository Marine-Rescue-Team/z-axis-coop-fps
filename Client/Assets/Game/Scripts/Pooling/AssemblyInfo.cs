using System.Runtime.CompilerServices;

// Awake에서 부르는 사전 생성 로직을 EditMode 테스트에서 직접 부르기 위해 연다.
[assembly: InternalsVisibleTo("Game.Pooling.Tests")]
