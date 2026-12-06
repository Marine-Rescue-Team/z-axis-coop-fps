using System;
using System.Collections.Generic;
using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 엠버의 전투 묶음(Hero)을 만들고 스킬 효과를 낸다.
    /// 스킬 2 방울 호령: 지속 시간 동안 반경 안 아군(엠버 포함)의 이동 속도와 재장전 속도를 올린다.
    /// 궁극기 붉은 코 폭주: 지속 시간 동안 엠버 무기의 피해와 연사를 올린다.
    /// 배율은 효과가 켜질 때 곱하고 꺼질 때 같은 값으로 나눈다. 시간은 Hero.Abilities.Tick으로 흐른다.
    /// </summary>
    public sealed class EmberKit
    {
        public Hero Hero { get; }
        public EmberKitDefinition Definition { get; }

        /// <summary>지금 켜진 방울 호령의 대상. 켜질 때 정하고, 꺼질 때 이 대상만 되돌린 뒤 비운다.</summary>
        public IReadOnlyList<Hero> HornCallTargets => hornCallTargets;

        private readonly Func<IEnumerable<Hero>> heroes;
        private readonly List<Hero> hornCallTargets = new List<Hero>();
        private bool frenzyBlockedGauge;

        /// <param name="heroes">방울 호령 대상 후보(판의 플레이어 캐릭터들). 쓸 때마다 부른다. 엠버는 없어도 늘 후보다.</param>
        public EmberKit(UnitRegistry registry, Unit unit, AttackDefinition weapon, EmberKitDefinition definition,
            Func<IEnumerable<Hero>> heroes)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            this.heroes = heroes ?? throw new ArgumentNullException(nameof(heroes));

            var gauge = new UltimateGauge(registry, unit, definition.UltimateMax);
            var hornCall = new Ability(definition.HornCall);
            var frenzy = new Ability(definition.Frenzy);
            var abilities = new AbilitySet(unit, gauge, null, hornCall, frenzy, definition.SharedGap);
            Hero = new Hero(unit, new Attack(unit, weapon), gauge, abilities);

            hornCall.Started += _ => StartHornCall();
            hornCall.Ended += _ => EndHornCall();
            frenzy.Started += _ => StartFrenzy();
            frenzy.Ended += _ => EndFrenzy();
        }

        private void StartFrenzy()
        {
            var attack = Hero.Attack;
            attack.DamageMultiplier *= Definition.FrenzyDamageMultiplier;
            attack.FireRateMultiplier *= Definition.FrenzyFireRateMultiplier;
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
