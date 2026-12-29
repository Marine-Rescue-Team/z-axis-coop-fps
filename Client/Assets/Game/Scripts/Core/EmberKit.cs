using System;
using System.Collections.Generic;
using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 엠버의 전투 묶음(Hero)을 만들고 스킬 효과를 낸다.
    /// 스킬 1 뿔 들이받기: 지속 시간 동안 정한 방향으로 돌진한다(TryCharge로 쓴다). 닿은 적은 한 번 피해를 받고, 돌진이 끝날 때까지
    /// 엠버 앞에 붙어 끌려간다(Carried, 끌려가는 동안 Unit.IsHeld). 자리는 ChargeCarryRule이 정하고, 옮기는 일은 바깥 계층이 한다.
    /// 닿음: 엠버에서 판정 반경 안의 살아 있는 적, 그리고 끌려가던 적과 몸이 닿은 살아 있는 적(TryCarry, 바깥 계층이 알려 준다).
    /// 돌진 시작점보다 뒤(돌진 방향 기준)에 있는 적은 닿지 않는다(임시 규칙).
    /// 끌려가던 적이 벽에 막히면 그 자리에 남고 추가 피해와 기절을 받는다(TryCarryBlocked).
    /// 막힌 적이 엠버의 길에 있으면 길에 있는 끌려가던 적 모두가 막힌 것이 되고 돌진이 멈춘다.
    /// 끌려가던 적이 상자에 막히면 상자가 부서지고 그 적은 추가 피해와 기절을 받되 계속 끌려가며, 돌진은 잠깐 멈췄다가 이어진다.
    /// 돌진이 끝나면(끝까지 가서, 길이 막혀서, 엠버가 벽에 막혀서) 벽에 막히지 않은 적을 엠버가 멈춘 자리에서 한 번 밀어낸다(ChargePushed).
    /// 미는 방향은 돌진 방향을 주로 하고 돌진 경로의 중심선에서 치우친 만큼 옆으로 기운다(ChargePushRule).
    /// 미는 세기는 그 적이 끌려간 시간이 길수록 약하다(PushScaleOf, #159).
    /// 엠버가 쓰러지거나 빠져 끝나면 밀지 않고 그 자리에 놓는다.
    /// 밀리던 적이 벽이나 상자에 막히면 추가 피해를 주고 기절시키며, 막은 상자는 부순다(TryPushBlocked, 바깥 계층이 알려 준다).
    /// 추가 피해와 기절은 한 번의 돌진에 대상마다 한 번이다(끌려가다 벽에 막힌 적은 밀지 않는다).
    /// 닿은 파괴 가능한 물체는 돌진 공통 규칙(Breaker)으로 부수고, 닿은 자리에서 잠깐(Definition.ChargeCrateHitPause) 멈췄다가
    /// 남은 돌진 시간 동안 같은 방향으로 이어 간다(#127). 멈춘 동안에도 돌진 시간은 흐르므로 그만큼 돌진 거리가 줄어든다.
    /// 벽에 정면으로 막히면 돌진이 끝난다(TryStopAtWall, 임시 규칙). 물체나 벽이 닿았는지는 바깥 계층이 알려 준다(ICharge).
    /// 돌진 중에는 점프할 수 없다(CanJump).
    /// 돌진은 서서 한다(#98): 돌진 중에는 앉을 수 없고(CanCrouch), 일어설 수 없는 자리에서는 돌진을 쓸 수 없다(CanStand, TryCharge).
    /// 스킬 2 방울 호령: 지속 시간 동안 반경 안 아군(엠버 포함)의 이동 속도와 재장전 속도를 올린다.
    /// 쓰면 시전(IsHornCallCasting)이 시작되고, 시전 시간(Definition.HornCallWindUp)이 지난 Tick에 그때의 위치로 대상을 정해
    /// 효과를 건다(IsHornCallActive). 시전 시간은 호령 동작에서 팔이 내려오는 순간과 같은 값이라, 애니메이션이 없는 서버도 같은 때에 건다(#195).
    /// 효과는 건 순간부터 지속 시간(HornCall.Duration) 동안이다. 재사용 대기와 공용 간격은 스킬의 것(Ability)이라
    /// 지금처럼 누른 순간을 기준으로 간다(스킬의 지속은 누른 순간부터 세므로 효과보다 시전 시간만큼 먼저 끝난다).
    /// 시전 중 엠버가 쓰러지거나 빠지면 시전을 버린다(효과를 걸지 않는다).
    /// 궁극기 붉은 코 폭주: 지속 시간 동안 엠버 무기의 피해와 연사를 올리고, 쏴도 탄창의 탄을 쓰지 않는다.
    /// 배율은 효과가 켜질 때 곱하고 꺼질 때 같은 값으로 나눈다. 탄을 쓰지 않는 효과(Attack.AmmoFreeCount)도 켜질 때 1 올리고 꺼질 때 1 내린다.
    /// 호령과 폭주가 대상에게 거는 효과는 대상 유닛의 효과(Unit.AddEffect)로 등록해 되돌린다. 대상이 쓰러지거나 빠지면 그 대상의 효과만
    /// 바로 끝나고(기획서: 쓰러지면 본인에게 걸린 효과는 모두 사라짐), 뒤에 지속 시간이 끝나도 다시 나누지 않는다.
    /// 폭주는 엠버 자신에게만 거는 효과라 효과가 끝나면 궁극기도 끝난다(Ended). 호령은 남은 대상이 있어도 지속 시간까지 켜져 있다.
    /// 시간은 EmberKit.Tick 한 곳으로만 흘린다(돌진 판정 후 Hero.Abilities.Tick을 부른다). Hero.Abilities.Tick을 따로 부르지 않는다.
    /// 실제 이동(돌진 이동, 끌고 가기, 밀려나는 이동)은 바깥 계층이 IsCharging, ChargeStep, Carried, GetCarryLayout, ChargePushed를 보고 한다.
    /// 기절의 시간은 대상 유닛의 것이라 UnitRegistry.Tick이 흘린다(Unit.Stun).
    /// </summary>
    public sealed class EmberKit : ICharge
    {
        public Hero Hero { get; }
        /// <summary>지금 수치. SetDefinition으로 바꿔 끼울 수 있다(#158).</summary>
        public EmberKitDefinition Definition { get; private set; }

        /// <summary>
        /// 지금 방울 호령 효과를 받고 있는 대상. 켜질 때 정하고, 꺼질 때 남은 대상을 되돌린 뒤 비운다.
        /// 도중에 쓰러지거나 빠진 대상은 그때 되돌리고 뺀다.
        /// </summary>
        public IReadOnlyList<Hero> HornCallTargets => hornCallTargets;

        /// <summary>방울 호령을 시전하는 중인지. 쓴 순간부터 효과가 걸리거나(시전 시간이 지남) 버려질 때까지.</summary>
        public bool IsHornCallCasting { get; private set; }

        /// <summary>방울 호령 효과가 걸려 있는지. 건 순간부터 지속 시간이 끝날 때까지(남은 대상이 없어도 켜져 있다).</summary>
        public bool IsHornCallActive { get; private set; }

        /// <summary>방울 호령 효과를 건 횟수. 걸 때마다 1 는다. 앞 효과가 남아 있는 채로 다시 걸린 것(IsHornCallActive가 끊기지 않음)을 바깥 계층이 알아보는 데 쓴다.</summary>
        public int HornCallApplyCount { get; private set; }

        /// <summary>방울 호령 효과의 남은 시간, 초. 걸려 있지 않으면 0.</summary>
        public float HornCallRemaining { get; private set; }

        /// <summary>돌진 중인지. 돌진 Ability의 효과가 켜져 있는 동안이다.</summary>
        public bool IsCharging => charge.IsActive;

        /// <summary>지금(또는 마지막) 돌진 방향. 길이 1인 수평 벡터이고, 돌진을 시작할 때 고정된다.</summary>
        public Vector3 ChargeDirection { get; private set; } = Vector3.UnitZ;

        /// <summary>돌진을 쓴 횟수.</summary>
        public int ChargeCount { get; private set; }

        /// <summary>
        /// 다른 PC가 이 엠버를 옮기는지(#195). true면 돌진은 허락만 하고 이동(ChargeStep)은 셈하지 않는다. 그 PC가 BeginRemoteCharge로 시작을,
        /// EndRemoteCharge나 TryStopAtWall로 끝을 알리고, 그동안 엠버의 위치는 바깥 계층이 받은 값으로 옮긴다. 시작을 알리기 전에는
        /// 적을 끌지 않고 돌진 시간도 세지 않는다. 끝을 알리지 않아도 지속 시간 + RemoteChargeSlack이 지나면 끝난다.
        /// 돌진 도중 false로 바꾸면(접속이 끊김) 남은 만큼 여기서 옮기고 제때 끝낸다.
        /// </summary>
        public bool ChargeMovedRemotely
        {
            get => chargeMovedRemotely;
            set
            {
                if (value == chargeMovedRemotely)
                {
                    return;
                }

                var left = ChargeTimeLeft;
                chargeMovedRemotely = value;
                if (!IsCharging)
                {
                    return;
                }

                lastChargePosition = Hero.Unit.Position;
                if (!IsChargeBegun)
                {
                    IsChargeBegun = true;
                    ChargeStart = Hero.Unit.Position;
                }

                charge.SetActiveRemaining(value ? left + RemoteChargeSlack : left);
            }
        }

        /// <summary>돌진 이동이 시작됐는지. 다른 PC가 옮기는 엠버만 돌진을 쓴 순간(IsCharging)보다 늦다.</summary>
        public bool IsChargeBegun { get; private set; }

        /// <summary>
        /// 다른 PC가 옮기는 돌진의 시작이나 끝 알림을 지속 시간에 더해 기다리는 시간, 초. 왕복 지연과 지터를 넉넉히 덮는다.
        /// </summary>
        public const float RemoteChargeSlack = 1f;

        /// <summary>
        /// 지금(또는 마지막) 돌진의 시작점. 돌진을 시작할 때 엠버의 Unit.Position으로 고정된다.
        /// 미는 방향의 기준인 중심선(시작점에서 ChargeDirection으로 뻗은 선)이 여기서 나온다.
        /// </summary>
        public Vector3 ChargeStart { get; private set; }

        /// <summary>
        /// 실제 이동에 쓸 이동 속도 배율. 돌진 중이면 0(스스로 걷지 않고 돌진 이동만 한다), 아니면 Hero.MoveSpeedMultiplier.
        /// Hero 값을 바꾸지 않고 읽을 때 계산하므로, 돌진 중에 방울 호령이 켜지거나 꺼져도 돌진이 끝나면 그때의 값이 나온다.
        /// </summary>
        public float EffectiveMoveSpeedMultiplier => IsCharging ? 0f : Hero.MoveSpeedMultiplier;

        /// <summary>
        /// 점프할 수 있는지(기획서: 돌진 중 점프 불가). 돌진 중이거나, 마지막 Tick에 돌진 이동이 있었으면(지속이 그 Tick에 끝났거나
        /// 벽에 닿아 멈췄어도 그 프레임의 마지막 돌진 이동이 남아 있다) false. 바깥 계층이 이동에 반영한다.
        /// </summary>
        public bool CanJump => !IsCharging && !motion.Moved;

        /// <summary>
        /// 앉을 수 있는지(#98: 돌진은 서서 한다). CanJump와 같은 동안 false라, 앉기 키를 누르고 있어도 돌진 중에는 서 있고
        /// 돌진이 끝나면 다시 앉는다. 바깥 계층이 이동에 반영한다.
        /// </summary>
        public bool CanCrouch => !IsCharging && !motion.Moved;

        /// <summary>
        /// 엠버가 지금 자리에서 일어설 수 있는지(#98). 앉아 있고 머리 위가 막혀 false를 돌려주면 TryCharge가 돌진을 쓰지 않는다.
        /// 몸과 지형은 바깥 계층이 알므로 바깥 계층이 넣는다. 없으면 일어설 수 있다고 본다.
        /// </summary>
        public Func<bool> CanStand { get; set; }

        /// <summary>
        /// 마지막 Tick 동안의 돌진 변위, m. Tick을 시작할 때 돌진 중이었으면 min(dt, 남은 지속) × ChargeSpeed × ChargeDirection이라
        /// 지속이 끝나는 Tick도 남은 만큼 들어가고, 프레임 길이와 상관없이 합이 ChargeSpeed × 지속 시간이 된다.
        /// 돌진 중이 아니었거나 그 Tick에 쓰러짐·제거로 취소됐으면 0. 바깥 계층은 Tick 직후 이 값만큼 옮긴다.
        /// 상자에 닿아 멈춘 시간(ChargeCrateHitPause)은 이동에서 빠진다: 그 Tick 뒤 Breaker가 상자를 부수면 닿은 자리까지의 거리에
        /// 멈춤이 끝난 뒤 그 Tick에 남은 시간만큼의 이동을 더한 값으로 줄어들고, 남은 멈춤은 다음 Tick들의 이동에서 빠진다.
        /// 그래서 상자 하나에 닿은 돌진의 합은 프레임 길이와 상관없이 ChargeSpeed × (지속 시간 − 멈춤)이다.
        /// </summary>
        public Vector3 ChargeStep => motion.Step;

        /// <summary>
        /// 뿔 들이받기가 닿은 파괴 가능한 물체를 부순다. 돌진 중이거나, 마지막 Tick에 돌진 이동이 있었으면(지속이 그 Tick에 끝나
        /// 남은 만큼 움직이는 마지막 이동 포함) 부술 수 있다. 바깥 계층은 ChargeStep만큼 옮기기 전에 앞을 살펴 TryBreak를 부른다.
        /// 부숴도 돌진은 끝나지 않는다. 닿은 자리에서 ChargeCrateHitPause 동안 멈췄다가 이어 간다(ChargeStep 설명).
        /// 멈춤이 0이면 ChargeStep도 줄지 않고 그대로 지나간다.
        /// 같은 Tick의 살핌에서 닿은 다른 물체도 부술 수 있고, 멈추는 자리는 그중 가장 가까운 거리다. 멈춤은 닿을 때마다
        /// 새로 시작한다(남은 멈춤에 더하지 않는다).
        /// </summary>
        public ChargeBreaker Breaker { get; }

        /// <summary>
        /// 돌진이 끝나 끌고 가던 적을 밀어냈다. (대상, 밀어낼 수평 변위 m). 변위는 ChargePushRule.Direction(ChargeStart, ChargeDirection,
        /// 그때 대상의 위치, ChargeHitRadius, PushMaxAngle) × PushDistance × 세기(PushScaleOf(대상))다. 중심선 위의 대상은 돌진 방향 그대로,
        /// 판정 반경만큼 옆에 있던 대상은 그쪽 앞으로 PushMaxAngle만큼 기운 대각선으로 밀린다.
        /// 듣는 쪽은 같은 세기를 PushScaleOf로 읽어 뜨는 높이와 시간도 줄인다(LaunchArc.Weakened).
        /// 끌려가다 벽에 막힌 대상과, 엠버가 쓰러지거나 빠져 끝난 돌진의 대상에게는 올리지 않는다. 한 번의 돌진에 대상마다 많아야 한 번이다.
        /// 실제로 옮기는 일(PushDuration 동안 나눠 밀기, 막힘 살피기)은 듣는 쪽이 하고, 막히면 TryPushBlocked로 알린다.
        /// </summary>
        public event Action<Unit, Vector3> ChargePushed;

        /// <summary>
        /// 지금 끌고 가는 적, 닿은 순서. 닿을 때 넣고, 막히거나, 돌진이 끝나 놓거나, 쓰러지거나 빠지면 뺀다.
        /// 여기 있는 적은 붙잡혀 있다(Unit.IsHeld).
        /// </summary>
        public IReadOnlyList<Unit> Carried => carried;

        /// <summary>
        /// 유닛의 몸 반지름, m. 끌고 가는 자리(GetCarryLayout)와 엠버의 길인지(TryCarryBlocked)를 정할 때 엠버와 대상에게 쓴다.
        /// 몸은 바깥 계층이 알므로 바깥 계층이 넣는다. 없거나 0 이하·NaN을 돌려주면 0으로 본다.
        /// </summary>
        public Func<Unit, float> BodyRadius { get; set; }

        private static readonly Team[] Teams = (Team[])Enum.GetValues(typeof(Team));

        private readonly UnitRegistry registry;
        private readonly Func<IEnumerable<Hero>> heroes;
        private readonly List<Hero> hornCallTargets = new List<Hero>();

        // hornCallTargets와 같은 순서로, 각 대상에게 건 효과.
        private readonly List<UnitEffect> hornCallEffects = new List<UnitEffect>();
        private readonly Ability charge;
        private readonly Ability hornCall;
        private readonly Ability frenzy;
        private UnitEffect frenzyEffect;

        // 켤 때 곱한 배율. 끌 때 같은 값으로 나눈다. 켜져 있는 동안 Definition이 바뀌어도(SetDefinition) 정확히 되돌리기 위해서다.
        private float frenzyDamageApplied = 1f;
        private float frenzyFireRateApplied = 1f;
        private float hornCallMoveSpeedApplied = 1f;
        private float hornCallReloadSpeedApplied = 1f;
        // 이번 돌진에서 닿은 대상(끌려가는 중이든, 막혔든, 쓰러졌든). 한 번의 돌진에 대상마다 한 번만 닿는다.
        private readonly HashSet<Unit> chargePushed = new HashSet<Unit>();

        // 이번 돌진에서 닿은 대상 중 막혀 기절시킨 대상(끌려가다 막혔든, 마지막에 밀리다 막혔든). 돌진 한 번에 한 번만 기절시킨다.
        private readonly HashSet<Unit> pushBlocked = new HashSet<Unit>();

        // 끌고 가는 적과, 같은 순서로 닿은 순간 정한 옆 위치(배율을 곱한 값)와 붙잡은 효과, 붙잡은 때(chargeElapsed).
        private readonly List<Unit> carried = new List<Unit>();
        private readonly List<float> carriedSides = new List<float>();
        private readonly List<UnitEffect> carriedHolds = new List<UnitEffect>();
        private readonly List<float> carriedSince = new List<float>();

        // 이번 돌진이 시작된 뒤 흐른 시간, 초(상자에 닿아 멈춘 시간 포함). 돌진이 끝나면 멈춘다. 그리고 이번 돌진이 민 대상의 세기.
        private float chargeElapsed;
        private readonly Dictionary<Unit, float> pushScales = new Dictionary<Unit, float>();
        private readonly List<float> layoutRadii = new List<float>();
        private readonly List<float> layoutForwards = new List<float>();
        private readonly List<Unit> chargeCandidates = new List<Unit>();
        private Vector3 nextChargeDirection = Vector3.UnitZ;
        private bool frenzyBlockedGauge;

        // 돌진 이동의 셈(상자에 닿아 멈추는 것 포함). 다른 PC가 옮기는 돌진(ChargeMovedRemotely)이면 Step은 늘 0이다.
        private readonly ChargeMotion motion = new ChargeMotion();

        // 다른 PC가 옮기는 엠버의, 마지막으로 닿음을 살핀 자리. 위치가 몰려 와 건너뛴 길까지 살핀다.
        private Vector3 lastChargePosition;
        private bool chargeMovedRemotely;

        // 방울 호령 시전이 시작된 뒤 흐른 시간, 초. 시전 시간에 닿으면 건다.
        private float hornCallCastElapsed;
        private bool hornCallHandedOver;

        /// <param name="heroes">방울 호령 대상 후보(판의 플레이어 캐릭터들). 쓸 때마다 부른다. 엠버는 없어도 늘 후보다.</param>
        public EmberKit(UnitRegistry registry, Unit unit, AttackDefinition weapon, EmberKitDefinition definition,
            Func<IEnumerable<Hero>> heroes)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            this.heroes = heroes ?? throw new ArgumentNullException(nameof(heroes));

            var gauge = new UltimateGauge(registry, unit, definition.UltimateMax);
            this.registry = registry;
            charge = new Ability(definition.Charge);
            Breaker = new ChargeBreaker(() => IsCharging || motion.Moved, PauseAtCrate);
            hornCall = new Ability(definition.HornCall);
            frenzy = new Ability(definition.Frenzy);
            var abilities = new AbilitySet(unit, gauge, charge, hornCall, frenzy, definition.SharedGap);
            Hero = new Hero(unit, new Attack(unit, weapon), gauge, abilities);

            charge.Started += _ => StartCharge();

            // 쓰러지거나 빠지는 즉시 돌진을 끝낸다. Tick을 기다리지 않으므로 그 프레임의 이동부터 돌진이 멈춘다.
            // 끌고 가던 적은 밀지 않고 그 자리에 놓는다.
            // 호령 시전도 버린다(효과를 걸지 않는다).
            unit.Downed += _ => StopByEmberLoss();
            unit.Removed += _ => StopByEmberLoss();

            // 호령과 폭주의 효과는 대상 유닛의 효과로 걸어, 쓰러지거나 빠지면 Unit이 끝낸다.
            // 호령은 쓰면 시전만 시작하고, 효과는 시전 시간이 지난 Tick에 건다. 효과의 끝은 Tick이 센다(스킬의 Ended가 아니다).
            hornCall.Started += _ => BeginHornCall();
            frenzy.Started += _ => StartFrenzy();
            frenzy.Ended += _ => frenzyEffect?.End();
        }

        /// <summary>
        /// 수치를 바꿔 끼운다(플레이 중 수치 조정, #158). 진행 상태(유닛, 게이지 값, 재사용 대기, 켜져 있는 효과, 끌고 가는 적)는
        /// 그대로 둔다. 언제부터 새 값인가:
        /// 재사용 대기·지속 시간·공용 간격·게이지 최대치는 Ability.SetDefinition, AbilitySet.SetSharedGap, UltimateGauge.SetMax의 규칙.
        /// 켜져 있는 폭주·호령의 배율과 폭주의 게이지 막음은 켤 때의 값으로 끝까지 가고 다음에 쓸 때부터 새 값.
        /// 그 밖의 값(돌진 속도, 판정 반경, 피해, 상자 멈춤, 밀어내기, 끌고 가기 등)은 읽을 때마다 Definition에서 읽으므로
        /// 다음 Tick부터 새 값이다(진행 중인 돌진에도 남은 부분에 반영된다).
        /// </summary>
        public void SetDefinition(EmberKitDefinition definition)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            charge.SetDefinition(definition.Charge);
            hornCall.SetDefinition(definition.HornCall);
            frenzy.SetDefinition(definition.Frenzy);
            Hero.Abilities.SetSharedGap(definition.SharedGap);
            Hero.Gauge.SetMax(definition.UltimateMax);
        }

        /// <summary>
        /// 뿔 들이받기를 쓴다. 방향의 Y는 버리고 길이 1로 맞춰 돌진 동안 고정한다.
        /// 수평 길이가 0이거나 숫자가 아닌 방향이면 쓰지 않고 false(재사용 대기도 쓰지 않는다).
        /// 일어설 수 없는 자리(CanStand가 false, #98)에서도 쓰지 않고 false다(재사용 대기·공용 간격·방향 모두 그대로).
        /// 나머지 조건(생존, 재사용 대기, 공용 간격)은 Hero.Abilities.TryUse(Skill1)이 정한다.
        /// TryUse(Skill1)을 직접 부르면 마지막으로 넘긴 방향(처음이면 +Z)으로 돌진한다.
        /// </summary>
        public bool TryCharge(Vector3 direction)
        {
            if (!TryFlatten(direction, out var flat))
            {
                return false;
            }

            if (CanStand != null && !CanStand())
            {
                return false;
            }

            var previous = nextChargeDirection;
            nextChargeDirection = flat;
            if (Hero.Abilities.TryUse(AbilitySlot.Skill1))
            {
                return true;
            }

            nextChargeDirection = previous;
            return false;
        }

        /// <summary>돌진 방향: Y를 버리고 길이 1로 맞춘다. 수평 길이가 0이거나 숫자가 아니면 false.</summary>
        public static bool TryFlatten(Vector3 direction, out Vector3 flat)
        {
            flat = new Vector3(direction.X, 0f, direction.Z);
            var length = flat.Length();
            if (!(length > 0f) || float.IsInfinity(length))
            {
                return false;
            }

            flat /= length;
            return true;
        }

        /// <summary>
        /// 시간을 흘린다. 돌진 중이면 지금 위치에서 판정한 뒤 Hero.Abilities.Tick으로 재사용 대기와 지속을 진행한다.
        /// 0 이하나 NaN은 무시한다. 엠버의 시간은 여기로만 흐른다.
        /// </summary>
        public void Tick(float deltaTime)
        {
            motion.Clear();
            if (!(deltaTime > 0f))
            {
                return;
            }

            // 다시 이 Kit을 흘리면 맡겼던 호령의 시간도 여기서만 센다.
            TakeBackHornCall();

            // 바깥 계층이 지난 프레임에 FinishCarry를 부르지 않았어도 끝난 돌진의 적을 놓는다.
            FinishCarry();

            if (IsCharging)
            {
                var unit = Hero.Unit;
                if (unit.State != UnitLifeState.Alive || unit.IsRemoved)
                {
                    // Downed 이벤트 없이 상태가 바뀐 경우까지 막는 안전장치.
                    StopByEmberLoss();
                }
                else if (unit.IsStunned)
                {
                    // 기절하면(가짜 산타의 썰매, #356) 돌진을 멈추고 끌고 가던 적을 밀지 않고 놓는다.
                    charge.Cancel();
                    EndCarry(false);
                }
                else if (IsChargeBegun)
                {
                    DetectChargeHits();

                    // 판정 중에 엠버가 쓰러져 취소됐으면 이동하지 않는다. 지속이 이 Tick에 끝나도 남은 시간만큼은 움직인다.
                    // 상자에 닿아 멈추는 중이면 그 시간은 흐르기만 하고 움직이지 않는다.
                    if (IsCharging)
                    {
                        var moveTime = Math.Min(deltaTime, ChargeTimeLeft);
                        chargeElapsed += moveTime;
                        motion.Advance(ChargeDirection, chargeMovedRemotely ? 0f : Definition.ChargeSpeed, moveTime);
                    }
                }
            }

            TickHornCall(deltaTime);
            Hero.Abilities.Tick(deltaTime);
        }

        // 걸려 있는 호령 효과의 남은 시간을 줄여 끝나면 되돌리고, 시전 중이면 시전 시간이 지났을 때 건다.
        // 이 Tick에 건 효과는 이 Tick에 줄지 않는다(건 순간부터 지속 시간 전체).
        private void TickHornCall(float deltaTime)
        {
            if (IsHornCallActive)
            {
                HornCallRemaining = Math.Max(0f, HornCallRemaining - deltaTime);
                if (HornCallRemaining <= 0f)
                {
                    EndHornCall();
                }
            }

            if (IsHornCallCasting)
            {
                hornCallCastElapsed += deltaTime;
                if (hornCallCastElapsed >= Definition.HornCallWindUp)
                {
                    FinishHornCallCast();
                }
            }
        }

        // 호령을 썼다. 시전을 시작하고, 시전 시간이 0이면 바로 건다.
        private void BeginHornCall()
        {
            IsHornCallCasting = true;
            hornCallCastElapsed = 0f;
            if (!(Definition.HornCallWindUp > 0f))
            {
                FinishHornCallCast();
            }
        }

        // 시전 시간이 지났다. 엠버가 살아 있으면 효과를 건다.
        private void FinishHornCallCast()
        {
            var unit = Hero.Unit;
            if (unit.State != UnitLifeState.Alive || unit.IsRemoved)
            {
                // Downed 이벤트 없이 상태가 바뀐 경우까지 막는 안전장치.
                IsHornCallCasting = false;
                return;
            }

            ApplyHornCall();
        }

        // 시전을 마치고 효과를 건다. 앞 효과가 아직 걸려 있으면(재사용 대기를 0으로 둔 시험 등) 먼저 되돌린다.
        // 지속 시간이 0이면 걸자마자 되돌린다.
        private void ApplyHornCall()
        {
            IsHornCallCasting = false;
            if (IsHornCallActive)
            {
                EndHornCall();
            }

            StartHornCall();
            HornCallApplyCount++;
            IsHornCallActive = true;
            HornCallRemaining = hornCall.Definition.Duration;
            if (!(HornCallRemaining > 0f))
            {
                EndHornCall();
            }
        }

        /// <summary>
        /// 바깥 계층이 이번 돌진 이동 앞에서 찾은 벽면의 법선을 넘긴다. 돌진 중이고 벽에 정면으로 막혔으면(ChargeWallRule,
        /// Definition.ChargeWallStopAngle) 돌진을 바로 끝내고 true. 아니면 아무 일도 하지 않고 false.
        /// 이번 Tick의 ChargeStep은 그대로 둔다(벽 앞에서 막히는 것은 이동의 충돌이 한다). 다음 Tick부터 움직이지 않는다.
        /// 적·아군 유닛, 파괴 가능한 물체, 올라설 수 있는 턱은 넘기지 않는다(바깥 계층이 뺀다).
        /// 재사용 대기는 돌진이 끝난 그 순간부터 센다.
        /// </summary>
        public bool TryStopAtWall(Vector3 surfaceNormal)
        {
            if (!IsCharging
                || !ChargeWallRule.IsBlockedHeadOn(ChargeDirection, surfaceNormal, Definition.ChargeWallStopAngle))
            {
                return false;
            }

            DetectLastChargeHits();
            charge.Cancel();
            return true;
        }

        /// <summary>엠버를 옮기는 PC가 돌진 이동을 start에서 시작했다. 적과 닿는 판정과 돌진 시간이 여기서 시작한다.</summary>
        public void BeginRemoteCharge(Vector3 start)
        {
            if (!chargeMovedRemotely || !IsCharging || IsChargeBegun)
            {
                return;
            }

            IsChargeBegun = true;
            ChargeStart = start;
            lastChargePosition = start;
            charge.SetActiveRemaining(Definition.Charge.Duration + RemoteChargeSlack);
        }

        /// <summary>엠버를 옮기는 PC가 돌진 이동을 마쳤다. 돌진을 끝낸다(끌고 가던 적은 FinishCarry가 민다).</summary>
        public void EndRemoteCharge()
        {
            if (chargeMovedRemotely && IsCharging)
            {
                DetectLastChargeHits();
                charge.Cancel();
            }
        }

        // 이번 돌진 이동의 남은 시간, 초. 다른 PC가 옮기는 돌진의 스킬 지속에는 기다리는 시간이 더해져 있어 따로 센다.
        private float ChargeTimeLeft => !IsCharging ? 0f
            : chargeMovedRemotely ? Math.Max(0f, Definition.Charge.Duration - chargeElapsed)
            : charge.ActiveRemaining;

        /// <summary>다른 PC에 보낼 지금 상태를 꺼낸다(#195). unitSerial은 이 엠버의 유닛 번호(PlayerSnapshot.UnitSerial), settledRequest는 처리한 요청의 번호다.</summary>
        public EmberKitSnapshot CaptureSnapshot(int unitSerial, int settledRequest = 0)
        {
            var attack = Hero.Attack;
            return new EmberKitSnapshot(unitSerial,
                new AbilitySnapshot(charge.IsActive, ChargeTimeLeft, charge.CooldownRemaining),
                Capture(hornCall), Capture(frenzy), Hero.Abilities.SharedGapRemaining, ChargeCount, IsChargeBegun,
                ChargeDirection, IsHornCallCasting, IsHornCallActive, IsHornCallActive && hornCallTargets.Contains(Hero),
                HornCallApplyCount, Hero.MoveSpeedMultiplier, attack.ReloadSpeedMultiplier, attack.FireRateMultiplier,
                attack.DamageMultiplier, attack.AmmoFreeCount > 0, settledRequest);
        }

        private static AbilitySnapshot Capture(Ability ability)
        {
            return new AbilitySnapshot(ability.IsActive, ability.ActiveRemaining, ability.CooldownRemaining);
        }

        /// <summary>
        /// 바깥 계층이, 끌고 가던 적이 아직 닿지 않은 살아 있는 유닛과 몸이 닿았다고 알린다. 돌진 중이고, 그 유닛이 엠버의 적이며
        /// 살아 있고(제거 안 됨) 이번 돌진에서 아직 닿지 않았고 돌진 시작점보다 뒤가 아니면, 엠버에 닿은 것과 똑같이 피해를 주고
        /// 끌고 간다(Carried 끝에 넣는다). 그러면 true. 아니면 아무 일도 하지 않고 false.
        /// 옆 위치는 그 순간 엠버와의 옆 간격으로 정하므로, 앞의 적과 겹치는 자리는 GetCarryLayout이 그 앞으로 민다.
        /// </summary>
        public bool TryCarry(Unit target)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            return IsCharging && Touch(target);
        }

        /// <summary>
        /// 끌고 가는 적(Carried와 같은 순서)이 있어야 할 자리를 offsets에 채운다(먼저 비운다). X는 엠버 중심에서 오른쪽으로의 옆 위치,
        /// Y는 돌진 방향으로의 앞 위치, m(ChargeHitRadius 등과 같은 수평 거리). 규칙은 ChargeCarryRule, 몸 반지름은 BodyRadius.
        /// </summary>
        public void GetCarryLayout(List<Vector2> offsets)
        {
            if (offsets == null)
            {
                throw new ArgumentNullException(nameof(offsets));
            }

            offsets.Clear();
            layoutRadii.Clear();
            foreach (var target in carried)
            {
                layoutRadii.Add(RadiusOf(target));
            }

            ChargeCarryRule.Layout(RadiusOf(Hero.Unit), carriedSides, layoutRadii, layoutForwards);
            for (var i = 0; i < carried.Count; i++)
            {
                offsets.Add(new Vector2(carriedSides[i], layoutForwards[i]));
            }

            layoutRadii.Clear();
            layoutForwards.Clear();
        }

        /// <summary>
        /// 바깥 계층이, 끌고 가던 적이 벽이나 상자에 막혔다고 알린다. 막은 것이 상자(파괴 가능한 물체)면 obstacle로 넘기고, 벽이면 null.
        /// 유닛에 막힌 것은 넘기지 않는다(닿지 않은 적이면 TryCarry). 끌고 가는 적이 아니면 아무 일도 하지 않고 false.
        /// <para>
        /// 상자(#127): 상자를 부수고(이미 부서졌으면 그대로), 그 적은 TryPushBlocked와 같이 추가 피해와 기절을 받되(돌진 한 번에 한 번)
        /// 계속 끌려간다. 돌진은 끝나지 않고 다음 Tick부터 ChargeCrateHitPause 동안 멈췄다가 이어진다(이번 Tick의 ChargeStep은 그대로).
        /// 길에 있든 옆에 있든 같고, 다른 끌려가던 적에게는 아무 일도 없다. 그러면 true.
        /// 바깥 계층은 그 적을 옮기기 전에 불러도 된다(부서진 상자는 더 막지 않는다).
        /// </para>
        /// 벽: 그 적이 엠버의 길에 있으면(지금 Position이 이번 이동을 마친 엠버 중심(Hero.Unit.Position + ChargeStep)보다 돌진 방향으로 앞이고
        /// 옆 위치가 ChargeCarryRule.IsInPath) 길에 있는 끌려가던 적 모두가 막힌 것이 되고 돌진이 멈춘다.
        /// 바깥 계층은 막힌 적의 Position을 지금 자리로 맞춘 뒤 부른다.
        /// 길 밖이면 그 적만 막힌 것이 되고 돌진은 계속된다. 막힌 적은 놓아(그 자리에 남는다) 끝에 밀지 않고,
        /// 각각 TryPushBlocked와 같이 추가 피해와 기절을 받는다. 그러면 true.
        /// </summary>
        public bool TryCarryBlocked(Unit target, Destructible obstacle)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            var index = carried.IndexOf(target);
            if (index < 0)
            {
                return false;
            }

            if (obstacle != null)
            {
                if (!chargeMovedRemotely)
                {
                    motion.PauseNext(Definition.ChargeCrateHitPause);
                }

                TryPushBlocked(target, obstacle);
                return true;
            }

            var blocked = new List<Unit>();
            var inPath = IsInPath(index);
            if (inPath)
            {
                for (var i = 0; i < carried.Count; i++)
                {
                    if (IsInPath(i))
                    {
                        blocked.Add(carried[i]);
                    }
                }
            }
            else
            {
                blocked.Add(target);
            }

            // 먼저 놓고, 길이 막혔으면 돌진을 끝낸 뒤 피해를 준다(피해를 듣는 쪽은 끝난 상태를 본다).
            foreach (var unit in blocked)
            {
                carriedHolds[carried.IndexOf(unit)].End();
            }

            if (inPath)
            {
                charge.Cancel();
            }

            foreach (var unit in blocked)
            {
                TryPushBlocked(unit, null);
            }

            return true;
        }

        /// <summary>
        /// 돌진이 끝났으면 끌고 가던 적을 놓고, 엠버가 살아 있으면(쓰러지거나 빠져 끝난 게 아니면) 남은 적마다 ChargePushed를 올린다.
        /// 돌진 중이거나 끌고 가는 적이 없으면 아무 일도 하지 않는다. 바깥 계층은 돌진이 끝난 프레임의 마지막 끌고 가기를 마친 뒤 부른다.
        /// 부르지 않아도 다음 Tick이 처음에 부른다.
        /// </summary>
        public void FinishCarry()
        {
            if (IsCharging)
            {
                return;
            }

            var ember = Hero.Unit;
            // 기절한 엠버는 밀지 않는다. 기절한 프레임에 돌진의 끝을 먼저 알려 올 수 있다(#356).
            EndCarry(ember.State == UnitLifeState.Alive && !ember.IsRemoved && !ember.IsStunned);
        }

        /// <summary>
        /// 끌고 가던 적을 밀지 않고 모두 놓는다(그 자리에 남는다). 돌진은 건드리지 않는다.
        /// 바깥 계층의 연결이 풀려 더 옮길 수 없을 때(Unbind, 꺼짐) 붙잡힘이 남지 않게 부른다.
        /// </summary>
        public void ReleaseCarry()
        {
            EndCarry(false);
        }

        /// <summary>
        /// 바깥 계층이, 돌진이 끝나 민 대상(ChargePushed)이 밀리던 중 벽이나 상자에 막혔다고 알린다.
        /// 막은 것이 상자(파괴 가능한 물체)면 obstacle로 넘기고, 벽이면 null. 유닛(적, 아군, 엠버)에 막힌 것은 넘기지 않는다.
        /// 대상이 살아 있고 이번 돌진에서 닿은 대상이면 상자를 부순다(체력과 상관없이, 이미 막힌 적이 있는 대상이어도).
        /// 거기에 더해 아직 막힌 적이 없으면: 추가 피해(PushBlockedDamage, 스킬 피해, 무적이면 무시)를 준 뒤 아직 살아 있으면
        /// PushBlockedStunDuration초 기절시키고 true. 아니면 false(살아 있지 않거나 닿은 대상이 아니면 아무 일도 하지 않는다).
        /// 그래서 한 대상은 한 번의 돌진에서 한 번만 추가 피해와 기절을 받지만(끌려가다 막힌 것 포함), 막은 상자는 늘 부서진다.
        /// 엠버가 그사이 쓰러졌어도 적용한다(밀어내기는 이미 시작됐다).
        /// </summary>
        public bool TryPushBlocked(Unit target, Destructible obstacle)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (target.State != UnitLifeState.Alive || target.IsRemoved || !chargePushed.Contains(target))
            {
                return false;
            }

            // 상자는 늘 부순다. 추가 피해와 기절만 돌진 한 번에 한 번이다.
            obstacle?.Break();
            if (!pushBlocked.Add(target))
            {
                return false;
            }

            if (Definition.PushBlockedDamage > 0)
            {
                target.TakeDamage(new DamageInfo(Definition.PushBlockedDamage, DamageKind.Skill, Hero.Unit, ChargeDirection));
            }

            target.Stun(Definition.PushBlockedStunDuration);
            return true;
        }

        /// <summary>
        /// 이번(마지막) 돌진이 끝에 민 대상의 세기, 0~1(#159). ChargePushed를 올리기 직전에 정해지고 다음 돌진이 시작될 때까지 남는다.
        /// ChargePushRule.Scale(끌려간 시간, Charge.Duration, PushMinScale): 끌려간 시간은 그 대상이 이번 돌진에 붙잡힌 순간부터
        /// 돌진이 끝날 때까지 흐른 돌진 시간이다(상자에 닿아 멈춘 시간 포함). 돌진이 벽에 막혀 일찍 끝나도 Charge.Duration으로 나눈다.
        /// 막바지에 닿은 대상은 1, 처음부터 끝까지 끌려온 대상은 PushMinScale. 이번 돌진이 밀지 않은 대상이면 1.
        /// ChargePushed의 변위에는 이미 곱해져 있고, 듣는 쪽은 이 값으로 뜨는 높이와 시간을 줄인다.
        /// </summary>
        public float PushScaleOf(Unit target)
        {
            return target != null && pushScales.TryGetValue(target, out var scale) ? scale : 1f;
        }

        // 상자를 부쉈다. 다른 PC가 옮기는 돌진이면 멈춤도 그 PC가 셈한다(여기서는 이동이 없어 셈할 것이 없다).
        private void PauseAtCrate(float distance)
        {
            if (!chargeMovedRemotely)
            {
                motion.PauseAt(distance, Definition.ChargeCrateHitPause);
            }
        }

        private void StartCharge()
        {
            // 앞 돌진의 적이 아직 남아 있으면(FinishCarry 없이 바로 다시 쓴 경우) 앞 돌진의 기준으로 마저 민다.
            EndCarry(true);
            ChargeDirection = nextChargeDirection;
            ChargeStart = Hero.Unit.Position;
            ChargeCount++;
            IsChargeBegun = !chargeMovedRemotely;
            motion.Begin();
            chargeElapsed = 0f;
            pushScales.Clear();
            chargePushed.Clear();
            pushBlocked.Clear();
            if (chargeMovedRemotely)
            {
                charge.SetActiveRemaining(Definition.Charge.Duration + RemoteChargeSlack);
            }
        }

        // 엠버가 쓰러지거나 빠졌다. 돌진을 끝내고 끌고 가던 적은 밀지 않고 놓는다. 호령 시전은 버린다.
        private void StopByEmberLoss()
        {
            charge.Cancel();
            EndCarry(false);
            IsHornCallCasting = false;
        }

        private void DetectChargeHits()
        {
            var ember = Hero.Unit;
            foreach (var team in Teams)
            {
                if (team == ember.Team)
                {
                    continue;
                }

                // 판정 대상은 CanBeDamaged가 아니라 살아 있는(Alive, 제거 안 됨) 유닛이다.
                // 끌고 가기는 피해가 아니므로 부활 직후 무적인 적도 끌려간다. 피해는 TakeDamage가 무적이면 무시한다.
                registry.GetUnits(team, UnitLifeState.Alive, chargeCandidates);
                foreach (var target in chargeCandidates)
                {
                    if (!(Vector3.Distance(target.Position, NearestOnPath(target.Position)) <= Definition.ChargeHitRadius))
                    {
                        continue;
                    }

                    Touch(target);

                    // 피해를 듣는 쪽이 엠버를 쓰러뜨렸다면 돌진은 이미 끝났다.
                    if (!IsCharging)
                    {
                        chargeCandidates.Clear();
                        return;
                    }
                }
            }

            lastChargePosition = ember.Position;
            chargeCandidates.Clear();
        }

        // 닿음을 재는 엠버의 자리. 다른 PC가 옮기는 엠버의 위치는 몰려 올 수 있어, 지난번에 살핀 자리부터 지금까지의 길에서 가장 가까운 점을 쓴다.
        private Vector3 NearestOnPath(Vector3 point)
        {
            var end = Hero.Unit.Position;
            var path = end - lastChargePosition;
            if (!chargeMovedRemotely || !(path.LengthSquared() > 0f))
            {
                return end;
            }

            var t = Vector3.Dot(point - lastChargePosition, path) / path.LengthSquared();
            return lastChargePosition + path * Math.Clamp(t, 0f, 1f);
        }

        /// <summary>
        /// 다른 PC가 옮기는 돌진에서, 마지막으로 살핀 뒤 온 길에 닿은 적을 지금 살핀다. 돌진이 끝나거나 상자를 부수기 직전에 쓴다.
        /// 그런 돌진이 아니면 아무 일도 하지 않는다.
        /// </summary>
        public void DetectLastChargeHits()
        {
            if (chargeMovedRemotely && IsCharging && IsChargeBegun)
            {
                DetectChargeHits();
            }
        }

        // 적 하나가 닿는다. 닿을 수 있으면 피해를 주고, 그 뒤에도 돌진 중이고 대상이 살아 있으면 끌고 간다. 닿았으면 true.
        private bool Touch(Unit target)
        {
            var ember = Hero.Unit;
            if (target.Team == ember.Team || target.State != UnitLifeState.Alive || target.IsRemoved
                || chargePushed.Contains(target)
                || Vector3.Dot(target.Position - ChargeStart, ChargeDirection) < 0f)
            {
                return false;
            }

            chargePushed.Add(target);

            // 옆 위치는 닿은 순간 엠버와의 옆 간격에 배율을 곱해 정해 둔다. 오른쪽은 돌진 방향의 수평 오른쪽(+Z로 가면 +X).
            var right = new Vector3(ChargeDirection.Z, 0f, -ChargeDirection.X);
            var side = Vector3.Dot(target.Position - ember.Position, right) * Definition.CarrySideFactor;
            if (Definition.ChargeDamage > 0)
            {
                target.TakeDamage(new DamageInfo(Definition.ChargeDamage, DamageKind.Skill, ember, ChargeDirection));
            }

            // 복제 유닛은 피해가 걸리지 않는다. 이 피해로 쓰러질 대상이면 서버에서는 여기 쓰러져 남으므로 끌고 가지 않는다(#195).
            if (target.IsReplica && target.CanBeDamaged && target.CurrentHealth <= Definition.ChargeDamage)
            {
                return true;
            }

            // 밀리지 않는 대상(Definition.ImmuneToPush, 보스)은 피해만 받고 끌려가지 않는다. 끌고 가지 않으므로 끝에 밀리지도 않는다.
            if (IsCharging && target.State == UnitLifeState.Alive && !target.IsRemoved
                && !target.Definition.ImmuneToPush)
            {
                carried.Add(target);
                carriedSides.Add(side);
                carriedSince.Add(chargeElapsed);
                carriedHolds.Add(target.Hold(() => ForgetCarried(target)));
            }

            return true;
        }

        // 붙잡은 효과가 끝났다(놓음, 쓰러짐, 빠짐). 끌고 가는 목록에서 뺀다.
        private void ForgetCarried(Unit target)
        {
            var index = carried.IndexOf(target);
            if (index < 0)
            {
                return;
            }

            carried.RemoveAt(index);
            carriedSides.RemoveAt(index);
            carriedSince.RemoveAt(index);
            carriedHolds.RemoveAt(index);
        }

        /// <summary>
        /// 끌고 가던 적 하나를 밀지 않고 놓는다. 이번 돌진에는 다시 닿지 않는다. 서버가 끌지 않은 것을 안 PC의 미리 보기(#195)가 쓴다.
        /// 끌고 가는 적이 아니면 아무 일도 하지 않는다.
        /// </summary>
        public void ReleaseCarried(Unit target)
        {
            var index = carried.IndexOf(target);
            if (index >= 0)
            {
                carriedHolds[index].End();
            }
        }

        // 끌고 가던 적을 모두 놓고, push면 살아 있는 적마다 ChargePushed를 올린다(놓은 뒤에 올린다).
        private void EndCarry(bool push)
        {
            if (carried.Count == 0)
            {
                return;
            }

            var released = carried.ToArray();
            var since = carriedSince.ToArray();
            while (carriedHolds.Count > 0)
            {
                carriedHolds[carriedHolds.Count - 1].End();
            }

            if (!push)
            {
                return;
            }

            for (var i = 0; i < released.Length; i++)
            {
                var target = released[i];
                if (target.State != UnitLifeState.Alive || target.IsRemoved)
                {
                    continue;
                }

                // 밀 방향: 돌진 방향을 주로 하고, 돌진 시작점에서 뻗은 중심선에서 치우친 만큼 옆으로 기운다.
                // 세기: 오래 끌려온 적일수록 약하다(#159).
                var direction = ChargePushRule.Direction(ChargeStart, ChargeDirection, target.Position,
                    Definition.ChargeHitRadius, Definition.PushMaxAngle);
                var scale = ChargePushRule.Scale(chargeElapsed - since[i], Definition.Charge.Duration,
                    Definition.PushMinScale);
                pushScales[target] = scale;
                ChargePushed?.Invoke(target, direction * (Definition.PushDistance * scale));
            }
        }

        // 길에 있는지는 정한 자리(옆 간격 × 배율)가 아니라 지금 실제로 있는 자리로 본다. 막힌 적은 그 자리에 남으므로,
        // 엠버가 곧게 나아가며 실제로 그 몸에 걸리는지가 기준이다(엠버는 Hero.Unit.Position, 적은 Position).
        // 엠버 바로 앞(진로와 겹치는) 적만 길에 있다: 옆 위치가 길 폭 안이고, 돌진 방향으로 엠버 중심보다 앞이어야 한다.
        // 앞인지는 이번 프레임 이동을 마친 엠버(Position + ChargeStep) 기준이다. 낮은 프레임(20fps면 한 프레임 1m)에서
        // 이번 이동으로 엠버가 옆이나 앞을 지나칠 적은 길에 있지 않다. 정면 적은 늘 그 자리보다 앞에 놓인다(GetCarryLayout).
        private bool IsInPath(int index)
        {
            var target = carried[index];
            var ember = Hero.Unit;
            var offset = target.Position - (ember.Position + ChargeStep);
            var right = new Vector3(ChargeDirection.Z, 0f, -ChargeDirection.X);
            return Vector3.Dot(offset, ChargeDirection) > 0f
                   && ChargeCarryRule.IsInPath(Vector3.Dot(offset, right), RadiusOf(ember), RadiusOf(target));
        }

        private float RadiusOf(Unit unit)
        {
            var radius = BodyRadius?.Invoke(unit) ?? 0f;
            return radius > 0f && !float.IsInfinity(radius) ? radius : 0f;
        }

        private void StartFrenzy()
        {
            var attack = Hero.Attack;
            frenzyDamageApplied = Definition.FrenzyDamageMultiplier;
            frenzyFireRateApplied = Definition.FrenzyFireRateMultiplier;
            attack.DamageMultiplier *= frenzyDamageApplied;
            attack.FireRateMultiplier *= frenzyFireRateApplied;

            // 탄이 0이거나 재장전 중에 켜져도 재장전을 끊거나 채우지 않는다. 탄이 0이면 바로 쏠 수 있고,
            // 재장전 중이면 재장전이 끝난 뒤부터 쏜다.
            attack.AmmoFreeCount++;
            if (!Definition.FrenzyChargesGauge)
            {
                Hero.Gauge.ChargeBlocked = true;
                frenzyBlockedGauge = true;
            }

            frenzyEffect = Hero.Unit.AddEffect(EndFrenzy);
        }

        // 폭주 효과를 되돌린다. 지속이 끝나 Ended에서 불리거나, 엠버가 쓰러지거나 빠져 Unit이 효과를 끝낼 때 한 번만 불린다.
        // 쓰러져 끝난 경우 궁극기도 끝낸다(Ended). 재사용 대기는 그 순간부터 세고 게이지는 건드리지 않는다.
        private void EndFrenzy()
        {
            frenzyEffect = null;
            var attack = Hero.Attack;
            attack.DamageMultiplier /= frenzyDamageApplied;
            attack.FireRateMultiplier /= frenzyFireRateApplied;
            attack.AmmoFreeCount--;
            if (frenzyBlockedGauge)
            {
                Hero.Gauge.ChargeBlocked = false;
                frenzyBlockedGauge = false;
            }

            frenzy.Cancel();
        }

        private void StartHornCall()
        {
            hornCallTargets.Clear();
            hornCallEffects.Clear();
            AddHornCallTarget(Hero);
            foreach (var hero in heroes())
            {
                AddHornCallTarget(hero);
            }

            hornCallMoveSpeedApplied = Definition.HornCallMoveSpeedMultiplier;
            hornCallReloadSpeedApplied = Definition.HornCallReloadSpeedMultiplier;
            foreach (var target in hornCallTargets)
            {
                target.MoveSpeedMultiplier *= hornCallMoveSpeedApplied;
                target.Attack.ReloadSpeedMultiplier *= hornCallReloadSpeedApplied;
                hornCallEffects.Add(target.Unit.AddEffect(() => EndHornCallOn(target)));
            }
        }

        /// <summary>
        /// 더 Tick하지 않을 Kit을 놓을 때(플레이어가 판에서 빠짐, 오브젝트 파괴) 바깥 계층이 부른다. 걸려 있는 방울 호령의 남은 시간을
        /// 판의 시간(UnitRegistry.Tick)에 맡겨, 다른 사람에게 건 효과가 원래 지속 시간에 끝나게 한다. 시전 중이던 호령은 버린다.
        /// </summary>
        public void HandOverHornCall()
        {
            IsHornCallCasting = false;
            if (IsHornCallActive && !hornCallHandedOver)
            {
                hornCallHandedOver = true;
                registry.Ticked += TickHornCall;
            }
        }

        private void TakeBackHornCall()
        {
            if (hornCallHandedOver)
            {
                hornCallHandedOver = false;
                registry.Ticked -= TickHornCall;
            }
        }

        private void EndHornCall()
        {
            TakeBackHornCall();
            IsHornCallActive = false;
            HornCallRemaining = 0f;

            // 남은 대상(도중에 멀어진 대상 포함)을 켤 때 올린 만큼 되돌린다. 쓰러지거나 빠진 대상은 이미 되돌리고 뺐다.
            while (hornCallEffects.Count > 0)
            {
                hornCallEffects[hornCallEffects.Count - 1].End();
            }
        }

        // 대상 하나의 호령 효과를 되돌리고 대상에서 뺀다. 그 대상의 UnitEffect가 끝날 때 한 번만 불린다.
        // 목록에서 먼저 빼므로, 되돌리다 예외가 나도 EndHornCall의 반복은 끝난다.
        private void EndHornCallOn(Hero target)
        {
            var index = hornCallTargets.IndexOf(target);
            hornCallTargets.RemoveAt(index);
            hornCallEffects.RemoveAt(index);
            target.MoveSpeedMultiplier /= hornCallMoveSpeedApplied;
            target.Attack.ReloadSpeedMultiplier /= hornCallReloadSpeedApplied;
        }

        private void AddHornCallTarget(Hero hero)
        {
            if (hero == null || hornCallTargets.Contains(hero))
            {
                return;
            }

            var unit = hero.Unit;
            var center = Hero.Unit;
            if (unit.Team != center.Team || unit.State != UnitLifeState.Alive || unit.IsRemoved)
            {
                return;
            }

            if (Vector3.Distance(unit.Position, center.Position) <= Definition.HornCallRadius)
            {
                hornCallTargets.Add(hero);
            }
        }
    }
}
