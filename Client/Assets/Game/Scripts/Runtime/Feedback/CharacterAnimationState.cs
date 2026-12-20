using System;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>캐릭터 애니메이션 값 계산(CharacterAnimationState)의 수치. 기본값은 엠버 클립(#219)에 맞춘 것이다.</summary>
    [Serializable]
    public struct CharacterAnimationSettings
    {
        [Tooltip("평면 속도를 따라가는 시간, 초. 방향 전환과 출발·정지가 튀지 않게 한다.")]
        [Min(0f)] public float velocitySmoothTime;

        [Tooltip("이 속도(m/s) 이상이면 이동 블렌드를 끝까지(반지름 1) 쓴다. 그보다 느리면 가운데의 서기 쪽으로 섞는다.")]
        [Min(0.01f)] public float fullBlendSpeed;

        [Tooltip("앞으로 달리기 클립을 1배속으로 틀 때 발이 미끄러지지 않는 이동 속도, m/s(모델 크기를 반영한 값). 세 클립 속도는 발이 바닥에 붙은 프레임(발 높이 하위 5%)에서 발이 뒤로 밀리는 속도를 재서 넣었다.")]
        [Min(0.01f)] public float forwardClipSpeed;

        [Tooltip("뒤로 달리기 클립의 1배속 이동 속도, m/s.")]
        [Min(0.01f)] public float backwardClipSpeed;

        [Tooltip("옆으로 달리기 클립(오른쪽, 왼쪽은 그 거울)의 1배속 이동 속도, m/s.")]
        [Min(0.01f)] public float sideClipSpeed;

        [Tooltip("이동 재생 속도의 하한과 상한(배).")]
        [Min(0.01f)] public float minPlaybackSpeed;

        [Min(0.01f)] public float maxPlaybackSpeed;

        [Tooltip("마지막 발 뒤 쏘는 자세를 유지하는 시간, 초. 연사 간격보다 길게 둔다.")]
        [Min(0f)] public float fireHoldTime;

        [Tooltip("쏘는 자세(상체 층)가 0에서 1까지 들어오는 시간, 초.")]
        [Min(0f)] public float fireBlendInTime;

        [Tooltip("쏘는 자세가 1에서 0까지 빠지는 시간, 초.")]
        [Min(0f)] public float fireBlendOutTime;

        [Tooltip("돌진이 시작될 때 쏘는 자세와 호령 동작이 1에서 0까지 빠지는 시간, 초(돌진이 상체까지 덮는다).")]
        [Min(0f)] public float chargeFireBlendOutTime;

        [Tooltip("방울 호령 동작(상체 층)의 길이, 초. 클립 Ember_HornCall의 길이(1배속)와 같게 둔다.")]
        [Min(0.01f)] public float hornCallLength;

        [Tooltip("방울 호령 동작이 들어오는 시간, 초.")]
        [Min(0f)] public float hornCallBlendInTime;

        [Tooltip("방울 호령 동작이 끝에서 빠지는 시간, 초.")]
        [Min(0f)] public float hornCallBlendOutTime;

        public static CharacterAnimationSettings Default => new CharacterAnimationSettings
        {
            velocitySmoothTime = 0.12f,
            fullBlendSpeed = 1.5f,
            // 클립 원본의 이동량(앞·옆 2.04m/s, 뒤 1.73m/s) × 모델 크기 1.215.
            forwardClipSpeed = 2.42f,
            backwardClipSpeed = 2.08f,
            sideClipSpeed = 2.4f,
            minPlaybackSpeed = 0.5f,
            maxPlaybackSpeed = 2.8f,
            fireHoldTime = 0.2f,
            fireBlendInTime = 0.08f,
            fireBlendOutTime = 0.25f,
            chargeFireBlendOutTime = 0.05f,
            // 클립 2~41프레임 @30fps. 주먹을 들고(19~20프레임이 가장 높다) 소총 자세로 돌아온다.
            hornCallLength = 1.3f,
            hornCallBlendInTime = 0.12f,
            hornCallBlendOutTime = 0.3f,
        };
    }

    /// <summary>CharacterAnimationState.Step에 넣는 한 프레임의 값. 모두 읽기 전용 뷰와 오브젝트에서 얻는다.</summary>
    public struct CharacterAnimationInput
    {
        /// <summary>몸의 속도(월드), m/s. 높이(y)는 보지 않는다.</summary>
        public Vector3 Velocity;

        /// <summary>몸이 보는 방향(월드). 높이는 보지 않는다.</summary>
        public Vector3 Forward;

        /// <summary>돌진 중인지(IEmberKitView.IsCharging).</summary>
        public bool Charging;

        /// <summary>무기의 발 수(IWeaponView.ShotCount). 늘기만 한다.</summary>
        public int ShotCount;

        /// <summary>발 수를 내는 무기 뷰가 지난 Step 뒤에 바뀌었는지(새 판, 다시 연결).</summary>
        public bool ShotSourceChanged;

        /// <summary>방울 호령을 시전하거나 효과가 걸려 있는지(IEmberKitView.IsHornCallCasting || IsHornCallActive).</summary>
        public bool HornCallActive;

        /// <summary>방울 호령을 시전하는 중인지(IEmberKitView.IsHornCallCasting). 앞 호령의 효과가 아직 걸려 있을 때 다시 쓴 것을 알아보는 데 쓴다.</summary>
        public bool HornCallCasting;

        /// <summary>스킬 뷰가 지난 Step 뒤에 바뀌었는지(새 판, 다시 연결).</summary>
        public bool KitSourceChanged;
    }

    /// <summary>
    /// 캐릭터 애니메이터에 넣을 값을 계산한다(#219). 유니티 오브젝트를 보지 않는 순수 계산이라 에디트 모드 테스트로 확인한다.
    /// 매 프레임 Step에 CharacterAnimationInput(몸의 속도와 방향, 돌진 중인지, 무기의 발 수, 방울 호령이 켜져 있는지)을 넣으면
    /// 이동 블렌드 좌표(Blend: x 오른쪽, y 앞, 길이 0~1), 이동 재생 속도, 상체 쏘기 층의 무게와 이번 프레임의 반동 횟수,
    /// 호령 동작을 시작하는지와 그 층의 무게, 돌진 여부를 낸다.
    /// <list type="bullet">
    /// <item>속도는 몸 기준(앞 y, 오른쪽 x)으로 바꾼 뒤 velocitySmoothTime으로 부드럽게 따라간다. 돌진 중에는 0을 따라간다(돌진 동작이 덮는다).</item>
    /// <item>블렌드 방향은 속도 방향, 길이는 속도 / fullBlendSpeed(최대 1). 느리면 가운데(서기)와 섞인다.</item>
    /// <item>재생 속도는 속도 / 그 방향의 클립 속도(앞·뒤·옆 클립 속도로 만든 타원). 블렌드 길이만큼 1배에서 그 값으로 섞고 하한·상한으로 자른다.</item>
    /// <item>반동: 발 수가 는 만큼이 이번 프레임의 반동 횟수(KicksThisFrame)다. 한 프레임에 두 발이면 2다. 발 수를 내는 쪽이 바뀌었거나
    /// (새 판, 다시 연결) 발 수가 줄었으면 그 값을 새 기준으로 삼기만 하고 반동으로 세지 않는다. 돌진 중의 발도 센다(무게가 0이라 보이지 않는다).</item>
    /// <item>쏘기 무게는 마지막 발 뒤 fireHoldTime 동안 1을 향해, 그 뒤 0을 향해 일정한 빠르기로 간다. 돌진 중에는 더 빨리 0으로 간다.</item>
    /// <item>방울 호령: 호령이 꺼짐에서 켜짐으로 바뀐 Step, 또는 켜져 있는 채로 새 시전이 시작된 Step에 한 번 시작한다(HornCallStarted). 스킬 뷰가 바뀐 Step은 기준만 잡는다
    /// (이미 켜진 호령에 다시 연결해도 시작하지 않는다). 동작은 hornCallLength 동안 한 번이고(6초 효과 내내가 아니다),
    /// 무게는 처음 hornCallBlendInTime 동안 오르고 끝의 hornCallBlendOutTime 동안 내려간다. 호령 층은 쏘기 층 위라 동작 중에는
    /// 상체를 호령이 갖고, 그 사이의 발은 아래의 쏘기 층에서 이어 돌다가 호령이 빠지면 다시 보인다.
    /// 돌진 중에 켜졌으면 돌진이 끝나는 Step까지 미뤘다가, 그때 호령이 아직 켜져 있으면 시작한다. 돌진이 시작되면 하던 동작을 끊고 빨리 뺀다.
    /// 호령이 효과 없이 꺼지거나(시전 중 쓰러짐 등 취소) 스킬 뷰가 바뀌면(새 판) 하던 동작을 끊고 hornCallBlendOutTime 동안 뺀다.</item>
    /// </list>
    /// </summary>
    public sealed class CharacterAnimationState
    {
        private CharacterAnimationSettings settings;
        private float sinceLastShot = float.PositiveInfinity;
        private int shotBaseline;
        private bool hornCallWasActive;
        private bool hornCallWasCasting;
        private bool hornCallPending;
        private bool gesturePlaying;
        private float gestureTime;

        public CharacterAnimationState(CharacterAnimationSettings settings)
        {
            this.settings = settings;
        }

        /// <summary>몸 기준 평면 속도(x 오른쪽, y 앞), m/s. 부드럽게 따라간 값.</summary>
        public Vector2 SmoothedVelocity { get; private set; }

        /// <summary>이동 블렌드 좌표. 방향은 몸 기준(x 오른쪽, y 앞), 길이 0~1.</summary>
        public Vector2 Blend { get; private set; }

        /// <summary>이동 상태의 재생 속도(배).</summary>
        public float PlaybackSpeed { get; private set; } = 1f;

        /// <summary>상체 쏘기 층의 무게, 0~1.</summary>
        public float FireWeight { get; private set; }

        /// <summary>이번 Step에서 늘어난 발 수. 발마다 반동을 처음부터 다시 튼다.</summary>
        public int KicksThisFrame { get; private set; }

        /// <summary>Reset 뒤 센 반동의 합. 확인용.</summary>
        public int TotalKicks { get; private set; }

        /// <summary>돌진 동작을 틀지.</summary>
        public bool Charging { get; private set; }

        /// <summary>이번 Step에 방울 호령 동작을 처음부터 시작하는지.</summary>
        public bool HornCallStarted { get; private set; }

        /// <summary>Reset 뒤 시작한 호령 동작 수. 확인용.</summary>
        public int TotalHornCalls { get; private set; }

        /// <summary>상체 호령 층의 무게, 0~1.</summary>
        public float HornCallWeight { get; private set; }

        /// <summary>
        /// 지금 Step에 튼 호령 동작이 이어지고 있는지. 동작이 끝났거나, 돌진·시전 취소·스킬 뷰 바뀜으로 끊겼으면 false다
        /// (무게는 그 뒤에도 잠깐 빠지는 중일 수 있다). 끊긴 동작의 클립이 보낸 이벤트를 거르는 데 쓴다(EmberAnimationEvents).
        /// </summary>
        public bool HornCallGesturePlaying => gesturePlaying;

        public CharacterAnimationSettings Settings
        {
            get => settings;
            set => settings = value;
        }

        /// <summary>값을 처음 상태로 되돌린다(서 있고, 쏘지 않고, 돌진하지 않는다).</summary>
        public void Reset()
        {
            SmoothedVelocity = Vector2.zero;
            Blend = Vector2.zero;
            PlaybackSpeed = 1f;
            FireWeight = 0f;
            Charging = false;
            sinceLastShot = float.PositiveInfinity;
            shotBaseline = 0;
            KicksThisFrame = 0;
            TotalKicks = 0;
            hornCallWasActive = false;
            hornCallWasCasting = false;
            hornCallPending = false;
            gesturePlaying = false;
            gestureTime = 0f;
            HornCallStarted = false;
            TotalHornCalls = 0;
            HornCallWeight = 0f;
        }

        /// <summary>
        /// 한 프레임을 진행한다. dt가 0 이하거나 NaN이면 아무것도 하지 않는다(발 수와 호령의 기준도 그대로다).
        /// </summary>
        public void Step(float dt, in CharacterAnimationInput input)
        {
            KicksThisFrame = 0;
            HornCallStarted = false;
            if (!(dt > 0f))
            {
                return;
            }

            var charging = input.Charging;
            if (!input.ShotSourceChanged && input.ShotCount > shotBaseline)
            {
                KicksThisFrame = input.ShotCount - shotBaseline;
                TotalKicks += KicksThisFrame;
            }

            shotBaseline = input.ShotCount;
            var firedThisFrame = KicksThisFrame > 0;

            Charging = charging;
            StepHornCall(dt, input);

            var target = charging ? Vector2.zero : ToLocalPlanar(input.Velocity, input.Forward);
            var follow = settings.velocitySmoothTime > 0f ? 1f - Mathf.Exp(-dt / settings.velocitySmoothTime) : 1f;
            SmoothedVelocity = Vector2.Lerp(SmoothedVelocity, target, follow);

            var speed = SmoothedVelocity.magnitude;
            if (speed < 1e-4f)
            {
                Blend = Vector2.zero;
                PlaybackSpeed = 1f;
            }
            else
            {
                var direction = SmoothedVelocity / speed;
                var amount = Mathf.Clamp01(speed / settings.fullBlendSpeed);
                Blend = direction * amount;
                var matched = speed / ClipSpeed(direction);
                PlaybackSpeed = Mathf.Clamp(Mathf.Lerp(1f, matched, amount), settings.minPlaybackSpeed,
                    Mathf.Max(settings.minPlaybackSpeed, settings.maxPlaybackSpeed));
            }

            sinceLastShot = firedThisFrame ? 0f : sinceLastShot + dt;
            var firing = !charging && sinceLastShot < settings.fireHoldTime;
            float blendTime;
            if (firing)
            {
                blendTime = settings.fireBlendInTime;
            }
            else
            {
                blendTime = charging ? settings.chargeFireBlendOutTime : settings.fireBlendOutTime;
            }

            FireWeight = blendTime > 0f
                ? Mathf.MoveTowards(FireWeight, firing ? 1f : 0f, dt / blendTime)
                : (firing ? 1f : 0f);
        }

        private void StepHornCall(float dt, in CharacterAnimationInput input)
        {
            if (input.KitSourceChanged || !input.HornCallActive)
            {
                // 시전이 취소됐거나(쓰러짐 등, 효과 없이 꺼짐) 스킬 뷰가 바뀌었으면(새 판) 하던 동작도 끊고 내린다.
                // 그래야 걸리지 않은 호령이 걸린 것처럼 보이지 않고, 앞 판의 동작이 새 판의 시전을 대신하지 않는다.
                hornCallPending = false;
                gesturePlaying = false;
            }
            else if (!hornCallWasActive || (input.HornCallCasting && !hornCallWasCasting))
            {
                // 꺼져 있다가 켜졌거나, 앞 호령의 효과가 아직 걸려 있는 동안 새 시전이 시작됐다(효과는 건 순간부터 세서
                // 스킬의 지속보다 시전 시간만큼 늦게 끝나므로, 재사용 대기가 없으면 그 사이에 다시 쓸 수 있다).
                hornCallPending = true;
            }

            if (hornCallPending && !input.Charging)
            {
                hornCallPending = false;
                gesturePlaying = true;
                gestureTime = 0f;
                HornCallStarted = true;
                TotalHornCalls++;
            }

            hornCallWasActive = input.HornCallActive;
            hornCallWasCasting = input.HornCallCasting;
            if (input.Charging)
            {
                gesturePlaying = false;
            }

            if (gesturePlaying)
            {
                gestureTime += dt;
                if (gestureTime >= settings.hornCallLength)
                {
                    gesturePlaying = false;
                }
            }

            if (gesturePlaying)
            {
                var rise = settings.hornCallBlendInTime > 0f ? Mathf.Clamp01(gestureTime / settings.hornCallBlendInTime) : 1f;
                var fall = settings.hornCallBlendOutTime > 0f
                    ? Mathf.Clamp01((settings.hornCallLength - gestureTime) / settings.hornCallBlendOutTime)
                    : 1f;
                HornCallWeight = Mathf.Min(rise, fall);
                return;
            }

            var outTime = input.Charging ? settings.chargeFireBlendOutTime : settings.hornCallBlendOutTime;
            HornCallWeight = outTime > 0f ? Mathf.MoveTowards(HornCallWeight, 0f, dt / outTime) : 0f;
        }

        /// <summary>
        /// direction(몸 기준, 길이 1) 방향으로 클립을 1배속으로 틀 때 발이 맞는 속도, m/s.
        /// 앞·뒤 클립 속도와 옆 클립 속도를 반지름으로 하는 타원 위의 값이다.
        /// </summary>
        internal float ClipSpeed(Vector2 direction)
        {
            var along = direction.y >= 0f ? settings.forwardClipSpeed : settings.backwardClipSpeed;
            var side = settings.sideClipSpeed;
            var x = direction.x / Mathf.Max(side, 0.01f);
            var y = direction.y / Mathf.Max(along, 0.01f);
            var inverse = Mathf.Sqrt(x * x + y * y);
            return inverse > 0f ? 1f / inverse : along;
        }

        /// <summary>월드 속도를 몸 기준 평면 속도(x 오른쪽, y 앞)로 바꾼다. forward가 수평 성분이 없으면 월드 +Z를 앞으로 본다.</summary>
        public static Vector2 ToLocalPlanar(Vector3 worldVelocity, Vector3 forward)
        {
            var flatForward = new Vector3(forward.x, 0f, forward.z);
            if (flatForward.sqrMagnitude < 1e-8f)
            {
                flatForward = Vector3.forward;
            }

            flatForward.Normalize();
            var right = new Vector3(flatForward.z, 0f, -flatForward.x);
            return new Vector2(Vector3.Dot(worldVelocity, right), Vector3.Dot(worldVelocity, flatForward));
        }
    }
}
