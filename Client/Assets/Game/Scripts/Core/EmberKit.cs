using System;
using System.Collections.Generic;
using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 엠버의 전투 묶음(Hero)을 만들고 스킬 효과를 낸다.
    /// 스킬 1 뿔 들이받기: 지속 시간 동안 정한 방향으로 돌진하며, 닿은 적을 한 번씩 밀어낸다(TryCharge로 쓴다).
    /// 미는 방향은 돌진 방향을 주로 하고 돌진 경로의 중심선에서 치우친 만큼 옆으로 기운다(ChargePushRule).
    /// 밀리던 적이 벽이나 상자에 막히면 추가 피해를 주고 기절시키며, 막은 상자는 부순다(TryPushBlocked, 바깥 계층이 알려 준다).
    /// 살아 있는 적에 닿아도 멈추지 않는다. 닿은 파괴 가능한 물체는 돌진 공통 규칙(Breaker)으로 부수고 그 자리에서 멈춘다.
    /// 벽에 정면으로 막히면 돌진이 끝난다(TryStopAtWall, 임시 규칙). 물체나 벽이 닿았는지는 바깥 계층이 알려 준다(ICharge).
    /// 돌진 중에는 점프할 수 없다(CanJump).
    /// 스킬 2 방울 호령: 지속 시간 동안 반경 안 아군(엠버 포함)의 이동 속도와 재장전 속도를 올린다.
    /// 궁극기 붉은 코 폭주: 지속 시간 동안 엠버 무기의 피해와 연사를 올리고, 쏴도 탄창의 탄을 쓰지 않는다.
    /// 배율은 효과가 켜질 때 곱하고 꺼질 때 같은 값으로 나눈다. 탄을 쓰지 않는 효과(Attack.AmmoFreeCount)도 켜질 때 1 올리고 꺼질 때 1 내린다.
    /// 호령과 폭주가 대상에게 거는 효과는 대상 유닛의 효과(Unit.AddEffect)로 등록해 되돌린다. 대상이 쓰러지거나 빠지면 그 대상의 효과만
    /// 바로 끝나고(기획서: 쓰러지면 본인에게 걸린 효과는 모두 사라짐), 뒤에 지속 시간이 끝나도 다시 나누지 않는다.
    /// 폭주는 엠버 자신에게만 거는 효과라 효과가 끝나면 궁극기도 끝난다(Ended). 호령은 남은 대상이 있어도 지속 시간까지 켜져 있다.
    /// 시간은 EmberKit.Tick 한 곳으로만 흘린다(돌진 판정 후 Hero.Abilities.Tick을 부른다). Hero.Abilities.Tick을 따로 부르지 않는다.
    /// 실제 이동(돌진 이동, 밀려나는 이동)은 바깥 계층이 IsCharging, ChargeDirection, ChargePushed를 보고 한다.
    /// 기절의 시간은 대상 유닛의 것이라 UnitRegistry.Tick이 흘린다(Unit.Stun).
    /// </summary>
    public sealed class EmberKit : ICharge
    {
        public Hero Hero { get; }
        public EmberKitDefinition Definition { get; }

        /// <summary>
        /// 지금 방울 호령 효과를 받고 있는 대상. 켜질 때 정하고, 꺼질 때 남은 대상을 되돌린 뒤 비운다.
        /// 도중에 쓰러지거나 빠진 대상은 그때 되돌리고 뺀다.
        /// </summary>
        public IReadOnlyList<Hero> HornCallTargets => hornCallTargets;

        /// <summary>돌진 중인지. 돌진 Ability의 효과가 켜져 있는 동안이다.</summary>
        public bool IsCharging => charge.IsActive;

        /// <summary>지금(또는 마지막) 돌진 방향. 길이 1인 수평 벡터이고, 돌진을 시작할 때 고정된다.</summary>
        public Vector3 ChargeDirection { get; private set; } = Vector3.UnitZ;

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
        /// 상자·벽에 닿아 멈췄어도 그 프레임의 마지막 돌진 이동이 남아 있다) false. 바깥 계층이 이동에 반영한다.
        /// </summary>
        public bool CanJump => !IsCharging && !chargeMoved;

        /// <summary>
        /// 마지막 Tick 동안의 돌진 변위, m. Tick을 시작할 때 돌진 중이었으면 min(dt, 남은 지속) × ChargeSpeed × ChargeDirection이라
        /// 지속이 끝나는 Tick도 남은 만큼 들어가고, 프레임 길이와 상관없이 합이 ChargeSpeed × 지속 시간이 된다.
        /// 돌진 중이 아니었거나 그 Tick에 쓰러짐·제거로 취소됐으면 0. 바깥 계층은 Tick 직후 이 값만큼 옮긴다.
        /// 그 Tick 뒤 Breaker가 상자를 부수면 닿기까지의 거리로 줄어든다(엠버는 상자에 닿은 자리에서 멈춘다).
        /// </summary>
        public Vector3 ChargeStep { get; private set; }

        /// <summary>
        /// 뿔 들이받기가 닿은 파괴 가능한 물체를 부순다. 돌진 중이거나, 마지막 Tick에 돌진 이동이 있었으면(지속이 그 Tick에 끝나
        /// 남은 만큼 움직이는 마지막 이동 포함) 부술 수 있다. 바깥 계층은 ChargeStep만큼 옮기기 전에 앞을 살펴 TryBreak를 부른다.
        /// 부수면 돌진이 바로 끝나고(재사용 대기는 그 순간부터 센다) ChargeStep이 닿기까지의 거리로 줄어든다.
        /// 같은 Tick의 살핌에서 닿은 다른 물체도 부술 수 있고, ChargeStep은 그중 가장 가까운 거리로 줄어든다.
        /// </summary>
        public ChargeBreaker Breaker { get; }

        /// <summary>
        /// 돌진이 적을 밀어냈다. (대상, 밀어낼 수평 변위 m). 변위는 ChargePushRule.Direction(ChargeStart, ChargeDirection,
        /// 닿은 순간 대상의 위치, ChargeHitRadius, PushMaxAngle) × PushDistance다. 중심선 위의 대상은 돌진 방향 그대로,
        /// 판정 반경만큼 옆에 있던 대상은 그쪽 앞으로 PushMaxAngle만큼 기운 대각선으로 밀린다.
        /// 한 번의 돌진에 대상마다 한 번만 올린다.
        /// 실제로 옮기는 일(PushDuration 동안 나눠 밀기, 막힘 살피기)은 듣는 쪽이 하고, 막히면 TryPushBlocked로 알린다.
        /// </summary>
        public event Action<Unit, Vector3> ChargePushed;

        private static readonly Team[] Teams = (Team[])Enum.GetValues(typeof(Team));

        private readonly UnitRegistry registry;
        private readonly Func<IEnumerable<Hero>> heroes;
        private readonly List<Hero> hornCallTargets = new List<Hero>();

        // hornCallTargets와 같은 순서로, 각 대상에게 건 효과.
        private readonly List<UnitEffect> hornCallEffects = new List<UnitEffect>();
        private readonly Ability charge;
        private readonly Ability frenzy;
        private UnitEffect frenzyEffect;
        private readonly HashSet<Unit> chargePushed = new HashSet<Unit>();

        // 이번 돌진에서 민 대상 중 막혀 기절시킨 대상. 밀어내기 한 번에 한 번만 기절시킨다.
        private readonly HashSet<Unit> pushBlocked = new HashSet<Unit>();
        private readonly List<Unit> chargeCandidates = new List<Unit>();
        private Vector3 nextChargeDirection = Vector3.UnitZ;
        private bool frenzyBlockedGauge;

        // 마지막 Tick에 돌진 이동이 있었는지. 상자에 닿아 돌진이 끝나 ChargeStep이 0이 돼도 그 Tick의 살핌 동안은 부술 수 있게 한다.
        private bool chargeMoved;

        /// <param name="heroes">방울 호령 대상 후보(판의 플레이어 캐릭터들). 쓸 때마다 부른다. 엠버는 없어도 늘 후보다.</param>
        public EmberKit(UnitRegistry registry, Unit unit, AttackDefinition weapon, EmberKitDefinition definition,
            Func<IEnumerable<Hero>> heroes)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            this.heroes = heroes ?? throw new ArgumentNullException(nameof(heroes));

            var gauge = new UltimateGauge(registry, unit, definition.UltimateMax);
            this.registry = registry;
            charge = new Ability(definition.Charge);
            Breaker = new ChargeBreaker(() => IsCharging || chargeMoved, StopChargeAt);
            var hornCall = new Ability(definition.HornCall);
            frenzy = new Ability(definition.Frenzy);
            var abilities = new AbilitySet(unit, gauge, charge, hornCall, frenzy, definition.SharedGap);
            Hero = new Hero(unit, new Attack(unit, weapon), gauge, abilities);

            charge.Started += _ => StartCharge();

            // 쓰러지거나 빠지는 즉시 돌진을 끝낸다. Tick을 기다리지 않으므로 그 프레임의 이동부터 돌진이 멈춘다.
            unit.Downed += _ => charge.Cancel();
            unit.Removed += _ => charge.Cancel();

            // 호령과 폭주의 효과는 대상 유닛의 효과로 걸어, 쓰러지거나 빠지면 Unit이 끝낸다.
            hornCall.Started += _ => StartHornCall();
            hornCall.Ended += _ => EndHornCall();
            frenzy.Started += _ => StartFrenzy();
            frenzy.Ended += _ => frenzyEffect?.End();
        }

        /// <summary>
        /// 뿔 들이받기를 쓴다. 방향의 Y는 버리고 길이 1로 맞춰 돌진 동안 고정한다.
        /// 수평 길이가 0이거나 숫자가 아닌 방향이면 쓰지 않고 false(재사용 대기도 쓰지 않는다).
        /// 나머지 조건(생존, 재사용 대기, 공용 간격)은 Hero.Abilities.TryUse(Skill1)이 정한다.
        /// TryUse(Skill1)을 직접 부르면 마지막으로 넘긴 방향(처음이면 +Z)으로 돌진한다.
        /// </summary>
        public bool TryCharge(Vector3 direction)
        {
            var flat = new Vector3(direction.X, 0f, direction.Z);
            var length = flat.Length();
            if (!(length > 0f) || float.IsInfinity(length))
            {
                return false;
            }

            var previous = nextChargeDirection;
            nextChargeDirection = flat / length;
            if (Hero.Abilities.TryUse(AbilitySlot.Skill1))
            {
                return true;
            }

            nextChargeDirection = previous;
            return false;
        }

        /// <summary>
        /// 시간을 흘린다. 돌진 중이면 지금 위치에서 판정한 뒤 Hero.Abilities.Tick으로 재사용 대기와 지속을 진행한다.
        /// 0 이하나 NaN은 무시한다. 엠버의 시간은 여기로만 흐른다.
        /// </summary>
        public void Tick(float deltaTime)
        {
            ChargeStep = Vector3.Zero;
            chargeMoved = false;
            if (!(deltaTime > 0f))
            {
                return;
            }

            if (IsCharging)
            {
                var unit = Hero.Unit;
                if (unit.State != UnitLifeState.Alive || unit.IsRemoved)
                {
                    // Downed 이벤트 없이 상태가 바뀐 경우까지 막는 안전장치.
                    charge.Cancel();
                }
                else
                {
                    DetectChargeHits();

                    // 판정 중에 엠버가 쓰러져 취소됐으면 이동하지 않는다. 지속이 이 Tick에 끝나도 남은 시간만큼은 움직인다.
                    if (IsCharging)
                    {
                        var moveTime = Math.Min(deltaTime, charge.ActiveRemaining);
                        ChargeStep = ChargeDirection * (Definition.ChargeSpeed * moveTime);
                        chargeMoved = true;
                    }
                }
            }

            Hero.Abilities.Tick(deltaTime);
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

            charge.Cancel();
            return true;
        }

        /// <summary>
        /// 바깥 계층이, 이번 돌진(지금 또는 마지막)에서 민 대상이 밀리던 중 벽이나 상자에 막혔다고 알린다.
        /// 막은 것이 상자(파괴 가능한 물체)면 obstacle로 넘기고, 벽이면 null. 유닛(적, 아군, 엠버)에 막힌 것은 넘기지 않는다.
        /// 대상이 살아 있고 이번 돌진에서 민 대상이며 아직 막힌 적이 없으면: 상자를 부수고(체력과 상관없이), 추가 피해
        /// (PushBlockedDamage, 스킬 피해, 무적이면 무시)를 준 뒤 아직 살아 있으면 PushBlockedStunDuration초 기절시키고 true.
        /// 아니면 아무 일도 하지 않고 false. 그래서 한 대상은 한 번의 밀어내기에서 한 번만 기절한다.
        /// 엠버가 그사이 쓰러졌어도 적용한다(밀어내기는 이미 시작됐다).
        /// </summary>
        public bool TryPushBlocked(Unit target, Destructible obstacle)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (target.State != UnitLifeState.Alive || target.IsRemoved || !chargePushed.Contains(target)
                || !pushBlocked.Add(target))
            {
                return false;
            }

            obstacle?.Break();
            if (Definition.PushBlockedDamage > 0)
            {
                target.TakeDamage(new DamageInfo(Definition.PushBlockedDamage, DamageKind.Skill, Hero.Unit));
            }

            target.Stun(Definition.PushBlockedStunDuration);
            return true;
        }

        // 상자에 닿아 멈춘다. 돌진을 끝내고 이번 Tick의 돌진 이동을 distance 이하로 줄인다(여러 번 불리면 가장 짧은 거리).
        private void StopChargeAt(float distance)
        {
            charge.Cancel();
            if (distance < ChargeStep.Length())
            {
                ChargeStep = ChargeDirection * distance;
            }
        }

        private void StartCharge()
        {
            ChargeDirection = nextChargeDirection;
            ChargeStart = Hero.Unit.Position;
            chargePushed.Clear();
            pushBlocked.Clear();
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
                // 밀어내기는 피해가 아니므로 부활 직후 무적인 적도 밀린다. 피해는 TakeDamage가 무적이면 무시한다.
                registry.GetUnits(team, UnitLifeState.Alive, chargeCandidates);
                foreach (var target in chargeCandidates)
                {
                    if (target.IsRemoved || chargePushed.Contains(target)
                        || !(Vector3.Distance(target.Position, ember.Position) <= Definition.ChargeHitRadius))
                    {
                        continue;
                    }

                    chargePushed.Add(target);
                    PushAndHit(target);

                    // 이벤트를 듣는 쪽이 엠버를 쓰러뜨렸다면 돌진은 이미 끝났다.
                    if (!IsCharging)
                    {
                        chargeCandidates.Clear();
                        return;
                    }
                }
            }

            chargeCandidates.Clear();
        }

        private void PushAndHit(Unit target)
        {
            // 밀 방향: 돌진 방향을 주로 하고, 돌진 시작점에서 뻗은 중심선에서 치우친 만큼 옆으로 기운다.
            var ember = Hero.Unit;
            var direction = ChargePushRule.Direction(ChargeStart, ChargeDirection, target.Position,
                Definition.ChargeHitRadius, Definition.PushMaxAngle);
            ChargePushed?.Invoke(target, direction * Definition.PushDistance);
            if (Definition.ChargeDamage > 0)
            {
                target.TakeDamage(new DamageInfo(Definition.ChargeDamage, DamageKind.Skill, ember));
            }
        }

        private void StartFrenzy()
        {
            var attack = Hero.Attack;
            attack.DamageMultiplier *= Definition.FrenzyDamageMultiplier;
            attack.FireRateMultiplier *= Definition.FrenzyFireRateMultiplier;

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
            attack.DamageMultiplier /= Definition.FrenzyDamageMultiplier;
            attack.FireRateMultiplier /= Definition.FrenzyFireRateMultiplier;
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

            foreach (var target in hornCallTargets)
            {
                target.MoveSpeedMultiplier *= Definition.HornCallMoveSpeedMultiplier;
                target.Attack.ReloadSpeedMultiplier *= Definition.HornCallReloadSpeedMultiplier;
                hornCallEffects.Add(target.Unit.AddEffect(() => EndHornCallOn(target)));
            }
        }

        private void EndHornCall()
        {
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
            target.MoveSpeedMultiplier /= Definition.HornCallMoveSpeedMultiplier;
            target.Attack.ReloadSpeedMultiplier /= Definition.HornCallReloadSpeedMultiplier;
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
