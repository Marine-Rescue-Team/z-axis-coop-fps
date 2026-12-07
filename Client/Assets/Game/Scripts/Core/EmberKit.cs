using System;
using System.Collections.Generic;
using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 엠버의 전투 묶음(Hero)을 만들고 스킬 효과를 낸다.
    /// 스킬 1 뿔 들이받기: 지속 시간 동안 정한 방향으로 돌진하며, 닿은 적을 한 번씩 돌진 방향으로 밀어낸다(TryCharge로 쓴다).
    /// 닿은 파괴 가능한 물체는 돌진 공통 규칙(Breaker)으로 부수고 지나간다. 물체가 닿았는지는 바깥 계층이 알려 준다(ICharge).
    /// 스킬 2 방울 호령: 지속 시간 동안 반경 안 아군(엠버 포함)의 이동 속도와 재장전 속도를 올린다.
    /// 궁극기 붉은 코 폭주: 지속 시간 동안 엠버 무기의 피해와 연사를 올리고, 쏴도 탄창의 탄을 쓰지 않는다.
    /// 배율은 효과가 켜질 때 곱하고 꺼질 때 같은 값으로 나눈다. 탄을 쓰지 않는 효과(Attack.AmmoFreeCount)도 켜질 때 1 올리고 꺼질 때 1 내린다.
    /// 시간은 EmberKit.Tick 한 곳으로만 흘린다(돌진 판정 후 Hero.Abilities.Tick을 부른다). Hero.Abilities.Tick을 따로 부르지 않는다.
    /// 실제 이동(돌진 이동, 밀려나는 이동)은 바깥 계층이 IsCharging, ChargeDirection, ChargePushed를 보고 한다.
    /// </summary>
    public sealed class EmberKit : ICharge
    {
        public Hero Hero { get; }
        public EmberKitDefinition Definition { get; }

        /// <summary>지금 켜진 방울 호령의 대상. 켜질 때 정하고, 꺼질 때 이 대상만 되돌린 뒤 비운다.</summary>
        public IReadOnlyList<Hero> HornCallTargets => hornCallTargets;

        /// <summary>돌진 중인지. 돌진 Ability의 효과가 켜져 있는 동안이다.</summary>
        public bool IsCharging => charge.IsActive;

        /// <summary>지금(또는 마지막) 돌진 방향. 길이 1인 수평 벡터이고, 돌진을 시작할 때 고정된다.</summary>
        public Vector3 ChargeDirection { get; private set; } = Vector3.UnitZ;

        /// <summary>
        /// 실제 이동에 쓸 이동 속도 배율. 돌진 중이면 0(스스로 걷지 않고 돌진 이동만 한다), 아니면 Hero.MoveSpeedMultiplier.
        /// Hero 값을 바꾸지 않고 읽을 때 계산하므로, 돌진 중에 방울 호령이 켜지거나 꺼져도 돌진이 끝나면 그때의 값이 나온다.
        /// </summary>
        public float EffectiveMoveSpeedMultiplier => IsCharging ? 0f : Hero.MoveSpeedMultiplier;

        /// <summary>
        /// 마지막 Tick 동안의 돌진 변위, m. Tick을 시작할 때 돌진 중이었으면 min(dt, 남은 지속) × ChargeSpeed × ChargeDirection이라
        /// 지속이 끝나는 Tick도 남은 만큼 들어가고, 프레임 길이와 상관없이 합이 ChargeSpeed × 지속 시간이 된다.
        /// 돌진 중이 아니었거나 그 Tick에 쓰러짐·제거로 취소됐으면 0. 바깥 계층은 Tick 직후 이 값만큼 옮긴다.
        /// </summary>
        public Vector3 ChargeStep { get; private set; }

        /// <summary>
        /// 뿔 들이받기가 닿은 파괴 가능한 물체를 부순다. 돌진 중이거나, 마지막 Tick에 돌진 이동이 있었으면(지속이 그 Tick에 끝나
        /// 남은 만큼 움직이는 마지막 이동 포함) 부술 수 있다. 바깥 계층은 ChargeStep만큼 옮기기 전에 앞을 살펴 TryBreak를 부른다.
        /// </summary>
        public ChargeBreaker Breaker { get; }

        /// <summary>
        /// 돌진이 적을 밀어냈다. (대상, 밀어낼 수평 변위 m). 변위는 닿은 위치와 상관없이 ChargeDirection × PushDistance다.
        /// 한 번의 돌진에 대상마다 한 번만 올린다.
        /// 실제로 옮기는 일(PushDuration 동안 나눠 밀기)은 듣는 쪽이 한다.
        /// </summary>
        public event Action<Unit, Vector3> ChargePushed;

        private static readonly Team[] Teams = (Team[])Enum.GetValues(typeof(Team));

        private readonly UnitRegistry registry;
        private readonly Func<IEnumerable<Hero>> heroes;
        private readonly List<Hero> hornCallTargets = new List<Hero>();
        private readonly Ability charge;
        private readonly HashSet<Unit> chargePushed = new HashSet<Unit>();
        private readonly List<Unit> chargeCandidates = new List<Unit>();
        private Vector3 nextChargeDirection = Vector3.UnitZ;
        private bool frenzyBlockedGauge;

        /// <param name="heroes">방울 호령 대상 후보(판의 플레이어 캐릭터들). 쓸 때마다 부른다. 엠버는 없어도 늘 후보다.</param>
        public EmberKit(UnitRegistry registry, Unit unit, AttackDefinition weapon, EmberKitDefinition definition,
            Func<IEnumerable<Hero>> heroes)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            this.heroes = heroes ?? throw new ArgumentNullException(nameof(heroes));

            var gauge = new UltimateGauge(registry, unit, definition.UltimateMax);
            this.registry = registry;
            charge = new Ability(definition.Charge);
            Breaker = new ChargeBreaker(() => IsCharging || ChargeStep != Vector3.Zero);
            var hornCall = new Ability(definition.HornCall);
            var frenzy = new Ability(definition.Frenzy);
            var abilities = new AbilitySet(unit, gauge, charge, hornCall, frenzy, definition.SharedGap);
            Hero = new Hero(unit, new Attack(unit, weapon), gauge, abilities);

            charge.Started += _ => StartCharge();

            // 쓰러지거나 빠지는 즉시 돌진을 끝낸다. Tick을 기다리지 않으므로 그 프레임의 이동부터 돌진이 멈춘다.
            unit.Downed += _ => charge.Cancel();
            unit.Removed += _ => charge.Cancel();

            hornCall.Started += _ => StartHornCall();
            hornCall.Ended += _ => EndHornCall();
            frenzy.Started += _ => StartFrenzy();
            frenzy.Ended += _ => EndFrenzy();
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
                    }
                }
            }

            Hero.Abilities.Tick(deltaTime);
        }

        private void StartCharge()
        {
            ChargeDirection = nextChargeDirection;
            chargePushed.Clear();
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
            // 밀 방향: 닿은 위치(앞, 옆, 뒤)와 상관없이 돌진 방향.
            var ember = Hero.Unit;
            ChargePushed?.Invoke(target, ChargeDirection * Definition.PushDistance);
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
        }

        private void EndFrenzy()
        {
            var attack = Hero.Attack;
            attack.DamageMultiplier /= Definition.FrenzyDamageMultiplier;
            attack.FireRateMultiplier /= Definition.FrenzyFireRateMultiplier;
            attack.AmmoFreeCount--;
            if (frenzyBlockedGauge)
            {
                Hero.Gauge.ChargeBlocked = false;
                frenzyBlockedGauge = false;
            }
        }

        private void StartHornCall()
        {
            hornCallTargets.Clear();
            AddHornCallTarget(Hero);
            foreach (var hero in heroes())
            {
                AddHornCallTarget(hero);
            }

            foreach (var target in hornCallTargets)
            {
                target.MoveSpeedMultiplier *= Definition.HornCallMoveSpeedMultiplier;
                target.Attack.ReloadSpeedMultiplier *= Definition.HornCallReloadSpeedMultiplier;
            }
        }

        private void EndHornCall()
        {
            // 도중에 쓰러지거나 멀어진 대상도 켤 때 올린 만큼 그대로 되돌린다.
            foreach (var target in hornCallTargets)
            {
                target.MoveSpeedMultiplier /= Definition.HornCallMoveSpeedMultiplier;
                target.Attack.ReloadSpeedMultiplier /= Definition.HornCallReloadSpeedMultiplier;
            }

            hornCallTargets.Clear();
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
