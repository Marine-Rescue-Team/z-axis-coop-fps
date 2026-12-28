using System.Collections;
using Game.Core;
using Game.Hud;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Game.PlayMode.Tests
{
    /// <summary>
    /// 결과 화면(#202)을 실제 입력 경로로 누른다. 가상 마우스(Input System)의 상태 이벤트를 넣으면 그 프레임의 입력 갱신에서 반영되어
    /// MatchResultScreen.Update가 Mouse.current로 읽는다(빌드에서 OnGUI가 마우스 이벤트를 받지 않는 설정이라 이 경로만 쓴다).
    /// 실제 엠버 프리팹(PlayerLook, PlayerWeapon)과 실제 HUD 프리팹을 놓고, 패배는 테스트가 거점에 피해를 넣어 만든다.
    /// </summary>
    public class ResultScreenPlayTests : PlayTestFixture
    {
        private const string HudPrefabPath = "Assets/Game/Prefabs/UI/MatchHud.prefab";

        // 결과 화면이 클릭을 받기 시작할 때까지 기다리는 초(MatchResultScreen.clickDelay 기본 0.4초보다 조금 길게).
        private const float ClickWait = 0.5f;

        private Mouse mouse;
        private int shots;

        public override void Setup()
        {
            base.Setup();
            mouse = InputSystem.AddDevice<Mouse>();
            shots = 0;
        }

        private IEnumerator SpawnMatchWithHud()
        {
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero);
            Object.Instantiate(LoadPrefab(HudPrefabPath)).name = "MatchHud";
            Ember.GetComponent<PlayerWeapon>().Shot += (weapon, shot) => shots++;
            QueueMouse(new Vector2(10f, 10f), false);
            yield return null;
            yield return null;
        }

        private void QueueMouse(Vector2 screenPosition, bool leftDown, Vector2 delta = default)
        {
            var state = new MouseState { position = screenPosition, delta = delta }.WithButton(MouseButton.Left, leftDown);
            InputSystem.QueueStateEvent(mouse, state);
        }

        private void Lose()
        {
            Runner.Current.Base.TakeDamage(new DamageInfo(Runner.Current.Base.CurrentDurability, DamageKind.NormalAttack));
        }

        // 결과 화면의 그 버튼 가운데를 Input System 화면 좌표(왼쪽 아래가 0)로.
        private static Vector2 ButtonCenter(MatchResultButton button)
        {
            var screen = Object.FindAnyObjectByType<MatchResultScreen>();
            var layout = screen.ArrangeOnScreen(MatchResultScreen.Read());
            var center = button == MatchResultButton.Restart ? layout.Restart.center : layout.LeaveToMain.center;
            return new Vector2(center.x, Screen.height - center.y);
        }

        [UnityTest]
        public IEnumerator Defeat_ClickOutside_DoesNothing_ClickRestart_StartsNewMatchAndRelocks()
        {
            yield return SpawnMatchWithHud();
            TestContext.WriteLine("screen=" + Screen.width + "x" + Screen.height + " lock=" + Cursor.lockState);
            var lockedBefore = Cursor.lockState;
            var lost = Runner.Current;
            Lose();
            yield return null;

            Assert.That(MatchResultScreen.Read().ShowRestart, Is.True);
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None), "결과 화면이 뜨면 커서를 푼다");
            Assert.That(Cursor.visible, Is.True);
            Assert.That(CursorClaims.IsClaimed, Is.True);

            // 화면이 뜬 직후(clickDelay 안)에 재시작 버튼을 눌러도 받지 않는다. 그동안 누르고 있던 버튼도 떼기 전까지 받지 않는다.
            var early = ButtonCenter(MatchResultButton.Restart);
            QueueMouse(early, true);
            yield return null;
            Assert.That(Runner.Current, Is.SameAs(lost), "화면이 뜬 직후의 클릭은 받지 않는다");
            yield return new WaitForSecondsRealtime(ClickWait);
            Assert.That(Runner.Current, Is.SameAs(lost), "기다리는 동안 누르고 있던 버튼은 받지 않는다");
            QueueMouse(early, false);
            yield return null;

            // 버튼 바깥을 눌렀다 뗀다(마우스를 움직이며). 아무 요청도 가지 않고, PlayerLook이 커서를 잠그거나 시점을 돌리지 않는다.
            var yaw = Ember.transform.eulerAngles.y;
            var outside = new Vector2(5f, 5f);
            QueueMouse(outside, true);
            yield return null;
            QueueMouse(outside, false, new Vector2(300f, 0f));
            yield return null;
            yield return null;
            Assert.That(Runner.Current, Is.SameAs(lost), "바깥 클릭은 재시작하지 않는다");
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None), "바깥 클릭을 떼도 커서가 잠기지 않는다");
            Assert.That(Ember.transform.eulerAngles.y, Is.EqualTo(yaw).Within(1e-3f), "시점이 돌지 않는다");

            // 재시작 버튼을 누른 채로 몇 프레임 둔다. 새 판이 시작되고, 누른 클릭은 새 판의 사격으로 나가지 않는다.
            var restart = ButtonCenter(MatchResultButton.Restart);
            QueueMouse(restart, true);
            yield return null;
            Assert.That(Runner.Current, Is.Not.SameAs(lost), "재시작 버튼을 누르면 새 판이 시작된다");
            Assert.That(Runner.Current.State, Is.EqualTo(MatchState.InProgress));
            yield return WaitFrames(5);
            QueueMouse(restart, false);
            yield return WaitFrames(3);

            Assert.That(shots, Is.Zero, "재시작을 누른 클릭이 새 판의 첫 발로 나가지 않는다");
            Assert.That(MatchResultScreen.Read().Visible, Is.False);
            Assert.That(CursorClaims.IsClaimed, Is.False);
            Assert.That(Cursor.lockState, Is.EqualTo(lockedBefore), "커서를 화면이 뜨기 전 상태로 되돌린다");
        }

        // 재시작을 누르고 곧바로(다음 프레임) 다시 누른 클릭도 새 판의 첫 발로 나가지 않는다.
        // 그 뒤 따로 누른 클릭은 정상 사격이다(커서가 잠겨 있으면).
        [UnityTest]
        public IEnumerator Defeat_RestartThenImmediateReclick_DoesNotFire()
        {
            yield return SpawnMatchWithHud();
            var lost = Runner.Current;
            Lose();
            yield return null;
            yield return new WaitForSecondsRealtime(ClickWait);

            var restart = ButtonCenter(MatchResultButton.Restart);
            QueueMouse(restart, true);
            yield return null;
            Assert.That(Runner.Current, Is.Not.SameAs(lost));

            // 다음 프레임의 입력 갱신 하나 안에서 뗐다가 다시 누른다.
            QueueMouse(restart, false);
            QueueMouse(restart, true);
            yield return null;
            QueueMouse(restart, false);
            yield return WaitFrames(3);
            Assert.That(shots, Is.Zero, "재시작 직후의 빠른 재클릭이 새 판의 첫 발로 나가지 않는다");

            if (Cursor.lockState == CursorLockMode.Locked)
            {
                QueueMouse(restart, true);
                yield return WaitFrames(2);
                QueueMouse(restart, false);
                yield return null;
                Assert.That(shots, Is.GreaterThan(0), "따로 누른 클릭은 쏜다(이 테스트가 사격을 볼 수 있다는 확인)");
            }
            else
            {
                TestContext.WriteLine("커서를 잠글 수 없는 실행 환경이라 사격 확인은 건너뛴다. lock=" + Cursor.lockState);
            }
        }
    }
}
