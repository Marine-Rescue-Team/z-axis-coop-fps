using System.Collections;
using Game.Core;
using Game.MatchFlow;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Game.PlayMode.Tests
{
    /// <summary>
    /// 한 판의 흐름(#84). 거점 0 → 패배 → Enter 재시작은 실제 한 판 씬(Match.unity)을 열어 그 씬의 MatchRunner, MatchRestartInput,
    /// EmberPlayer로 본다. 가짜 산타 처치 → 승리(#296)도 그 씬에서 본다. 쓰러짐 → 부활은 코드로 지은 장면에서 부활 지점과 대기 시간을 정해 본다.
    /// 적이 거점을 깎는 대신 테스트가 거점에 피해를 넣는다(시험 씬의 B 키와 같다).
    /// </summary>
    public class MatchFlowPlayTests : PlayTestFixture
    {
        private const string MatchScenePath = "Assets/Game/Scenes/Match/Match.unity";

        [UnityTest]
        public IEnumerator MatchScene_GateZero_Defeat_EnterRestarts()
        {
            yield return LoadScene(MatchScenePath);
            var runner = Object.FindAnyObjectByType<MatchRunner>();
            var player = Object.FindAnyObjectByType<EmberPlayer>();
            Assert.That(runner, Is.Not.Null, "Match 씬에 MatchRunner가 있다");
            Assert.That(player, Is.Not.Null, "Match 씬에 EmberPlayer가 있다");
            yield return WaitUntil(() => runner.Current != null && player.Match == runner.Current, 1f, "판이 시작되고 엠버가 붙는다");

            var first = runner.Current;
            var moveInput = player.GetComponent<PlayerMoveInput>();
            Assert.That(first.State, Is.EqualTo(MatchState.InProgress));

            // 진행 중에는 Enter를 눌러도 다시 시작하지 않는다.
            yield return Tap(Key.Enter);
            yield return null;
            Assert.That(runner.Current, Is.SameAs(first), "진행 중 Enter는 무시한다");

            first.Base.TakeDamage(new DamageInfo(first.Base.CurrentDurability, DamageKind.NormalAttack));
            yield return null;
            Assert.That(first.State, Is.EqualTo(MatchState.Lost), "거점이 0이 되면 패배한다");
            Assert.That(first.EndReason, Is.EqualTo(MatchEndReason.BaseDestroyed));
            Assert.That(moveInput.enabled, Is.False, "판이 끝나면 이동 입력을 끈다");

            yield return Tap(Key.Enter);
            yield return WaitUntil(() => runner.Current != first, 0.5f, "Enter로 새 판을 시작한다");
            yield return null;

            var second = runner.Current;
            Assert.That(second.State, Is.EqualTo(MatchState.InProgress));
            Assert.That(second.Base.CurrentDurability, Is.EqualTo(second.Base.MaxDurability), "거점은 처음 체력이다");
            Assert.That(runner.Player.State, Is.EqualTo(UnitLifeState.Alive));
            Assert.That(player.Match, Is.SameAs(second), "엠버가 새 판에 붙는다");
            Assert.That(player.Kit.Hero.Unit, Is.SameAs(runner.Player));
            Assert.That(moveInput.enabled, Is.True, "새 판에서 이동 입력을 다시 켠다");
            Assert.That(MatchViews.Base, Is.Not.Null.And.Property("CurrentDurability").EqualTo(second.Base.MaxDurability),
                "HUD가 읽는 거점 뷰도 새 판의 것이다");
        }

        // 가짜 산타 처치 → 승리(#296). 실제 씬의 판 계획과 WaveSpawner가 내보낸 보스로 본다. 최종전 보스 구간까지는 F9로 간다.
        // 총 대신 테스트가 가짜 산타에 피해를 넣는다.
        [UnityTest]
        public IEnumerator MatchScene_FakeSantaDown_WinsWithOtherEnemiesAlive()
        {
            yield return LoadScene(MatchScenePath);
            var runner = Object.FindAnyObjectByType<MatchRunner>();
            yield return WaitUntil(() => runner.Current != null && runner.Rounds != null, 1f, "판이 시작된다");

            // 구간은 라운드마다 많아야 세 번 넘긴다.
            for (var i = 0; i < runner.Rounds.RoundCount * 3
                && !(runner.Rounds.IsFinalRound && runner.Rounds.Section == RoundSection.Boss); i++)
            {
                yield return Tap(Key.F9);
                yield return null;
            }

            Assert.That(runner.Rounds.IsFinalRound && runner.Rounds.Section == RoundSection.Boss, Is.True, "최종전 보스 구간");
            Unit fakeSanta = null;
            foreach (var link in Object.FindObjectsByType<UnitLink>(FindObjectsSortMode.None))
            {
                if (link.name.StartsWith("FakeSanta") && link.Unit != null && link.Unit.State == UnitLifeState.Alive)
                {
                    fakeSanta = link.Unit;
                }
            }

            Assert.That(fakeSanta, Is.Not.Null, "최종전에 가짜 산타가 나와 있다");
            Assert.That(runner.Rounds.AliveBossCount, Is.GreaterThan(1), "다른 보스도 나와 있다");
            Assert.That(runner.Current.State, Is.EqualTo(MatchState.InProgress));

            fakeSanta.TakeDamage(new DamageInfo(fakeSanta.MaxHealth, DamageKind.NormalAttack));
            yield return null;
            yield return null;

            Assert.That(runner.Current.State, Is.EqualTo(MatchState.Won), "가짜 산타를 처치하면 바로 승리한다");
            Assert.That(runner.Current.Registry.CountAlive(Team.Enemy), Is.GreaterThan(0), "다른 보스는 남아 있다");
        }

        // 쓰러지면 움직이지 못하고(혼자인 판은 패배하지 않는다), 부활 대기 뒤 팀 부활 지점에서 무적으로 되살아나 다시 걷는다.
        [UnityTest]
        public IEnumerator Downed_RevivesAtRevivePoint_AndWalksAgain()
        {
            var revivePoint = new Vector3(-4f, 0f, 0f);
            TestStage.Floor();
            yield return SpawnEmber(new Vector3(3f, 0f, 0f), 0f,
                "{\"playerReviveDelay\":2,\"playerReviveInvincibleDuration\":3,\"playerRevivePoint\":" +
                JsonUtility.ToJson(revivePoint) + "}");
            var unit = Runner.Player;

            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.NormalAttack));
            Assert.That(unit.State, Is.EqualTo(UnitLifeState.Downed));
            HoldKeys(Key.W);
            var downedAt = Ember.transform.position;
            yield return WaitSeconds(1f);
            Assert.That(TestStage.Flat(Ember.transform.position - downedAt), Is.LessThan(0.05f), "쓰러진 동안은 움직이지 않는다");
            Assert.That(Runner.Current.State, Is.EqualTo(MatchState.InProgress), "혼자인 판은 쓰러져도 패배하지 않는다");

            yield return WaitUntil(() => unit.State == UnitLifeState.Alive, 1.5f, "부활 대기(2초) 뒤 되살아난다");
            yield return null;
            var revivedAt = Ember.transform.position;
            TestContext.WriteLine("downedAt=" + downedAt.ToString("F3") + " revivedAt=" + revivedAt.ToString("F3"));
            Assert.That(TestStage.Flat(revivedAt - revivePoint), Is.LessThan(0.6f), "팀 부활 지점으로 옮겨진다");
            Assert.That(unit.IsInvincible, Is.True, "부활 직후 무적이다");
            Assert.That(unit.CurrentHealth, Is.EqualTo(unit.MaxHealth));

            yield return WaitSeconds(0.5f);
            Assert.That(TestStage.Flat(Ember.transform.position - revivedAt), Is.GreaterThan(1f), "되살아나면 다시 걷는다");
        }
    }
}
