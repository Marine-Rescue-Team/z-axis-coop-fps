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

        [Tooltip("옆으로 달리기 클립(오른쪽과 왼쪽이 같다)의 1배속 이동 속도, m/s.")]
        [Min(0.01f)] public float sideClipSpeed;

        [Tooltip("앉아서 앞으로 가는 클립의 1배속 이동 속도, m/s. 앉아 있을 때 재생 속도를 이 세 값으로 맞춘다(#230).")]
        [Min(0.01f)] public float crouchForwardClipSpeed;

        [Tooltip("앉아서 뒤로 가는 클립의 1배속 이동 속도, m/s.")]
        [Min(0.01f)] public float crouchBackwardClipSpeed;

        [Tooltip("앉아서 옆으로 가는 클립(오른쪽과 왼쪽이 같다)의 1배속 이동 속도, m/s.")]
        [Min(0.01f)] public float crouchSideClipSpeed;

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

        [Tooltip("땅을 떠날 때 위로 이 속도(m/s) 이상이면 점프로 본다(#230). 그보다 느리면(턱에서 걸어 떨어짐) 점프 동작 없이 낙하로 간다.")]
        [Min(0f)] public float jumpDetectSpeed;

        [Tooltip("점프 동작의 길이, 초. 클립 Ember_Jump의 길이(1배속)와 같게 둔다. 이 시간이 지나도 공중이면 낙하로 넘어간다.")]
        [Min(0.01f)] public float jumpLength;

        [Tooltip("점프 없이 땅을 떠난 뒤 이 시간(초) 넘게 공중이어야 낙하 동작을 튼다. 계단·턱을 내려갈 때 잠깐 뜨는 것은 무시한다.")]
        [Min(0f)] public float fallDelay;

        [Tooltip("착지 동작을 보이는 시간, 초(서 있을 때). 클립 Ember_Landing(0.7초)의 무릎을 굽혔다 펴는 앞부분이다.")]
        [Min(0f)] public float landTime;

        [Tooltip("착지할 때나 착지 중에 이 속도(m/s) 이상으로 움직이면 착지 동작을 landMovingTime에 끊고 이동으로 간다(제자리 착지 동작 중에 미끄러지지 않게).")]
        [Min(0f)] public float landMoveSpeed;

        [Tooltip("움직이며 착지할 때 착지 동작을 보이는 시간, 초.")]
        [Min(0f)] public float landMovingTime;

        [Tooltip("재장전 동작(상체 재장전 층)이 0에서 1까지 들어오는 시간, 초(#263). 동작 위치는 재장전 진행 값이 정한다.")]
        [Min(0f)] public float reloadBlendInTime;

        [Tooltip("재장전이 끝나거나 끊겼을 때 재장전 동작이 1에서 0까지 빠지는 시간, 초. 빠지는 동안 동작은 마지막 위치에 멈춰 있다.")]
        [Min(0f)] public float reloadBlendOutTime;

        [Tooltip("재장전 진행(0~1) 중 무기에서 탄창이 빠져 떨어지는 순간. 클립 Ember_Reload에서 탄창이 미끄러져 나오기 시작하는 프레임이다.")]
        [Range(0f, 1f)] public float magazineReleaseProgress;

        [Tooltip("재장전 진행(0~1) 중 내 1인칭 화면에서 탄창이 떨어지는 순간. 1인칭 클립 Ember_FirstPerson_Reload에서 탄창을 든 왼손이 화면 아래로 나가 가려진 동안이어야 한다.")]
        [Range(0f, 1f)] public float firstPersonMagazineReleaseProgress;

        [Tooltip("재장전 진행(0~1) 중 새 탄창을 무기에 다시 보이는 순간. 왼손이 새 탄창을 탄창 자리에 밀어 넣는 프레임이다.")]
        [Range(0f, 1f)] public float magazineReseatProgress;

        public static CharacterAnimationSettings Default => new CharacterAnimationSettings
        {
            velocitySmoothTime = 0.12f,
            fullBlendSpeed = 1.5f,
            // 클립 원본의 이동량(앞·옆 2.04m/s, 뒤 1.73m/s) × 모델 크기 1.215.
            forwardClipSpeed = 2.42f,
            backwardClipSpeed = 2.08f,
            sideClipSpeed = 2.4f,
            // 앉은 이동 클립 원본의 이동량(앞 1.08m/s, 뒤 0.918m/s, 옆 1.02m/s: 2~26프레임 @30fps에 86.4/73.44/81.6cm) × 모델 크기 1.215.
            crouchForwardClipSpeed = 1.31f,
            crouchBackwardClipSpeed = 1.12f,
            crouchSideClipSpeed = 1.24f,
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
            // 점프 속도는 7m/s. 계단·경사를 따라 내려갈 때의 위 속도는 0 이하라 걸리지 않는다.
            jumpDetectSpeed = 1.5f,
            // 클립 2~14프레임 @30fps. 끝 자세가 낙하 클립의 첫 자세다.
            jumpLength = 0.4f,
            fallDelay = 0.2f,
            landTime = 0.45f,
            landMoveSpeed = 1f,
            landMovingTime = 0.15f,
            reloadBlendInTime = 0.12f,
            reloadBlendOutTime = 0.2f,
            // 클립 2~65프레임 @30fps(2.1초). 탄창은 10프레임에 무기에서 빠져 떨어지고(8/63), 새 탄창이 33프레임에 탄창 자리에 들어간다(31/63).
            magazineReleaseProgress = 8f / 63f,
            magazineReseatProgress = 31f / 63f,
            // 1인칭 클립(0~63프레임)에서 탄창을 든 왼손은 16프레임에 화면 아래로 나가 28프레임에 다시 들어온다(FOV 60, 위·아래를 봐도 같다).
            // 그 가운데의 21프레임에 떨어뜨려 화면 안에 탄창이 둘 보이지 않게 한다.
            firstPersonMagazineReleaseProgress = 21f / 63f,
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

        /// <summary>발이 땅에 닿아 있지 않은지(#230). 기본값 false는 땅 위다.</summary>
        public bool Airborne;

        /// <summary>몸의 위 방향 속도, m/s(위가 양수). 땅을 떠날 때 점프인지 가리는 데 쓴다.</summary>
        public float VerticalSpeed;

        /// <summary>앉아 있는지(#98, #230).</summary>
        public bool Crouched;

        /// <summary>재장전 중인지(IWeaponView.IsReloading, #263).</summary>
        public bool Reloading;

        /// <summary>재장전 진행, 0~1(IWeaponView.ReloadProgress).</summary>
        public float ReloadProgress;
    }

    /// <summary>몸 층(Base)의 공중 동작 단계(#230). 애니메이터의 정수 파라미터 AirPhase에 이 값을 그대로 넣는다.</summary>
    public enum CharacterAirPhase
    {
        /// <summary>땅 위의 이동(서서, 또는 앉아서).</summary>
        Ground = 0,

        /// <summary>뛰어오르는 동작(한 번).</summary>
        Jump = 1,

        /// <summary>공중에서 떨어지는 동작(반복).</summary>
        Fall = 2,

        /// <summary>땅에 닿는 동작(한 번, 끝까지 틀지 않고 이동으로 넘어간다).</summary>
        Land = 3,
    }

    /// <summary>
    /// 캐릭터 애니메이터에 넣을 값을 계산한다(#219). 유니티 오브젝트를 보지 않는 순수 계산이라 에디트 모드 테스트로 확인한다.
    /// 매 프레임 Step에 CharacterAnimationInput(몸의 속도와 방향, 돌진 중인지, 무기의 발 수, 방울 호령이 켜져 있는지,
    /// 공중인지와 위 속도, 앉았는지)을 넣으면 이동 블렌드 좌표(Blend: x 오른쪽, y 앞, 길이 0~1), 이동 재생 속도, 상체 쏘기 층의 무게와
    /// 이번 프레임의 반동 횟수, 호령 동작을 시작하는지와 그 층의 무게, 돌진 여부, 앉은 이동인지, 공중 동작 단계(AirPhase)를 낸다.
    /// <list type="bullet">
    /// <item>속도는 몸 기준(앞 y, 오른쪽 x)으로 바꾼 뒤 velocitySmoothTime으로 부드럽게 따라간다. 돌진 중에는 0을 따라간다(돌진 동작이 덮는다).</item>
    /// <item>블렌드 방향은 속도 방향, 길이는 속도 / fullBlendSpeed(최대 1). 느리면 가운데(서기)와 섞인다.</item>
    /// <item>옆(90도)과 뒤쪽 대각선(135도) 사이의 방향은 둘 중 한쪽으로 정한다(#302). 옆 클립은 골반을 가는 쪽으로 틀고 앞으로 걷고, 뒤쪽 대각선은
    /// 반대로 틀고 뒤로 걸어서, 둘을 섞은 채 계속 움직이면(벽에 비껴 미끄러질 때 등) 두 다리의 움직임이 지워진다. 바꾸는 각도는 가는 쪽과 돌아오는 쪽을 다르게 두고,
    /// 바뀔 때는 그때의 블렌드에서 새 블렌드로 BackingBlendTime 동안 옮겨 간다. 나머지 방향은 그대로다.</item>
    /// <item>재생 속도는 속도 / 블렌드 방향의 클립 속도(앞·뒤·옆 클립 속도로 만든 타원). 블렌드 길이만큼 1배에서 그 값으로 섞고 하한·상한으로 자른다.</item>
    /// <item>반동: 발 수가 는 만큼이 이번 프레임의 반동 횟수(KicksThisFrame)다. 한 프레임에 두 발이면 2다. 발 수를 내는 쪽이 바뀌었거나
    /// (새 판, 다시 연결) 발 수가 줄었으면 그 값을 새 기준으로 삼기만 하고 반동으로 세지 않는다. 돌진 중의 발도 센다(무게가 0이라 보이지 않는다).</item>
    /// <item>쏘기 무게는 마지막 발 뒤 fireHoldTime 동안 1을 향해, 그 뒤 0을 향해 일정한 빠르기로 간다. 돌진 중에는 더 빨리 0으로 간다.</item>
    /// <item>방울 호령: 호령이 꺼짐에서 켜짐으로 바뀐 Step, 또는 켜져 있는 채로 새 시전이 시작된 Step에 한 번 시작한다(HornCallStarted). 스킬 뷰가 바뀐 Step은 기준만 잡는다
    /// (이미 켜진 호령에 다시 연결해도 시작하지 않는다). 동작은 hornCallLength 동안 한 번이고(6초 효과 내내가 아니다),
    /// 무게는 처음 hornCallBlendInTime 동안 오르고 끝의 hornCallBlendOutTime 동안 내려간다. 호령 층은 쏘기 층 위라 동작 중에는
    /// 상체를 호령이 갖고, 그 사이의 발은 아래의 쏘기 층에서 이어 돌다가 호령이 빠지면 다시 보인다.
    /// 돌진 중에 켜졌으면 돌진이 끝나는 Step까지 미뤘다가, 그때 호령이 아직 켜져 있으면 시작한다. 돌진이 시작되면 하던 동작을 끊고 빨리 뺀다.
    /// 호령이 효과 없이 꺼지거나(시전 중 쓰러짐 등 취소) 스킬 뷰가 바뀌면(새 판) 하던 동작을 끊고 hornCallBlendOutTime 동안 뺀다.</item>
    /// <item>앉기(#230): 앉아 있으면 Crouched를 켠다(돌진 중에는 끈다). 재생 속도는 앉은 이동 클립 속도(crouch*ClipSpeed)로 맞춘다.</item>
    /// <item>공중(#230, AirPhase): 땅을 떠난 Step에 위 속도가 jumpDetectSpeed 이상이면 Jump, jumpLength가 지나면 Fall.
    /// 점프 없이 떠났으면(턱에서 걸어 떨어짐) fallDelay 넘게 공중일 때만 Fall로 간다. 그 전에 다시 땅에 닿으면(계단·턱 내려가기) 아무 동작도 틀지 않는다.
    /// Fall 중에 위 속도가 jumpDetectSpeed 이상이 되면(땅에 닿은 스텝에 바로 다시 뜀) 다시 Jump로 간다.
    /// Jump나 Fall에서 땅에 닿으면 Land를 landTime 동안(그 사이 landMoveSpeed 이상으로 움직이면 landMovingTime에) 보이고 Ground로 돌아간다.
    /// 돌진 중에는 Ground로 두고(돌진 동작이 덮는다) 착지 동작도 틀지 않는다. 돌진이 끝났을 때 공중이면 Fall로 간다.
    /// 상체 층(쏘기, 호령)은 공중과 앉기에서도 그대로 돈다.</item>
    /// <item>재장전(#263, ReloadWeight, ReloadTime): 동작 위치(정규화 시간)는 재장전 진행 그대로라(1인칭과 같다) 재장전 시간과 배율에 상관없이
    /// 탄창이 차는 순간에 끝에 닿는다. 무게는 재장전 중이면 reloadBlendInTime에 1로, 끝나거나 끊기면(부활, 새 판. 코어는 쓰러져도 재장전을 이어 간다) reloadBlendOutTime에 0으로 가고,
    /// 빠지는 동안 위치는 마지막 값에 멈춘다. 돌진 중에는 chargeFireBlendOutTime에 0으로 뺀다(돌진이 상체까지 덮는다). 재장전 층은 쏘기 층 위, 호령 층 아래다.</item>
    /// <item>탄창(#263): 재장전 진행이 magazineReleaseProgress를 넘는 Step에 MagazineDropped를 한 번 켠다(앞 Step이 재장전이 아니었으면 0에서 넘은 것으로 본다).
    /// 그 전에 끊긴 재장전은 떨어뜨리지 않는다. 무기 뷰가 바뀐 Step(새 판, 다시 연결)은 기준만 잡는다. MagazineHidden은 재장전 중 진행이
    /// magazineReleaseProgress 이상 magazineReseatProgress 미만인 동안이다(무기의 탄창을 숨긴다). 돌진과 상관없이 진행만 따른다.</item>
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
        private float airTime;
        private float phaseTime;
        private bool wasReloading;
        private float lastReloadProgress;

        // 프레임 시간을 더한 airTime이 fallDelay와 같아야 할 때 부동소수 오차로 넘는 것을 막는 여유, 초.
        // 15fps에서 1/15초를 세 번 더하면 0.20000002가 되어, 0.2초 "넘게"가 아닌데도 낙하로 갔다.
        private const float FallDelayTolerance = 1e-4f;

        // 도(앞이 0, 옆이 90). 옆걸음과 뒤쪽 대각선 사이에서 바꾸는 각도. 둘 사이의 여유 안에서 흔들리면 바꾸지 않는다.
        private const float SideAngle = 90f;
        private const float BackDiagonalAngle = 135f;
        private const float StartBackingAngle = 120f;
        private const float StopBackingAngle = 105f;

        // 블렌드 길이가 이보다 짧으면 서 있는 것과 같아, 여유도 옮겨 가는 시간도 없이 가까운 쪽을 고른다.
        // 가르는 각도는 한가운데(112.5도)에서 조금 비킨다. 딱 그 각도로 미끄러지기 시작할 때 원본과 복제가 계산 오차로 갈리지 않게 한다.
        private const float StandingBlend = 0.1f;
        private const float StandingBackingAngle = 114f;

        // 초. 옆걸음과 뒤쪽 대각선을 바꾸는 데 걸리는 시간. 골반이 100도쯤 돌아간다.
        private const float BackingBlendTime = 0.25f;

        // 뒤쪽 대각선(뒷걸음) 쪽인지와, 바뀌는 순간의 블렌드, 거기서 옮겨 간 정도 0~1.
        private bool backing;
        private Vector2 backingFrom;
        private float backingProgress = 1f;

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

        /// <summary>앉은 이동 동작을 틀지.</summary>
        public bool Crouched { get; private set; }

        /// <summary>몸 층의 공중 동작 단계.</summary>
        public CharacterAirPhase AirPhase { get; private set; }

        /// <summary>상체 재장전 층의 무게, 0~1(#263).</summary>
        public float ReloadWeight { get; private set; }

        /// <summary>재장전 동작의 정규화 시간, 0~1. 재장전이 끝난 뒤에는 마지막 값을 든다(빠지는 동안 멈춰 있게).</summary>
        public float ReloadTime { get; private set; }

        /// <summary>이번 Step에 탄창이 무기에서 빠져 떨어지는지.</summary>
        public bool MagazineDropped { get; private set; }

        /// <summary>이번 Step에 내 1인칭 화면의 탄창이 왼손에서 떨어지는지(firstPersonMagazineReleaseProgress를 넘은 Step).</summary>
        public bool FirstPersonMagazineDropped { get; private set; }

        /// <summary>Reset 뒤 떨어뜨린 탄창 수. 확인용.</summary>
        public int TotalMagazineDrops { get; private set; }

        /// <summary>무기에 달린 탄창을 숨길지(버린 뒤 새 탄창이 들어가기 전).</summary>
        public bool MagazineHidden { get; private set; }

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
            backing = false;
            backingProgress = 1f;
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
            Crouched = false;
            AirPhase = CharacterAirPhase.Ground;
            airTime = 0f;
            phaseTime = 0f;
            ReloadWeight = 0f;
            ReloadTime = 0f;
            MagazineDropped = false;
            FirstPersonMagazineDropped = false;
            TotalMagazineDrops = 0;
            MagazineHidden = false;
            wasReloading = false;
            lastReloadProgress = 0f;
        }

        /// <summary>
        /// 한 프레임을 진행한다. dt가 0 이하거나 NaN이면 아무것도 하지 않는다(발 수와 호령의 기준도 그대로다).
        /// </summary>
        public void Step(float dt, in CharacterAnimationInput input)
        {
            KicksThisFrame = 0;
            HornCallStarted = false;
            MagazineDropped = false;
            FirstPersonMagazineDropped = false;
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
            Crouched = input.Crouched && !charging;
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
                Blend = StepBlend(dt, SmoothedVelocity / speed, Mathf.Clamp01(speed / settings.fullBlendSpeed));
                var amount = Blend.magnitude;
                var matched = amount > 0f ? speed / ClipSpeed(Blend / amount, Crouched) : 1f;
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

            StepAir(dt, input, speed);
            StepReload(dt, input);
        }

        // 옆과 뒤쪽 대각선 사이가 아니면 움직이는 방향 그대로다. 옮겨 가는 동안에도 블렌드가 한 프레임에 건너뛰지 않는다.
        private Vector2 StepBlend(float dt, Vector2 moving, float amount)
        {
            var angle = Mathf.Atan2(Mathf.Abs(moving.x), moving.y) * Mathf.Rad2Deg;
            if (backingProgress >= 1f && Blend.magnitude < StandingBlend)
            {
                backing = angle > StandingBackingAngle;
            }
            else if (backing ? angle < StopBackingAngle : angle > StartBackingAngle)
            {
                backing = !backing;
                backingFrom = Blend;
                backingProgress = 0f;
            }

            var shown = backing ? Mathf.Max(angle, BackDiagonalAngle) : Mathf.Min(angle, SideAngle);
            var radians = shown * Mathf.Deg2Rad;
            var target = shown == angle
                ? moving * amount
                : new Vector2(Mathf.Sign(moving.x) * Mathf.Sin(radians), Mathf.Cos(radians)) * amount;
            backingProgress = Mathf.MoveTowards(backingProgress, 1f, dt / BackingBlendTime);
            return Vector2.Lerp(backingFrom, target, backingProgress);
        }

        private void StepReload(float dt, in CharacterAnimationInput input)
        {
            var progress = input.Reloading ? Mathf.Clamp01(input.ReloadProgress) : 0f;
            if (input.Reloading && !input.ShotSourceChanged)
            {
                // 앞 Step이 재장전이 아니었거나 진행이 줄었으면(끝나자마자 새 재장전) 이번 재장전은 0에서 시작한 것이다.
                var from = wasReloading && progress >= lastReloadProgress ? lastReloadProgress : 0f;
                if (from < settings.magazineReleaseProgress && progress >= settings.magazineReleaseProgress)
                {
                    MagazineDropped = true;
                    TotalMagazineDrops++;
                }

                FirstPersonMagazineDropped = from < settings.firstPersonMagazineReleaseProgress &&
                                             progress >= settings.firstPersonMagazineReleaseProgress;
            }

            wasReloading = input.Reloading;
            lastReloadProgress = progress;
            MagazineHidden = input.Reloading && progress >= settings.magazineReleaseProgress &&
                             progress < settings.magazineReseatProgress;

            if (input.Reloading)
            {
                ReloadTime = progress;
            }

            var target = input.Reloading && !input.Charging ? 1f : 0f;
            float blendTime;
            if (target > 0f)
            {
                blendTime = settings.reloadBlendInTime;
            }
            else
            {
                blendTime = input.Charging ? settings.chargeFireBlendOutTime : settings.reloadBlendOutTime;
            }

            ReloadWeight = blendTime > 0f ? Mathf.MoveTowards(ReloadWeight, target, dt / blendTime) : target;
        }

        private void StepAir(float dt, in CharacterAnimationInput input, float planarSpeed)
        {
            airTime = input.Airborne ? airTime + dt : 0f;
            if (input.Charging)
            {
                // 돌진 동작이 덮는다. 끝났을 때 아직 공중이면 아래에서 바로 Fall로 간다(airTime은 계속 셌다).
                AirPhase = CharacterAirPhase.Ground;
                phaseTime = 0f;
                return;
            }

            phaseTime += dt;
            switch (AirPhase)
            {
                case CharacterAirPhase.Jump:
                case CharacterAirPhase.Fall:
                    if (!input.Airborne)
                    {
                        SetAirPhase(CharacterAirPhase.Land);
                    }
                    else if (AirPhase == CharacterAirPhase.Fall && input.VerticalSpeed >= settings.jumpDetectSpeed)
                    {
                        // 땅에 닿은 스텝에 바로 다시 뛰면 모터가 땅 위를 한 번도 알리지 않는다. 위로 빠르면 새 점프로 본다.
                        SetAirPhase(CharacterAirPhase.Jump);
                    }
                    else if (AirPhase == CharacterAirPhase.Jump && phaseTime >= settings.jumpLength)
                    {
                        SetAirPhase(CharacterAirPhase.Fall);
                    }

                    return;
                case CharacterAirPhase.Land:
                    if (!input.Airborne)
                    {
                        var moving = planarSpeed >= settings.landMoveSpeed;
                        if (phaseTime >= settings.landTime || (moving && phaseTime >= settings.landMovingTime))
                        {
                            SetAirPhase(CharacterAirPhase.Ground);
                        }

                        return;
                    }

                    break;
            }

            // 땅 위(또는 착지 중)에서 공중으로: 위로 빠르면 점프, 아니면 fallDelay가 지나야 낙하.
            if (!input.Airborne)
            {
                return;
            }

            if (input.VerticalSpeed >= settings.jumpDetectSpeed)
            {
                SetAirPhase(CharacterAirPhase.Jump);
            }
            else if (airTime > settings.fallDelay + FallDelayTolerance)
            {
                SetAirPhase(CharacterAirPhase.Fall);
            }
        }

        private void SetAirPhase(CharacterAirPhase phase)
        {
            AirPhase = phase;
            phaseTime = 0f;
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
        /// 앞·뒤 클립 속도와 옆 클립 속도를 반지름으로 하는 타원 위의 값이다. crouched면 앉은 이동 클립의 속도로 잰다.
        /// </summary>
        internal float ClipSpeed(Vector2 direction, bool crouched = false)
        {
            var along = direction.y >= 0f
                ? (crouched ? settings.crouchForwardClipSpeed : settings.forwardClipSpeed)
                : (crouched ? settings.crouchBackwardClipSpeed : settings.backwardClipSpeed);
            var side = crouched ? settings.crouchSideClipSpeed : settings.sideClipSpeed;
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
