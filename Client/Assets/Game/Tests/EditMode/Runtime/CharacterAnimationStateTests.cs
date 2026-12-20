using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // 캐릭터 애니메이션 값 계산(#219): 몸 기준 속도, 부드럽게 따라가기, 블렌드와 재생 속도, 발마다의 반동, 쏘기 층 무게, 방울 호령 동작, 돌진.
    public class CharacterAnimationStateTests
    {
        private const float Dt = 1f / 60f;

        private static CharacterAnimationSettings Settings => CharacterAnimationSettings.Default;

        private static CharacterAnimationInput Input(Vector3 velocity = default, bool charging = false, int shots = 0,
            bool shotSourceChanged = false, bool hornCall = false, bool kitChanged = false, bool casting = false)
        {
            return new CharacterAnimationInput
            {
                Velocity = velocity,
                Forward = Vector3.forward,
                Charging = charging,
                ShotCount = shots,
                ShotSourceChanged = shotSourceChanged,
                HornCallActive = hornCall || casting,
                HornCallCasting = casting,
                KitSourceChanged = kitChanged,
            };
        }

        private static void Run(CharacterAnimationState state, float seconds, CharacterAnimationInput input)
        {
            for (var t = 0f; t < seconds; t += Dt)
            {
                state.Step(Dt, input);
            }
        }

        [Test]
        public void ToLocalPlanar_UsesBodyFacing()
        {
            var right = CharacterAnimationState.ToLocalPlanar(new Vector3(2f, 5f, 0f), Vector3.forward);
            Assert.That(right.x, Is.EqualTo(2f).Within(1e-5f));
            Assert.That(right.y, Is.EqualTo(0f).Within(1e-5f));

            // 오른쪽(+X)을 보고 +X로 가면 앞으로 가는 것이다.
            var ahead = CharacterAnimationState.ToLocalPlanar(new Vector3(3f, 0f, 0f), Vector3.right);
            Assert.That(ahead.x, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(ahead.y, Is.EqualTo(3f).Within(1e-5f));

            // +X를 보고 +Z로 가면 왼쪽이다.
            var left = CharacterAnimationState.ToLocalPlanar(new Vector3(0f, 0f, 1f), Vector3.right);
            Assert.That(left.x, Is.EqualTo(-1f).Within(1e-5f));
        }

        [Test]
        public void Velocity_IsSmoothed_NotSnapped()
        {
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Input(new Vector3(0f, 0f, 5.5f)));
            Assert.That(state.SmoothedVelocity.y, Is.GreaterThan(0f).And.LessThan(1.5f));

            Run(state, 1f, Input(new Vector3(0f, 0f, 5.5f)));
            Assert.That(state.SmoothedVelocity.y, Is.EqualTo(5.5f).Within(0.01f));

            // 멈추면 바로 0이 아니라 줄어든다.
            state.Step(Dt, Input());
            Assert.That(state.SmoothedVelocity.y, Is.GreaterThan(4f));
        }

        [Test]
        public void Blend_FollowsDirection_AndFadesToIdleWhenSlow()
        {
            var state = new CharacterAnimationState(Settings);
            Run(state, 1f, Input(new Vector3(0f, 0f, 5.5f)));
            Assert.That(state.Blend.x, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(state.Blend.y, Is.EqualTo(1f).Within(1e-3f));

            var diagonal = new Vector3(1f, 0f, 1f).normalized * 5.5f;
            Run(state, 1f, Input(diagonal));
            Assert.That(state.Blend.x, Is.EqualTo(state.Blend.y).Within(1e-3f));
            Assert.That(state.Blend.magnitude, Is.EqualTo(1f).Within(1e-3f));

            Run(state, 1f, Input(new Vector3(-Settings.fullBlendSpeed * 0.5f, 0f, 0f)));
            Assert.That(state.Blend.x, Is.EqualTo(-0.5f).Within(1e-2f));

            Run(state, 2f, Input());
            Assert.That(state.Blend.magnitude, Is.LessThan(1e-3f));
            Assert.That(state.PlaybackSpeed, Is.EqualTo(1f).Within(1e-2f));
        }

        [Test]
        public void PlaybackSpeed_MatchesMoveSpeedToClipSpeed()
        {
            var settings = Settings;
            var state = new CharacterAnimationState(settings);
            Run(state, 1f, Input(new Vector3(0f, 0f, 5.5f)));
            Assert.That(state.PlaybackSpeed, Is.EqualTo(5.5f / settings.forwardClipSpeed).Within(0.01f));

            // 앉아 걷기(절반 속도)는 같은 클립을 느리게 튼다.
            Run(state, 1f, Input(new Vector3(0f, 0f, 2.75f)));
            Assert.That(state.PlaybackSpeed, Is.EqualTo(2.75f / settings.forwardClipSpeed).Within(0.01f));

            Run(state, 1f, Input(new Vector3(0f, 0f, -5.5f)));
            Assert.That(state.PlaybackSpeed, Is.EqualTo(5.5f / settings.backwardClipSpeed).Within(0.01f));

            Run(state, 1f, Input(new Vector3(0f, 0f, 100f)));
            Assert.That(state.PlaybackSpeed, Is.EqualTo(settings.maxPlaybackSpeed).Within(1e-4f));
        }

        [Test]
        public void ClipSpeed_SideAndForwardEllipse()
        {
            var state = new CharacterAnimationState(Settings);
            Assert.That(state.ClipSpeed(Vector2.up), Is.EqualTo(Settings.forwardClipSpeed).Within(1e-4f));
            Assert.That(state.ClipSpeed(Vector2.down), Is.EqualTo(Settings.backwardClipSpeed).Within(1e-4f));
            Assert.That(state.ClipSpeed(Vector2.left), Is.EqualTo(Settings.sideClipSpeed).Within(1e-4f));
        }

        [Test]
        public void EveryShot_IsOneKick_AcrossFrames()
        {
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Input(shots: 0, shotSourceChanged: true));
            var kicks = 0;
            for (var shot = 1; shot <= 8; shot++)
            {
                state.Step(Dt, Input(shots: shot));
                Assert.That(state.KicksThisFrame, Is.EqualTo(1));
                kicks += state.KicksThisFrame;
                for (var i = 0; i < 6; i++)
                {
                    state.Step(Dt, Input(shots: shot));
                    Assert.That(state.KicksThisFrame, Is.EqualTo(0));
                }
            }

            Assert.That(kicks, Is.EqualTo(8));
            Assert.That(state.TotalKicks, Is.EqualTo(8));
        }

        [Test]
        public void TwoShotsInOneFrame_CountAsTwoKicks()
        {
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Input(shots: 3, shotSourceChanged: true));
            state.Step(0.2f, Input(shots: 5));
            Assert.That(state.KicksThisFrame, Is.EqualTo(2));
            Assert.That(state.TotalKicks, Is.EqualTo(2));
        }

        [Test]
        public void NewWeaponView_DoesNotProducePhantomKicks()
        {
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Input(shots: 0, shotSourceChanged: true));
            state.Step(Dt, Input(shots: 12));
            Assert.That(state.TotalKicks, Is.EqualTo(12));

            // 새 판: 새 뷰가 0부터 센다. 그 프레임은 기준만 잡는다.
            state.Step(Dt, Input(shots: 0, shotSourceChanged: true));
            Assert.That(state.KicksThisFrame, Is.EqualTo(0));

            // 다른 뷰로 바뀌었는데 값이 더 크더라도(이미 쏜 Attack에 다시 연결) 반동으로 세지 않는다.
            state.Step(Dt, Input(shots: 40, shotSourceChanged: true));
            Assert.That(state.KicksThisFrame, Is.EqualTo(0));

            // 바뀐 표시 없이 값이 줄어도 세지 않고, 그 뒤 는 만큼만 센다.
            state.Step(Dt, Input(shots: 2));
            Assert.That(state.KicksThisFrame, Is.EqualTo(0));
            state.Step(Dt, Input(shots: 3));
            Assert.That(state.KicksThisFrame, Is.EqualTo(1));
            Assert.That(state.TotalKicks, Is.EqualTo(13));
        }

        [Test]
        public void FireWeight_EasesIn_HoldsBetweenShots_EasesOutAfterLastShot()
        {
            var settings = Settings;
            var state = new CharacterAnimationState(settings);
            state.Step(Dt, Input(shots: 0, shotSourceChanged: true));
            state.Step(Dt, Input(shots: 1));
            Assert.That(state.FireWeight, Is.GreaterThan(0f).And.LessThan(1f));

            // 8발/초로 1초 쏘는 동안 무게는 들어온 뒤 1로 머문다.
            var shots = 1;
            var since = 0f;
            for (var t = 0f; t < 1f; t += Dt)
            {
                since += Dt;
                if (since >= 0.125f)
                {
                    since -= 0.125f;
                    shots++;
                }

                state.Step(Dt, Input(shots: shots));
                if (t > settings.fireBlendInTime + Dt)
                {
                    Assert.That(state.FireWeight, Is.EqualTo(1f).Within(1e-4f));
                }
            }

            // 마지막 발 뒤 fireHoldTime 동안은 그대로, 그 뒤 fireBlendOutTime 안에 0.
            shots++;
            state.Step(Dt, Input(shots: shots));
            Run(state, settings.fireHoldTime - 2f * Dt, Input(shots: shots));
            Assert.That(state.FireWeight, Is.EqualTo(1f).Within(1e-4f));
            Run(state, settings.fireBlendOutTime + 4f * Dt, Input(shots: shots));
            Assert.That(state.FireWeight, Is.EqualTo(0f));
        }

        [Test]
        public void Charge_OverridesLocomotionAndFire()
        {
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Input(shots: 0, shotSourceChanged: true));
            Run(state, 0.5f, Input(new Vector3(0f, 0f, 5.5f), shots: 1));
            state.Step(Dt, Input(new Vector3(0f, 0f, 20f), charging: true, shots: 2));
            Assert.That(state.Charging, Is.True);
            Run(state, Settings.chargeFireBlendOutTime + 2f * Dt, Input(new Vector3(0f, 0f, 20f), charging: true, shots: 2));
            Assert.That(state.FireWeight, Is.EqualTo(0f));
            // 돌진 속도는 이동 블렌드에 넣지 않는다.
            Assert.That(state.SmoothedVelocity.magnitude, Is.LessThan(5.5f));

            state.Step(Dt, Input());
            Assert.That(state.Charging, Is.False);
        }

        [Test]
        public void HornCall_PlaysOncePerUse_AsAOneShotGesture()
        {
            var settings = Settings;
            var state = new CharacterAnimationState(settings);
            state.Step(Dt, Input(kitChanged: true));
            state.Step(Dt, Input(hornCall: true));
            Assert.That(state.HornCallStarted, Is.True);
            Assert.That(state.TotalHornCalls, Is.EqualTo(1));

            // 켜져 있는 동안(6초) 다시 시작하지 않고, 동작은 hornCallLength 뒤 빠진다.
            Run(state, settings.hornCallLength * 0.5f, Input(hornCall: true));
            Assert.That(state.HornCallWeight, Is.EqualTo(1f).Within(1e-4f));
            Run(state, settings.hornCallLength * 0.5f + 0.1f, Input(hornCall: true));
            Assert.That(state.HornCallWeight, Is.EqualTo(0f).Within(1e-4f));
            Run(state, 4f, Input(hornCall: true));
            Assert.That(state.TotalHornCalls, Is.EqualTo(1));

            // 꺼졌다가 다시 쓰면 또 한 번.
            Run(state, 0.1f, Input());
            state.Step(Dt, Input(hornCall: true));
            Assert.That(state.HornCallStarted, Is.True);
            Assert.That(state.TotalHornCalls, Is.EqualTo(2));
        }

        [Test]
        public void HornCall_RecastWhilePreviousEffectIsStillOn_PlaysAgain()
        {
            // 효과는 건 순간부터 세서 스킬의 지속보다 늦게 끝난다. 재사용 대기가 없으면(시험 씬의 초기화 모드) 그 사이에 다시 쓸 수 있고,
            // 그때는 켜짐이 끊기지 않은 채 새 시전만 시작된다.
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Input(kitChanged: true));
            Run(state, 0.8f, Input(casting: true));
            Run(state, 5.5f, Input(hornCall: true));
            Assert.That(state.TotalHornCalls, Is.EqualTo(1));

            state.Step(Dt, Input(hornCall: true, casting: true));
            Assert.That(state.HornCallStarted, Is.True);
            Assert.That(state.TotalHornCalls, Is.EqualTo(2));

            // 그 시전이 이어지는 동안과 효과로 넘어간 뒤에는 다시 시작하지 않는다.
            Run(state, 0.8f, Input(hornCall: true, casting: true));
            Run(state, 2f, Input(hornCall: true));
            Assert.That(state.TotalHornCalls, Is.EqualTo(2));
        }

        [Test]
        public void HornCall_BindingToACastInProgress_DoesNotStartGesture()
        {
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Input(casting: true, kitChanged: true));
            Run(state, 1f, Input(casting: true));
            Assert.That(state.TotalHornCalls, Is.EqualTo(0));
        }

        [Test]
        public void HornCall_BindingToAnActiveHornCall_DoesNotStartGesture()
        {
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Input(hornCall: true, kitChanged: true));
            Assert.That(state.HornCallStarted, Is.False);
            Run(state, 1f, Input(hornCall: true));
            Assert.That(state.TotalHornCalls, Is.EqualTo(0));
            Assert.That(state.HornCallWeight, Is.EqualTo(0f));
        }

        [Test]
        public void HornCall_ChargeCutsGestureAndBlocksStart()
        {
            var settings = Settings;
            var state = new CharacterAnimationState(settings);
            state.Step(Dt, Input(kitChanged: true));
            state.Step(Dt, Input(hornCall: true));
            Run(state, 0.3f, Input(hornCall: true));
            Assert.That(state.HornCallWeight, Is.GreaterThan(0.9f));

            Run(state, settings.chargeFireBlendOutTime + 2f * Dt, Input(hornCall: true, charging: true));
            Assert.That(state.HornCallWeight, Is.EqualTo(0f));
            Run(state, 0.3f, Input(hornCall: true));
            Assert.That(state.HornCallWeight, Is.EqualTo(0f));

            // 돌진 중에 켜진 호령은 동작을 틀지 않는다.
            Run(state, 0.1f, Input());
            state.Step(Dt, Input(hornCall: true, charging: true));
            Assert.That(state.HornCallStarted, Is.False);
            Assert.That(state.TotalHornCalls, Is.EqualTo(1));
        }

        [Test]
        public void HornCall_UsedDuringCharge_PlaysWhenChargeEnds()
        {
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Input(kitChanged: true));
            state.Step(Dt, Input(charging: true));

            // 돌진 중에 켜진 호령은 돌진이 끝날 때까지 미룬다.
            state.Step(Dt, Input(hornCall: true, charging: true));
            Assert.That(state.HornCallStarted, Is.False);
            Run(state, 0.3f, Input(hornCall: true, charging: true));
            Assert.That(state.TotalHornCalls, Is.EqualTo(0));
            Assert.That(state.HornCallWeight, Is.EqualTo(0f));

            state.Step(Dt, Input(hornCall: true));
            Assert.That(state.HornCallStarted, Is.True);
            Assert.That(state.TotalHornCalls, Is.EqualTo(1));
            Run(state, 0.3f, Input(hornCall: true));
            Assert.That(state.HornCallWeight, Is.GreaterThan(0.9f));
            Run(state, 3f, Input(hornCall: true));
            Assert.That(state.TotalHornCalls, Is.EqualTo(1));
        }

        [Test]
        public void HornCall_UsedDuringCharge_ButOverBeforeChargeEnds_DoesNotPlay()
        {
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Input(kitChanged: true));
            state.Step(Dt, Input(hornCall: true, charging: true));
            state.Step(Dt, Input(charging: true));
            Run(state, 0.5f, Input());
            Assert.That(state.TotalHornCalls, Is.EqualTo(0));
        }

        [Test]
        public void HornCall_PendingFromCharge_IsDroppedWhenKitChanges()
        {
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Input(kitChanged: true));
            state.Step(Dt, Input(hornCall: true, charging: true));
            state.Step(Dt, Input(hornCall: true, charging: true, kitChanged: true));
            Run(state, 0.5f, Input(hornCall: true));
            Assert.That(state.TotalHornCalls, Is.EqualTo(0));
        }

        [Test]
        public void HornCall_CastCancelled_CutsGesture()
        {
            // 시전 중 쓰러지면 효과 없이 시전이 꺼진다. 팔 동작도 끝(1.3초)까지 두지 않고 내린다.
            var settings = Settings;
            var state = new CharacterAnimationState(settings);
            state.Step(Dt, Input(kitChanged: true));
            state.Step(Dt, Input(casting: true));
            Run(state, 0.3f, Input(casting: true));
            Assert.That(state.HornCallGesturePlaying, Is.True);
            Assert.That(state.HornCallWeight, Is.GreaterThan(0.9f));

            state.Step(Dt, Input());
            Assert.That(state.HornCallGesturePlaying, Is.False);
            Run(state, settings.hornCallBlendOutTime + 2f * Dt, Input());
            Assert.That(state.HornCallWeight, Is.EqualTo(0f));
        }

        [Test]
        public void HornCall_KitChanged_CutsGestureOfThePreviousKit()
        {
            // 호령 직후 재시작: 앞 판의 동작은 새 판의 것이 아니다.
            var settings = Settings;
            var state = new CharacterAnimationState(settings);
            state.Step(Dt, Input(kitChanged: true));
            state.Step(Dt, Input(casting: true));
            Run(state, 0.3f, Input(casting: true));
            Assert.That(state.HornCallGesturePlaying, Is.True);

            state.Step(Dt, Input(kitChanged: true));
            Assert.That(state.HornCallGesturePlaying, Is.False);
            Run(state, settings.hornCallBlendOutTime + 2f * Dt, Input());
            Assert.That(state.HornCallWeight, Is.EqualTo(0f));
        }

        [Test]
        public void Step_IgnoresNonPositiveDeltaTime()
        {
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Input(shots: 0, shotSourceChanged: true));
            state.Step(0f, Input(new Vector3(0f, 0f, 5f), shots: 3));
            state.Step(float.NaN, Input(new Vector3(0f, 0f, 5f), shots: 3));
            Assert.That(state.SmoothedVelocity, Is.EqualTo(Vector2.zero));
            Assert.That(state.TotalKicks, Is.EqualTo(0));
            state.Step(Dt, Input(shots: 3));
            Assert.That(state.KicksThisFrame, Is.EqualTo(3));
        }

        [Test]
        public void CoreWeaponView_CountsShots()
        {
            var registry = new UnitRegistry();
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Player, System.Numerics.Vector3.Zero);
            var attack = new Attack(unit, new AttackDefinition(10, 0.1f, 60f, 30, 2f));
            var view = new CoreWeaponView(attack);
            Assert.That(view.ShotCount, Is.EqualTo(0));
            Assert.That(attack.TryFire(), Is.True);
            attack.Tick(0.2f);
            Assert.That(attack.TryFire(), Is.True);
            Assert.That(view.ShotCount, Is.EqualTo(2));
        }
    }
}
