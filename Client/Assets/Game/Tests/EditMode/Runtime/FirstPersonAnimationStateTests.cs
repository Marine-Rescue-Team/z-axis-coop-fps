using Game.Runtime.Feedback;
using NUnit.Framework;

namespace Game.Runtime.Tests
{
    // 1인칭 팔 애니메이션 값 계산(#245): 이동 무게, 반동 수와 쏘기 무게, 재장전 동작 위치.
    public class FirstPersonAnimationStateTests
    {
        private const float Dt = 1f / 60f;

        private static FirstPersonAnimationState NewState()
        {
            var state = new FirstPersonAnimationState(FirstPersonAnimationSettings.Default);
            state.Step(Dt, default);
            return state;
        }

        private static void Run(FirstPersonAnimationState state, float seconds, FirstPersonAnimationInput input)
        {
            for (var t = 0f; t < seconds; t += Dt)
            {
                state.Step(Dt, input);
            }
        }

        [Test]
        public void Move_BlendsInOnTheGround_AndOutWhenStoppedOrAirborne()
        {
            var settings = FirstPersonAnimationSettings.Default;
            var state = NewState();
            Assert.That(state.MoveWeight, Is.EqualTo(0f));

            var walking = new FirstPersonAnimationInput { PlanarSpeed = 5f, Grounded = true };
            state.Step(Dt, walking);
            Assert.That(state.MoveWeight, Is.GreaterThan(0f).And.LessThan(1f));
            Run(state, settings.moveBlendTime, walking);
            Assert.That(state.MoveWeight, Is.EqualTo(1f));

            Run(state, settings.moveBlendTime + Dt, new FirstPersonAnimationInput { PlanarSpeed = 5f, Grounded = false });
            Assert.That(state.MoveWeight, Is.EqualTo(0f), "공중에서는 대기");

            Run(state, settings.moveBlendTime + Dt, walking);
            Run(state, settings.moveBlendTime + Dt,
                new FirstPersonAnimationInput { PlanarSpeed = settings.moveSpeedThreshold * 0.5f, Grounded = true });
            Assert.That(state.MoveWeight, Is.EqualTo(0f), "기준보다 느리면 대기");
        }

        [Test]
        public void Shots_KickOncePerShot_AndFireWeightHoldsThenFades()
        {
            var settings = FirstPersonAnimationSettings.Default;
            var state = NewState();

            state.Step(Dt, new FirstPersonAnimationInput { ShotCount = 2 });
            Assert.That(state.KicksThisFrame, Is.EqualTo(2));
            Assert.That(state.FireWeight, Is.EqualTo(1f));

            state.Step(Dt, new FirstPersonAnimationInput { ShotCount = 2 });
            Assert.That(state.KicksThisFrame, Is.EqualTo(0));

            Run(state, settings.fireHoldTime - 2 * Dt, new FirstPersonAnimationInput { ShotCount = 2 });
            Assert.That(state.FireWeight, Is.EqualTo(1f), "마지막 발 뒤 클립 길이 동안은 다 보인다");

            Run(state, settings.fireBlendOutTime + 3 * Dt, new FirstPersonAnimationInput { ShotCount = 2 });
            Assert.That(state.FireWeight, Is.EqualTo(0f));
            Assert.That(state.TotalKicks, Is.EqualTo(2));
        }

        [Test]
        public void ShotSourceChange_OrFirstStep_SetsBaselineWithoutKick()
        {
            var state = new FirstPersonAnimationState(FirstPersonAnimationSettings.Default);
            state.Step(Dt, new FirstPersonAnimationInput { ShotCount = 7 });
            Assert.That(state.KicksThisFrame, Is.EqualTo(0), "첫 Step은 기준만 잡는다");

            state.Step(Dt, new FirstPersonAnimationInput { ShotCount = 3, ShotSourceChanged = true });
            Assert.That(state.KicksThisFrame, Is.EqualTo(0), "새 무기 뷰");

            state.Step(Dt, new FirstPersonAnimationInput { ShotCount = 4 });
            Assert.That(state.KicksThisFrame, Is.EqualTo(1));
            Assert.That(state.TotalKicks, Is.EqualTo(1));
        }

        [Test]
        public void Reload_PlaysAtTheReloadProgress_AndStopsTheStepItEnds()
        {
            var state = NewState();
            state.Step(Dt, new FirstPersonAnimationInput { Reloading = true, ReloadProgress = 0f });
            Assert.That(state.ReloadWeight, Is.EqualTo(1f));
            Assert.That(state.ReloadTime, Is.EqualTo(0f));

            // 진행 값을 그대로 동작 위치로 쓴다. 배율이 바뀌어 진행이 빨라져도 같다.
            state.Step(Dt, new FirstPersonAnimationInput { Reloading = true, ReloadProgress = 0.4f });
            Assert.That(state.ReloadTime, Is.EqualTo(0.4f));
            state.Step(Dt, new FirstPersonAnimationInput { Reloading = true, ReloadProgress = 0.999f });
            Assert.That(state.ReloadTime, Is.EqualTo(0.999f));

            // 탄창이 찬 Step: 재장전이 꺼지면 바로 뺀다.
            state.Step(Dt, new FirstPersonAnimationInput { Reloading = false, ReloadProgress = 0f });
            Assert.That(state.ReloadWeight, Is.EqualTo(0f));
            Assert.That(state.ReloadTime, Is.EqualTo(0f));
        }
    }
}
