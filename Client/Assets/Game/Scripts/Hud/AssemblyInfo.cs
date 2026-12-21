using System.Runtime.CompilerServices;

// 그릴 문자열과 화면 좌표 계산은 OnGUI 밖에서 확인할 수 있게 EditMode 테스트에 연다.
[assembly: InternalsVisibleTo("Game.Hud.Tests")]

// 결과 화면의 버튼 사각형(Arrange)을 PlayMode 테스트의 가상 마우스가 누를 곳으로 쓴다(#202).
[assembly: InternalsVisibleTo("Game.PlayMode.Tests")]
