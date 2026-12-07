using System.Linq;
using Game.Core;
using NUnit.Framework;

namespace Game.MatchFlow.Tests
{
    // EditMode에서는 Start가 불리지 않으므로 Restart로 판을 만든다.
    public class MatchRestartInputTests
    {
        private MatchFlowTestObjects objects;

        [SetUp]
        public void SetUp()
        {
            objects = new MatchFlowTestObjects();
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void DefaultBinding_IsEnterAndNumpadEnter()
        {
            var input = objects.NewGameObject("Match").AddComponent<MatchRestartInput>();

            var paths = input.RestartAction.bindings.Select(binding => binding.path).ToArray();

            Assert.That(paths, Is.EquivalentTo(new[] { "<Keyboard>/enter", "<Keyboard>/numpadEnter" }));
        }

        [Test]
        public void TryRestart_WhileInProgress_DoesNothing()
        {
            var (runner, input) = CreateRunnerWithInput();
            runner.Restart();
            var match = runner.Current;

            Assert.That(input.TryRestart(), Is.False);
            Assert.That(runner.Current, Is.SameAs(match));
            Assert.That(match.State, Is.EqualTo(MatchState.InProgress));
        }

        [Test]
        public void TryRestart_AfterLoss_StartsNewMatch()
        {
            var (runner, input) = CreateRunnerWithInput();
            runner.Restart();
            var lost = runner.Current;
            lost.Base.TakeDamage(new DamageInfo(lost.Base.MaxDurability, DamageKind.NormalAttack));
            Assume.That(lost.State, Is.EqualTo(MatchState.Lost));

            Assert.That(input.TryRestart(), Is.True);
            Assert.That(runner.Current, Is.Not.SameAs(lost));
            Assert.That(runner.Current.State, Is.EqualTo(MatchState.InProgress));
            Assert.That(runner.Current.Base.CurrentDurability, Is.EqualTo(runner.Current.Base.MaxDurability));
        }

        [Test]
        public void TryRestart_BeforeFirstMatch_DoesNothing()
        {
            var (runner, input) = CreateRunnerWithInput();

            Assert.That(input.TryRestart(), Is.False);
            Assert.That(runner.Current, Is.Null);
        }

        [Test]
        public void TryRestart_WithoutRunner_DoesNothing()
        {
            var input = objects.NewGameObject("Match").AddComponent<MatchRestartInput>();

            Assert.That(input.TryRestart(), Is.False);
        }

        private (MatchRunner Runner, MatchRestartInput Input) CreateRunnerWithInput()
        {
            var gameObject = objects.NewGameObject("Match");
            var runner = gameObject.AddComponent<MatchRunner>();
            var input = gameObject.AddComponent<MatchRestartInput>();
            MatchFlowTestObjects.Set(input, "runner", runner);
            return (runner, input);
        }
    }
}
