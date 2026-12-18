using System.Runtime.CompilerServices;

// 배치 데이터와 산출물 경로를 EditMode 테스트에서 읽는다.
[assembly: InternalsVisibleTo("Game.Maps.Tests")]
// 한 판 씬(Match)이 이 맵을 쓴다(#84). 그 씬의 구성 테스트가 맵 프리팹 경로와 입구 배치를 읽는다.
[assembly: InternalsVisibleTo("Game.MatchScene.Tests")]
// 웨이브 툴(#203)이 라운드 입구 수를 이 맵의 입구 수와 비교한다.
[assembly: InternalsVisibleTo("Game.WaveTool.Editor")]
