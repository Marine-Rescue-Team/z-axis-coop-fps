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

        // 방울 호령(#261): 시작·미룸·끊기 규칙은 3인칭 몸과 같다.
        private static readonly FirstPersonAnimationInput Casting =
            new FirstPersonAnimationInput { HornCallActive = true, HornCallCasting = true };

        private static readonly FirstPersonAnimationInput HornActive = new FirstPersonAnimationInput { HornCallActive = true };

        [Test]
        public void HornCall_PlaysOnceOverTheClipLength_ThenFadesOut_WhileTheEffectStaysOn()
        {
            var settings = FirstPersonAnimationSettings.Default;
            var state = NewState();

            state.Step(Dt, Casting);
            Assert.That(state.HornCallStarted, Is.True);
            Assert.That(state.HornCallGesturePlaying, Is.True);
            Assert.That(state.HornCallWeight, Is.GreaterThan(0f).And.LessThan(1f), "들어오는 중");

            state.Step(Dt, Casting);
            Assert.That(state.HornCallStarted, Is.False, "한 번만 튼다");
            Run(state, settings.hornCallBlendInTime, Casting);
            Assert.That(state.HornCallWeight, Is.EqualTo(1f));

            // 효과가 걸려 시전이 꺼져도(켜짐은 이어진다) 같은 동작이 이어진다.
            state.Step(Dt, HornActive);
            Assert.That(state.HornCallStarted, Is.False);
            Assert.That(state.HornCallGesturePlaying, Is.True);

            Run(state, settings.hornCallLength, HornActive);
            Assert.That(state.HornCallGesturePlaying, Is.False, "효과(6초) 내내가 아니라 클립 길이 동안 한 번");
            Assert.That(state.HornCallWeight, Is.EqualTo(0f));
            Assert.That(state.TotalHornCalls, Is.EqualTo(1));
        }

        [Test]
        public void HornCall_NewCastWhileThePreviousEffectIsOn_PlaysAgain()
        {
            var state = NewState();
            state.Step(Dt, Casting);
            Run(state, 2f, HornActive);
            state.Step(Dt, Casting);
            Assert.That(state.HornCallStarted, Is.True);
            Assert.That(state.TotalHornCalls, Is.EqualTo(2));
        }

        [Test]
        public void HornCall_CancelledOrNewMatch_CutsTheGesture_AndTheLayerFadesOut()
        {
            var settings = FirstPersonAnimationSettings.Default;
            var state = NewState();
            state.Step(Dt, Casting);
            Run(state, 0.3f, Casting);

            // 효과 없이 꺼짐(시전 중 쓰러짐 등).
            state.Step(Dt, default);
            Assert.That(state.HornCallGesturePlaying, Is.False);
            Run(state, settings.hornCallBlendOutTime + Dt, default);
            Assert.That(state.HornCallWeight, Is.EqualTo(0f), "끊긴 동작의 무게가 남지 않는다");

            // 새 판: 스킬 뷰가 바뀐 Step은 이미 켜진 시전이어도 기준만 잡고 동작을 끊는다.
            state.Step(Dt, Casting);
            Assert.That(state.HornCallGesturePlaying, Is.True);
            state.Step(Dt, new FirstPersonAnimationInput { HornCallActive = true, HornCallCasting = true, KitSourceChanged = true });
            Assert.That(state.HornCallStarted, Is.False);
            Assert.That(state.HornCallGesturePlaying, Is.False);
            Run(state, settings.hornCallBlendOutTime + Dt, Casting);
            Assert.That(state.HornCallWeight, Is.EqualTo(0f));
            Assert.That(state.TotalHornCalls, Is.EqualTo(2), "취소 뒤 새 시전에 한 번, 새 판의 Step에는 틀지 않는다");
        }

        [Test]
        public void HornCall_DuringCharge_WaitsUntilTheChargeEnds_AndAChargeCutsIt()
        {
            var settings = FirstPersonAnimationSettings.Default;
            var state = NewState();
            var castingWhileCharging = new FirstPersonAnimationInput { HornCallActive = true, HornCallCasting = true, Charging = true };

            Run(state, 0.2f, castingWhileCharging);
            Assert.That(state.TotalHornCalls, Is.EqualTo(0), "돌진 중에는 미룬다");
            state.Step(Dt, Casting);
            Assert.That(state.HornCallStarted, Is.True, "돌진이 끝난 Step에 튼다");

            Run(state, 0.3f, Casting);
            state.Step(Dt, castingWhileCharging);
            Assert.That(state.HornCallGesturePlaying, Is.False, "돌진이 하던 동작을 끊는다");
            Run(state, settings.hornCallBlendOutTime + Dt, castingWhileCharging);
            Assert.That(state.HornCallWeight, Is.EqualTo(0f));
            state.Step(Dt, Casting);
            Assert.That(state.HornCallStarted, Is.False, "끊긴 시전은 돌진 뒤에 다시 틀지 않는다(3인칭 몸과 같다)");
        }

        [Test]
        public void HornCall_WithReloadAndShots_LeavesThoseLayersRunningUnderneath()
        {
            // 호령 층은 맨 위에서 덮을 뿐, 아래 재장전·쏘기 값은 그대로 이어지고 호령이 빠지면 다시 보인다.
            var settings = FirstPersonAnimationSettings.Default;
            var state = NewState();
            var input = new FirstPersonAnimationInput
            {
                HornCallActive = true, HornCallCasting = true, Reloading = true, ReloadProgress = 0.3f, ShotCount = 0,
            };
            state.Step(Dt, input);
            Assert.That(state.HornCallStarted, Is.True);
            Assert.That(state.ReloadWeight, Is.EqualTo(1f));
            Assert.That(state.ReloadTime, Is.EqualTo(0.3f));

            input.HornCallCasting = false;
            input.Reloading = false;
            input.ShotCount = 1;
            state.Step(Dt, input);
            Assert.That(state.KicksThisFrame, Is.EqualTo(1));
            Assert.That(state.FireWeight, Is.EqualTo(1f));
            Assert.That(state.ReloadWeight, Is.EqualTo(0f));
            Assert.That(state.HornCallGesturePlaying, Is.True);

            Run(state, settings.hornCallLength, input);
            Assert.That(state.HornCallWeight, Is.EqualTo(0f));
            Assert.That(state.FireWeight, Is.EqualTo(0f));
        }
    }
}
