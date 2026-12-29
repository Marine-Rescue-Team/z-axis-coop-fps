using System.Runtime.CompilerServices;

// GateAttackerDriver.Step처럼 Update 안에서만 불리는 로직을 EditMode 테스트에서 직접 부르기 위해 연다.
[assembly: InternalsVisibleTo("Game.Enemies.Tests")]
[assembly: InternalsVisibleTo("Game.Server.Tests")]
[assembly: InternalsVisibleTo("Game.Waves.Tests")]
