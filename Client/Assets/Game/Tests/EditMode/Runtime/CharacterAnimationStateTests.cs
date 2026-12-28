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
            bool shotSourceChanged = false, bool hornCall = false, bool kitChanged = false, bool casting = false,
            bool airborne = false, float verticalSpeed = 0f, bool crouched = false)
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
                Airborne = airborne,
                VerticalSpeed = verticalSpeed,
                Crouched = crouched,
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

        // 몸 기준 방향(도, 앞이 0, 오른쪽이 90)으로 움직이는 속도와, 블렌드가 가리키는 방향.
        private static Vector3 Toward(float angle) => Quaternion.Euler(0f, angle, 0f) * Vector3.forward * 5.5f;

        private static float BlendAngle(CharacterAnimationState state) => Mathf.Atan2(state.Blend.x, state.Blend.y) * Mathf.Rad2Deg;

        // 옆과 뒤쪽 대각선 사이(#302)는 한쪽으로 정한다. 섞으면 두 다리의 움직임이 지워진다.
        [Test]
        public void Blend_BetweenSideAndBackDiagonal_PicksOne_AndIsUnchangedElsewhere([Values(-1f, 1f)] float side)
        {
            for (var angle = 0f; angle <= 180f; angle += 5f)
            {
                var state = new CharacterAnimationState(Settings);
                Run(state, 1f, Input(Toward(side * angle)));
                var expected = angle <= 90f || angle >= 135f ? angle : angle < 114f ? 90f : 135f;
                Assert.That(Mathf.DeltaAngle(BlendAngle(state), side * expected), Is.EqualTo(0f).Within(0.1f), "" + angle);
                Assert.That(state.Blend.magnitude, Is.EqualTo(1f).Within(1e-3f));
                Assert.That(state.PlaybackSpeed, Is.EqualTo(5.5f / state.ClipSpeed(state.Blend)).Within(0.01f), "보이는 클립의 속도로 맞춘다");
            }
        }

        [Test]
        public void Blend_BetweenSideAndBackDiagonal_DoesNotFlickerWhenTheDirectionWobbles([Values(105f, 112.5f, 120f)] float center,
            [Values(90f, 135f)] float from, [Values(1f, 5f)] float hertz)
        {
            var state = new CharacterAnimationState(Settings);
            Run(state, 1f, Input(Toward(from)));
            var switches = 0;
            var last = BlendAngle(state);
            for (var i = 0; i < 300; i++)
            {
                state.Step(Dt, Input(Toward(center + 5f * Mathf.Sin(2f * Mathf.PI * hertz * i * Dt))));
                var now = BlendAngle(state);
                if ((now > 112.5f) != (last > 112.5f))
                {
                    switches++;
                }

                last = now;
            }

            Assert.That(switches, Is.LessThanOrEqualTo(1));
            Assert.That(last, Is.EqualTo(90f).Within(0.1f).Or.EqualTo(135f).Within(0.1f));
        }

        // 방향을 바꿀 때 블렌드가 한 프레임에 건너뛰면 골반과 발이 튄다. 부드럽게 따라가는 속도가 한 프레임에 옮겨 가는 만큼(0.75m/s마다 0.5)이
        // 원래 있던 움직임이고, 자세를 바꾸는 단계가 거기에 더하는 것은 0.25초에 최대 2만큼이다.
        [Test]
        public void Blend_NeverJumps_WhenChangingBetweenAnyDirections([Values(30, 60, 144)] int fps)
        {
            var dt = 1f / fps;
            for (var from = 0; from < 360; from += 15)
            {
                for (var to = 0; to < 360; to += 15)
                {
                    // 0.06초와 0.13초는 앞의 전환이 끝나기 전에 되돌아가는 빠른 키 번갈아 누르기다.
                    foreach (var hold in new[] { 0.06f, 0.13f, 0.6f })
                    {
                        var state = new CharacterAnimationState(Settings);
                        for (var i = 0; i < fps; i++)
                        {
                            state.Step(dt, Input(Toward(from)));
                        }

                        var frames = Mathf.RoundToInt(hold * fps);
                        for (var i = 0; i < frames * 4; i++)
                        {
                            var blend = state.Blend;
                            var velocity = state.SmoothedVelocity;
                            state.Step(dt, Input(Toward(i / frames % 2 == 0 ? to : from)));
                            var moved = (state.SmoothedVelocity - velocity).magnitude / Settings.fullBlendSpeed;
                            Assert.That((state.Blend - blend).magnitude, Is.LessThan(moved + 2f * dt / 0.25f + 0.01f),
                                from + " -> " + to + " " + hold + "초마다, 프레임 " + i);
                        }
                    }
                }
            }
        }

        // 정지에서 출발하면 처음부터 한 자세로 걷는다. 원본과 복제는 속도가 부동소수 오차만큼 달라도 같아야 한다.
        [Test]
        public void Blend_StartingFromRest_TakesOneSideAtOnce([Values(30, 60, 144)] int fps, [Values(-1f, 1f)] float side)
        {
            for (var angle = 100f; angle <= 140f; angle += 2.5f)
            {
                var states = new[] { new CharacterAnimationState(Settings), new CharacterAnimationState(Settings) };
                for (var i = 0; i < fps; i++)
                {
                    states[0].Step(1f / fps, Input(Toward(side * (angle - 0.001f))));
                    states[1].Step(1f / fps, Input(Toward(side * (angle + 0.001f))));
                    var expected = side * (angle < 114f ? 90f : Mathf.Max(135f, angle));
                    Assert.That(BlendAngle(states[0]), Is.EqualTo(expected).Within(0.1f), angle + "도, 프레임 " + i);
                    Assert.That((states[0].Blend - states[1].Blend).magnitude, Is.LessThan(0.001f), angle + "도, 프레임 " + i);
                }
            }
        }

        [Test]
        public void Blend_MovesGraduallyBetweenSideAndBackDiagonal_ButTurnsStraightAroundWithoutSideSteps()
        {
            foreach (var (from, to) in new[] { (90f, 135f), (135f, 90f), (-90f, -135f), (-135f, -90f) })
            {
                var state = new CharacterAnimationState(Settings);
                Run(state, 1f, Input(Toward(from)));
                var last = BlendAngle(state);
                for (var i = 0; i < 60; i++)
                {
                    state.Step(Dt, Input(Toward(to)));
                    Assert.That(Mathf.Abs(Mathf.DeltaAngle(last, BlendAngle(state))), Is.LessThan(3.5f), from + " -> " + to);
                    last = BlendAngle(state);
                }

                Assert.That(last, Is.EqualTo(to).Within(0.5f));
            }

            // 앞뒤로 바로 돌아설 때 없던 옆걸음이 끼지 않는다.
            foreach (var (from, to) in new[] { (0f, 180f), (180f, 0f) })
            {
                var state = new CharacterAnimationState(Settings);
                Run(state, 1f, Input(Toward(from)));
                for (var i = 0; i < 60; i++)
                {
                    state.Step(Dt, Input(Toward(to)));
                    Assert.That(Mathf.Abs(state.Blend.x), Is.LessThan(0.01f), from + " -> " + to);
                }
            }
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

            // 서서 절반 속도로 가면 같은 클립을 느리게 튼다.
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
        public void Air_At15Fps_ThreeAirborneFramesAreNotMoreThanFallDelay()
        {
            // 1/15초를 세 번 더하면 부동소수로 0.20000002다. 공중 0.2초는 fallDelay(0.2초) "넘게"가 아니므로 낙하를 틀지 않는다.
            const float dt = 1f / 15f;
            var settings = Settings;
            Assert.That(settings.fallDelay, Is.EqualTo(0.2f));
            var state = new CharacterAnimationState(settings);
            state.Step(dt, Input());
            for (var i = 0; i < 3; i++)
            {
                state.Step(dt, Input(airborne: true, verticalSpeed: -2f));
                Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Ground), "frame " + i);
            }

            state.Step(dt, Input(airborne: true, verticalSpeed: -2f));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Fall), "0.2초를 넘으면 낙하");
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
        public void Crouch_UsesCrouchClipSpeeds_AndChargeClearsIt()
        {
            var settings = Settings;
            var state = new CharacterAnimationState(settings);
            Run(state, 0.5f, Input(crouched: true));
            Assert.That(state.Crouched, Is.True);
            Assert.That(state.PlaybackSpeed, Is.EqualTo(1f).Within(1e-3f));

            // 앉은 이동 속도(5.5 × 0.5)를 앉은 이동 클립 속도로 맞춘다.
            Run(state, 1f, Input(new Vector3(0f, 0f, 2.75f), crouched: true));
            Assert.That(state.PlaybackSpeed, Is.EqualTo(2.75f / settings.crouchForwardClipSpeed).Within(0.01f));
            Run(state, 1f, Input(new Vector3(0f, 0f, -2.75f), crouched: true));
            Assert.That(state.PlaybackSpeed, Is.EqualTo(2.75f / settings.crouchBackwardClipSpeed).Within(0.01f));
            Run(state, 1f, Input(new Vector3(2.75f, 0f, 0f), crouched: true));
            Assert.That(state.PlaybackSpeed, Is.EqualTo(2.75f / settings.crouchSideClipSpeed).Within(0.01f));
            Assert.That(state.Blend.x, Is.EqualTo(1f).Within(1e-3f));

            Assert.That(state.ClipSpeed(Vector2.up, true), Is.EqualTo(settings.crouchForwardClipSpeed).Within(1e-4f));
            Assert.That(state.ClipSpeed(Vector2.down, true), Is.EqualTo(settings.crouchBackwardClipSpeed).Within(1e-4f));
            Assert.That(state.ClipSpeed(Vector2.left, true), Is.EqualTo(settings.crouchSideClipSpeed).Within(1e-4f));

            // 돌진이 덮는다.
            state.Step(Dt, Input(new Vector3(0f, 0f, 20f), charging: true, crouched: true));
            Assert.That(state.Crouched, Is.False);

            Run(state, 0.5f, Input());
            Assert.That(state.Crouched, Is.False);
        }

        [Test]
        public void Jump_PlaysJumpThenFall_ThenLandsAndReturnsToGround()
        {
            var settings = Settings;
            var state = new CharacterAnimationState(settings);
            Run(state, 0.2f, Input());
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Ground));

            // 뛰어오른 Step에 바로 점프 동작.
            state.Step(Dt, Input(airborne: true, verticalSpeed: 6.8f));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Jump));
            Run(state, settings.jumpLength - 3f * Dt, Input(airborne: true, verticalSpeed: 3f));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Jump));

            // 점프 동작이 끝나면 공중인 동안 낙하.
            Run(state, 4f * Dt, Input(airborne: true, verticalSpeed: -1f));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Fall));
            Run(state, 1f, Input(airborne: true, verticalSpeed: -8f));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Fall));

            // 땅에 닿으면 착지, landTime 뒤에 땅 위의 이동으로.
            state.Step(Dt, Input());
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Land));
            Run(state, settings.landTime - 3f * Dt, Input());
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Land));
            Run(state, 4f * Dt, Input());
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Ground));
        }

        [Test]
        public void Jump_LandingBeforeJumpEnds_GoesStraightToLand()
        {
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Input(airborne: true, verticalSpeed: 7f));
            Run(state, 0.1f, Input(airborne: true, verticalSpeed: 4f));
            state.Step(Dt, Input());
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Land));
        }

        [Test]
        public void Fall_JumpingAgainOnTheLandingStep_PlaysJumpAgain()
        {
            // 땅에 닿은 스텝에 바로 다시 뛰면 모터가 땅 위를 알리지 않아 공중이 이어진다. 위로 빠르면 점프로 다시 간다.
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Input(airborne: true, verticalSpeed: 7f));
            Run(state, 0.6f, Input(airborne: true, verticalSpeed: -5f));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Fall));
            state.Step(Dt, Input(airborne: true, verticalSpeed: 6.8f));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Jump));

            // 점프 중에는 위로 빨라도 처음부터 다시 틀지 않는다.
            Run(state, 0.1f, Input(airborne: true, verticalSpeed: 5f));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Jump));
        }

        [Test]
        public void WalkingOffALedge_FallsAfterDelay_WithoutJump()
        {
            var settings = Settings;
            var state = new CharacterAnimationState(settings);
            Run(state, 0.2f, Input(new Vector3(0f, 0f, 5.5f)));
            var sawJump = false;
            for (var t = 0f; t < settings.fallDelay - 2f * Dt; t += Dt)
            {
                state.Step(Dt, Input(new Vector3(0f, 0f, 5.5f), airborne: true, verticalSpeed: -t * 20f));
                sawJump |= state.AirPhase == CharacterAirPhase.Jump;
                Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Ground));
            }

            Run(state, 4f * Dt, Input(new Vector3(0f, 0f, 5.5f), airborne: true, verticalSpeed: -5f));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Fall));
            Assert.That(sawJump, Is.False);
        }

        [Test]
        public void ShortDrops_LikeStairs_DoNotShowFallOrLand()
        {
            var settings = Settings;
            var state = new CharacterAnimationState(settings);
            for (var i = 0; i < 20; i++)
            {
                // 계단 한 단마다 몇 프레임 뜨고 다시 닿는다.
                Run(state, settings.fallDelay * 0.5f, Input(new Vector3(0f, 0f, 5.5f), airborne: true, verticalSpeed: -2f));
                Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Ground));
                Run(state, 3f * Dt, Input(new Vector3(0f, 0f, 5.5f)));
                Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Ground));
            }

            // 경사를 오르는 위 속도는 땅 위라 점프가 아니다.
            Run(state, 0.5f, Input(new Vector3(0f, 0f, 5.5f), verticalSpeed: 3f));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Ground));
        }

        [Test]
        public void Landing_WhileMoving_IsCutShort()
        {
            var settings = Settings;
            var state = new CharacterAnimationState(settings);
            var run = new Vector3(0f, 0f, 5.5f);
            Run(state, 0.5f, Input(run));
            state.Step(Dt, Input(run, airborne: true, verticalSpeed: 7f));
            Run(state, 0.7f, Input(run, airborne: true, verticalSpeed: -5f));
            state.Step(Dt, Input(run));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Land));
            Run(state, settings.landMovingTime + 2f * Dt, Input(run));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Ground));

            // 착지 중에 다시 뛰면 바로 점프.
            state.Step(Dt, Input(run, airborne: true, verticalSpeed: 7f));
            Run(state, 0.7f, Input(run, airborne: true, verticalSpeed: -5f));
            state.Step(Dt, Input());
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Land));
            state.Step(Dt, Input(airborne: true, verticalSpeed: 7f));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Jump));
        }

        [Test]
        public void Charge_HoldsGroundPhase_AndFallsIfStillAirborneAfterwards()
        {
            var state = new CharacterAnimationState(Settings);
            state.Step(Dt, Input(airborne: true, verticalSpeed: 7f));
            Run(state, 0.5f, Input(airborne: true, verticalSpeed: -2f));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Fall));

            // 돌진 중에는 공중이어도 땅 위 단계(돌진 동작이 덮는다), 돌진 중에 닿아도 착지 동작을 틀지 않는다.
            Run(state, 0.3f, Input(new Vector3(0f, 0f, 20f), charging: true, airborne: true));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Ground));
            Run(state, 0.1f, Input(new Vector3(0f, 0f, 20f), charging: true));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Ground));
            state.Step(Dt, Input());
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Ground));

            // 공중에서 돌진이 끝나면 기다리지 않고 낙하로.
            Run(state, 0.3f, Input(new Vector3(0f, 0f, 20f), charging: true, airborne: true));
            state.Step(Dt, Input(airborne: true, verticalSpeed: -1f));
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Fall));

            state.Reset();
            Assert.That(state.AirPhase, Is.EqualTo(CharacterAirPhase.Ground));
            Assert.That(state.Crouched, Is.False);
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
