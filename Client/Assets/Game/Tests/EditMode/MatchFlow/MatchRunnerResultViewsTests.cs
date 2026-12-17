using System.Reflection;
using Game.Core;
using Game.Runtime;
using NUnit.Framework;
using UnityEditor;

namespace Game.MatchFlow.Tests
{
    // 결과 화면(#202)이 읽는 판 상태 뷰(MatchViews.Match)와 버튼 요청(MatchViews.Requests)을 MatchRunner가 채우고 비우는지 본다.
    // EditMode에서는 Start와 OnDestroy가 불리지 않으므로 판은 Restart로 만들고, 파괴는 OnDestroy 메시지를 대신 보낸다.
    public class MatchRunnerResultViewsTests
    {
        private MatchFlowTestObjects objects;

        [SetUp]
        public void SetUp()
        {
            objects = new MatchFlowTestObjects();
            ClearViews();
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
            ClearViews();
        }

        private static void ClearViews()
        {
            MatchViews.LocalPlayer = null;
            MatchViews.Base = null;
            MatchViews.Rounds = null;
            MatchViews.Match = null;
            MatchViews.Requests = null;
        }

        private static void SendOnDestroy(MatchRunner runner)
        {
            typeof(MatchRunner).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(runner, null);
        }

        private static void LoseByBase(Match match)
        {
            match.Base.TakeDamage(new DamageInfo(match.Base.MaxDurability, DamageKind.NormalAttack));
        }

        [Test]
        public void NewMatch_FillsMatchViewAndRequests()
        {
            var runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();

            runner.Restart();

            Assert.That(MatchViews.Match, Is.Not.Null);
            Assert.That(MatchViews.Match.State, Is.EqualTo(MatchState.InProgress));
            Assert.That(MatchViews.Match.IsEnded, Is.False);
            Assert.That(MatchViews.Requests, Is.SameAs(runner));
        }

        [Test]
        public void MatchView_FollowsLoss_AndRestartGivesNewView()
        {
            var runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();
            runner.Restart();
            var first = MatchViews.Match;
            var changes = 0;
            first.StateChanged += () => changes++;

            LoseByBase(runner.Current);

            Assert.That(first.State, Is.EqualTo(MatchState.Lost));
            Assert.That(first.IsEnded, Is.True);
            Assert.That(changes, Is.EqualTo(1));

            runner.Restart();

            Assert.That(MatchViews.Match, Is.Not.SameAs(first));
            Assert.That(MatchViews.Match.State, Is.EqualTo(MatchState.InProgress));
            Assert.That(MatchViews.Requests, Is.SameAs(runner));
        }

        [Test]
        public void CanRestart_OnlyAfterLoss_AndRequestRestartStartsNewMatch()
        {
            var runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();
            Assert.That(runner.CanRestart, Is.False, "판이 없다");

            runner.Restart();
            var running = runner.Current;
            Assert.That(runner.CanRestart, Is.False, "진행 중");
            runner.RequestRestart();
            Assert.That(runner.Current, Is.SameAs(running), "진행 중에는 재시작하지 않는다");

            LoseByBase(running);
            Assert.That(runner.CanRestart, Is.True);
            runner.RequestRestart();

            Assert.That(runner.Current, Is.Not.SameAs(running));
            Assert.That(runner.Current.State, Is.EqualTo(MatchState.InProgress));
            Assert.That(runner.CanRestart, Is.False);
        }

        [Test]
        public void CanLeaveToMain_FalseWithoutSceneName_TrueWithIt()
        {
            var runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();
            runner.Restart();
            var match = runner.Current;

            Assert.That(runner.CanLeaveToMain, Is.False);
            runner.RequestLeaveToMain();
            Assert.That(runner.Current, Is.SameAs(match), "씬 이름이 없으면 아무 일도 없다");

            var serialized = new SerializedObject(runner);
            serialized.FindProperty("mainSceneName").stringValue = "Main";
            serialized.ApplyModifiedPropertiesWithoutUndo();

            Assert.That(runner.CanLeaveToMain, Is.True);
        }

        [Test]
        public void Destroy_ClearsOwnViews_ButNotOthers()
        {
            var runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();
            runner.Restart();

            SendOnDestroy(runner);

            Assert.That(MatchViews.Match, Is.Null);
            Assert.That(MatchViews.Requests, Is.Null);

            // 다른 쪽(예: 네트워크)이 넣은 뷰와 요청은 비우지 않는다.
            var other = objects.NewGameObject("Other").AddComponent<MatchRunner>();
            runner.Restart();
            other.Restart();
            var otherView = MatchViews.Match;

            SendOnDestroy(runner);

            Assert.That(MatchViews.Match, Is.SameAs(otherView));
            Assert.That(MatchViews.Requests, Is.SameAs(other));
        }

        [Test]
        public void CoreMatchStateView_ReadsMatch_AndForwardsEventsUntilLastHandlerLeaves()
        {
            var match = new Match(100);
            var view = new CoreMatchStateView(match);
            var count = 0;
            void Handler() => count++;

            Assert.That(view.State, Is.EqualTo(MatchState.Waiting));
            view.StateChanged += Handler;
            match.Start();
            Assert.That(view.State, Is.EqualTo(MatchState.InProgress));
            Assert.That(count, Is.EqualTo(1));

            view.StateChanged -= Handler;
            LoseByBase(match);

            Assert.That(view.State, Is.EqualTo(MatchState.Lost));
            Assert.That(view.IsEnded, Is.True);
            Assert.That(count, Is.EqualTo(1));
        }
    }
}
