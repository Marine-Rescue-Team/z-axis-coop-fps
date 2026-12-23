using System;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>1인칭 팔 애니메이션 값 계산(FirstPersonAnimationState)의 수치(#245). 기본값은 엠버 1인칭 클립에 맞춘 것이다.</summary>
    [Serializable]
    public struct FirstPersonAnimationSettings
    {
        [Tooltip("이 평면 속도(m/s) 이상으로 땅 위를 움직이면 이동 동작을 튼다.")]
        [Min(0f)] public float moveSpeedThreshold;

        [Tooltip("대기와 이동 동작 사이를 넘어가는 시간, 초(무게 0에서 1까지).")]
        [Min(0f)] public float moveBlendTime;

        [Tooltip("마지막 발 뒤 쏘는 동작(쏘기 층)을 다 보이는 시간, 초. 클립 Ember_FirstPerson_Fire의 길이(0.4초)와 같게 둔다.")]
        [Min(0f)] public float fireHoldTime;

        [Tooltip("쏘기 층이 1에서 0까지 빠지는 시간, 초.")]
        [Min(0f)] public float fireBlendOutTime;

        [Tooltip("방울 호령 동작(호령 층)의 길이, 초. 클립 Ember_FirstPerson_HornCall의 길이와 같게 둔다(#261).")]
        [Min(0.01f)] public float hornCallLength;

        [Tooltip("방울 호령 동작이 들어오는 시간, 초.")]
        [Min(0f)] public float hornCallBlendInTime;

        [Tooltip("방울 호령 동작이 끝에서, 또는 끊겼을 때 빠지는 시간, 초.")]
        [Min(0f)] public float hornCallBlendOutTime;

        public static FirstPersonAnimationSettings Default => new FirstPersonAnimationSettings
        {
            moveSpeedThreshold = 0.5f,
            moveBlendTime = 0.15f,
            // 클립 2~14프레임 @30fps.
            fireHoldTime = 0.4f,
            fireBlendOutTime = 0.15f,
            // 클립 2~41프레임 @30fps. 들고 빼는 시간은 3인칭 호령 동작과 같다.
            hornCallLength = 1.3f,
            hornCallBlendInTime = 0.12f,
            hornCallBlendOutTime = 0.3f,
        };
    }

    /// <summary>FirstPersonAnimationState.Step에 넣는 한 프레임의 값. 모두 읽기 전용 뷰와 오브젝트에서 얻는다.</summary>
    public struct FirstPersonAnimationInput
    {
        /// <summary>몸의 평면 속도, m/s.</summary>
        public float PlanarSpeed;

        /// <summary>발이 땅에 닿아 있는지. 공중에서는 이동 동작을 틀지 않는다.</summary>
        public bool Grounded;

        /// <summary>무기의 발 수(IWeaponView.ShotCount). 늘기만 한다.</summary>
        public int ShotCount;

        /// <summary>발 수를 내는 무기 뷰가 지난 Step 뒤에 바뀌었는지(새 판, 다시 연결).</summary>
        public bool ShotSourceChanged;

        /// <summary>재장전 중인지(IWeaponView.IsReloading).</summary>
        public bool Reloading;

        /// <summary>재장전 진행, 0~1(IWeaponView.ReloadProgress).</summary>
        public float ReloadProgress;

        /// <summary>돌진 중인지(IEmberKitView.IsCharging, #261).</summary>
        public bool Charging;

        /// <summary>방울 호령을 시전하거나 효과가 걸려 있는지(IEmberKitView.IsHornCallCasting || IsHornCallActive).</summary>
        public bool HornCallActive;

        /// <summary>방울 호령을 시전하는 중인지(IEmberKitView.IsHornCallCasting).</summary>
        public bool HornCallCasting;

        /// <summary>스킬 뷰가 지난 Step 뒤에 바뀌었는지(새 판, 다시 연결).</summary>
        public bool KitSourceChanged;
    }

    /// <summary>
    /// 1인칭 팔과 무기의 애니메이터에 넣을 값을 계산한다(#245). 유니티 오브젝트를 보지 않는 순수 계산이라 에디트 모드 테스트로 확인한다.
    /// <list type="bullet">
    /// <item>이동(MoveWeight): 땅 위에서 평면 속도가 moveSpeedThreshold 이상이면 1을, 아니면 0을 향해 moveBlendTime에 걸쳐 일정한 빠르기로 간다.</item>
    /// <item>반동: 발 수가 는 만큼이 이번 프레임의 반동 횟수(KicksThisFrame)다. 발 수를 내는 쪽이 바뀌었거나 발 수가 줄었으면
    /// 그 값을 새 기준으로 삼기만 하고 반동으로 세지 않는다(CharacterAnimationState와 같다).</item>
    /// <item>쏘기 무게(FireWeight): 쏜 Step에 바로 1, 마지막 발 뒤 fireHoldTime 동안 1, 그 뒤 fireBlendOutTime에 걸쳐 0으로 간다.</item>
    /// <item>재장전(ReloadWeight, ReloadTime): 재장전 중이면 무게 1, 동작 위치(정규화 시간)는 재장전 진행 그대로다.
    /// 그래서 동작은 재장전 시간과 배율(방울 호령 ×1.3 등)에 상관없이 탄창이 차는 순간에 끝에 닿고, 도중에 배율이 바뀌어도 어긋나지 않는다.
    /// 재장전이 끝나거나 끊기면 무게는 그 Step에 0이다.</item>
    /// <item>방울 호령(#261, HornCallStarted, HornCallWeight): 시작·미룸·끊기 규칙은 3인칭 몸(CharacterAnimationState)과 같다.
    /// 호령이 꺼짐에서 켜짐으로 바뀐 Step, 또는 켜져 있는 채로 새 시전이 시작된 Step에 한 번 시작하고(스킬 뷰가 바뀐 Step은 기준만 잡는다),
    /// 돌진 중이면 돌진이 끝날 때까지 미룬다. 동작은 hornCallLength 동안 한 번이고 무게는 hornCallBlendInTime 동안 오르고 끝의 hornCallBlendOutTime 동안 내려간다.
    /// 돌진이 시작되거나, 호령이 효과 없이 꺼지거나(취소), 스킬 뷰가 바뀌면(새 판) 하던 동작을 끊고(HornCallGesturePlaying이 꺼진다)
    /// hornCallBlendOutTime 동안 뺀다. 호령 층은 맨 위라 동작 중에는 쏘기와 재장전 동작을 덮고, 그 사이에도 두 층은 아래에서 계속 돌다가
    /// 호령이 빠지면 지금의 반동·재장전 위치로 다시 보인다.</item>
    /// </list>
    /// </summary>
    public sealed class FirstPersonAnimationState
    {
        private FirstPersonAnimationSettings settings;
        private float sinceLastShot = float.PositiveInfinity;
        private int shotBaseline;
        private bool hasBaseline;
        private bool hornCallWasActive;
        private bool hornCallWasCasting;
        private bool hornCallPending;
        private float gestureTime;

        public FirstPersonAnimationState(FirstPersonAnimationSettings settings)
        {
            this.settings = settings;
        }

        /// <summary>이동 동작의 무게, 0~1(0이면 대기).</summary>
        public float MoveWeight { get; private set; }

        /// <summary>쏘기 층의 무게, 0~1.</summary>
        public float FireWeight { get; private set; }

        /// <summary>이번 Step에 다시 틀 반동 수.</summary>
        public int KicksThisFrame { get; private set; }

        /// <summary>Reset 뒤 센 반동 수. 확인용.</summary>
        public int TotalKicks { get; private set; }

        /// <summary>재장전 층의 무게, 0 또는 1.</summary>
        public float ReloadWeight { get; private set; }

        /// <summary>재장전 동작의 정규화 시간, 0~1.</summary>
        public float ReloadTime { get; private set; }

        /// <summary>이번 Step에 호령 동작을 처음부터 튼다.</summary>
        public bool HornCallStarted { get; private set; }

        /// <summary>Reset 뒤 튼 호령 동작 수. 확인용.</summary>
        public int TotalHornCalls { get; private set; }

        /// <summary>호령 층의 무게, 0~1.</summary>
        public float HornCallWeight { get; private set; }

        /// <summary>마지막으로 튼 호령 동작이 끊기지 않고 이어지고 있는지. 끊긴 동작의 애니메이션 이벤트를 거르는 데 쓴다.</summary>
        public bool HornCallGesturePlaying { get; private set; }

        /// <summary>처음 상태로 돌린다. 다음 Step은 발 수의 기준만 잡는다.</summary>
        public void Reset()
        {
            sinceLastShot = float.PositiveInfinity;
            shotBaseline = 0;
            hasBaseline = false;
            MoveWeight = 0f;
            FireWeight = 0f;
            KicksThisFrame = 0;
            TotalKicks = 0;
            ReloadWeight = 0f;
            ReloadTime = 0f;
            hornCallWasActive = false;
            hornCallWasCasting = false;
            hornCallPending = false;
            gestureTime = 0f;
            HornCallStarted = false;
            TotalHornCalls = 0;
            HornCallWeight = 0f;
            HornCallGesturePlaying = false;
        }

        /// <summary>한 프레임을 진행한다. dt가 0 이하나 NaN이면 아무것도 하지 않는다.</summary>
        public void Step(float dt, FirstPersonAnimationInput input)
        {
            if (!(dt > 0f))
            {
                return;
            }

            var moving = input.Grounded && input.PlanarSpeed >= settings.moveSpeedThreshold;
            MoveWeight = MoveTowards(MoveWeight, moving ? 1f : 0f, settings.moveBlendTime, dt);

            KicksThisFrame = 0;
            if (!hasBaseline || input.ShotSourceChanged || input.ShotCount < shotBaseline)
            {
                hasBaseline = true;
            }
            else if (input.ShotCount > shotBaseline)
            {
                KicksThisFrame = input.ShotCount - shotBaseline;
                TotalKicks += KicksThisFrame;
            }

            shotBaseline = input.ShotCount;

            if (KicksThisFrame > 0)
            {
                sinceLastShot = 0f;
                FireWeight = 1f;
            }
            else
            {
                sinceLastShot += dt;
                if (sinceLastShot > settings.fireHoldTime)
                {
                    FireWeight = MoveTowards(FireWeight, 0f, settings.fireBlendOutTime, dt);
                }
            }

            ReloadWeight = input.Reloading ? 1f : 0f;
            ReloadTime = input.Reloading ? Mathf.Clamp01(input.ReloadProgress) : 0f;

            StepHornCall(dt, input);
        }

        private void StepHornCall(float dt, in FirstPersonAnimationInput input)
        {
            HornCallStarted = false;
            if (input.KitSourceChanged || !input.HornCallActive)
            {
                hornCallPending = false;
                HornCallGesturePlaying = false;
            }
            else if (!hornCallWasActive || (input.HornCallCasting && !hornCallWasCasting))
            {
                hornCallPending = true;
            }

            if (hornCallPending && !input.Charging)
            {
                hornCallPending = false;
                HornCallGesturePlaying = true;
                gestureTime = 0f;
                HornCallStarted = true;
                TotalHornCalls++;
            }

            hornCallWasActive = input.HornCallActive;
            hornCallWasCasting = input.HornCallCasting;
            if (input.Charging)
            {
                HornCallGesturePlaying = false;
            }

            if (HornCallGesturePlaying)
            {
                gestureTime += dt;
                if (gestureTime >= settings.hornCallLength)
                {
                    HornCallGesturePlaying = false;
                }
            }

            if (HornCallGesturePlaying)
            {
                var rise = settings.hornCallBlendInTime > 0f ? Mathf.Clamp01(gestureTime / settings.hornCallBlendInTime) : 1f;
                var fall = settings.hornCallBlendOutTime > 0f
                    ? Mathf.Clamp01((settings.hornCallLength - gestureTime) / settings.hornCallBlendOutTime)
                    : 1f;
                HornCallWeight = Mathf.Min(rise, fall);
                return;
            }

            HornCallWeight = MoveTowards(HornCallWeight, 0f, settings.hornCallBlendOutTime, dt);
        }

        private static float MoveTowards(float current, float target, float fullTime, float dt)
        {
            return fullTime > 0f ? Mathf.MoveTowards(current, target, dt / fullTime) : target;
        }
    }
}
