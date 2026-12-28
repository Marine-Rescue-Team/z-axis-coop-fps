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

            LoseByBase(runner.Current);

            Assert.That(first.State, Is.EqualTo(MatchState.Lost));
            Assert.That(first.IsEnded, Is.True);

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

        private static void SetMainScene(MatchRunner runner, string name)
        {
            var serialized = new SerializedObject(runner);
            serialized.FindProperty("mainSceneName").stringValue = name;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // 메인으로는 씬 이름(앞뒤 공백 제외)이 있고 불러올 수 있을 때만 된다.
        // 불러올 수 있는지는 SceneAvailable(실제로는 Application.CanStreamedLevelBeLoaded)이 정한다.
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("NoSuchScene")]
        [TestCase("Main2")]
        public void CanLeaveToMain_FalseForBlankOrUnbuiltScene(string name)
        {
            var runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();
            runner.SceneAvailable = scene => scene == "Main";
            var loaded = 0;
            runner.SceneLoader = _ => loaded++;
            runner.Restart();
            SetMainScene(runner, name);

            Assert.That(runner.CanLeaveToMain, Is.False);
            runner.RequestLeaveToMain();
            Assert.That(loaded, Is.Zero, "불러올 수 없으면 씬 로드를 부르지 않는다");
        }

        [Test]
        public void RequestLeaveToMain_BuiltScene_LoadsTrimmedName()
        {
            var runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();
            string loaded = null;
            runner.SceneLoader = name => loaded = name;
            string asked = null;
            runner.SceneAvailable = name => (asked = name) == "Main";
            runner.Restart();
            SetMainScene(runner, "  Main ");

            Assert.That(runner.CanLeaveToMain, Is.True);
            runner.RequestLeaveToMain();

            Assert.That(asked, Is.EqualTo("Main"), "공백을 뺀 이름으로 묻는다");
            Assert.That(loaded, Is.EqualTo("Main"));
        }

        // 기본 확인(Application.CanStreamedLevelBeLoaded)은 빌드 설정에 없는 씬을 불러올 수 없다고 본다.
        [Test]
        public void CanLeaveToMain_DefaultCheck_UnknownSceneIsFalse()
        {
            var runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();
            runner.Restart();
            SetMainScene(runner, "NoSuchScene_202");

            Assert.That(runner.CanLeaveToMain, Is.False);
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
        public void CoreMatchStateView_ReadsMatchEachTime()
        {
            var match = new Match(100);
            var view = new CoreMatchStateView(match);

            Assert.That(view.State, Is.EqualTo(MatchState.Waiting));
            Assert.That(view.IsEnded, Is.False);
            match.Start();
            Assert.That(view.State, Is.EqualTo(MatchState.InProgress));

            LoseByBase(match);

            Assert.That(view.State, Is.EqualTo(MatchState.Lost));
            Assert.That(view.IsEnded, Is.True);
        }

        // 재시작 키는 결과 화면의 버튼과 같은 요청 경로(MatchViews.Requests)를 탄다(#202).
        // 네트워크 쪽이 요청을 바꿔 넣으면 키도 그쪽으로 가고, 로컬 러너를 직접 다시 시작하지 않는다.
        [Test]
        public void RestartInput_UsesMatchViewsRequests()
        {
            var gameObject = objects.NewGameObject("Match");
            var runner = gameObject.AddComponent<MatchRunner>();
            var input = gameObject.AddComponent<MatchRestartInput>();
            MatchFlowTestObjects.Set(input, "runner", runner);
            runner.Restart();
            LoseByBase(runner.Current);
            var lost = runner.Current;
            var requests = new FakeRequests();
            MatchViews.Requests = requests;

            Assert.That(input.TryRestart(), Is.False, "요청 쪽이 재시작할 수 없다고 하면 보내지 않는다");
            requests.CanRestart = true;
            Assert.That(input.TryRestart(), Is.True);

            Assert.That(requests.RestartCount, Is.EqualTo(1));
            Assert.That(runner.Current, Is.SameAs(lost), "로컬 러너를 직접 다시 시작하지 않는다");
        }

        [Test]
        public void RestartInput_WithoutRequests_FallsBackToRunner()
        {
            var gameObject = objects.NewGameObject("Match");
            var runner = gameObject.AddComponent<MatchRunner>();
            var input = gameObject.AddComponent<MatchRestartInput>();
            MatchFlowTestObjects.Set(input, "runner", runner);
            runner.Restart();
            LoseByBase(runner.Current);
            var lost = runner.Current;
            MatchViews.Requests = null;

            Assert.That(input.TryRestart(), Is.True);
            Assert.That(runner.Current, Is.Not.SameAs(lost));
        }

        private sealed class FakeRequests : IMatchRequests
        {
            public bool CanRestart { get; set; }
            public bool CanLeaveToMain => false;
            public int RestartCount { get; private set; }

            public void RequestRestart()
            {
                RestartCount++;
            }

            public void RequestLeaveToMain()
            {
            }
        }
    }
}
