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

        public static FirstPersonAnimationSettings Default => new FirstPersonAnimationSettings
        {
            moveSpeedThreshold = 0.5f,
            moveBlendTime = 0.15f,
            // 클립 2~14프레임 @30fps.
            fireHoldTime = 0.4f,
            fireBlendOutTime = 0.15f,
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
    /// </list>
    /// </summary>
    public sealed class FirstPersonAnimationState
    {
        private FirstPersonAnimationSettings settings;
        private float sinceLastShot = float.PositiveInfinity;
        private int shotBaseline;
        private bool hasBaseline;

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
        }

        private static float MoveTowards(float current, float target, float fullTime, float dt)
        {
            return fullTime > 0f ? Mathf.MoveTowards(current, target, dt / fullTime) : target;
        }
    }
}
