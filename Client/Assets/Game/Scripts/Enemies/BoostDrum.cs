using System.Collections.Generic;
using Game.Core;
using Game.Pooling;
using Game.Runtime;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 장난감 병정이 놓는 북(#354). 유닛이라 체력이 있고 모두와 부딪힌다. 살아 있는 동안 일정한 간격마다
    /// 맵 전체의 강화받는 적(EnemyBoostBody)에게 강화를 건다. 부서지면 더 걸지 않고, 걸려 있던 시간은 적마다 채우고 끝난다.
    /// 놓은 보스가 쓰러져도 남아 있다. 서버에서만 돈다(클라에서는 Initialize를 부르지 않는다).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink))]
    public sealed class BoostDrum : MonoBehaviour, IPoolable
    {
        private readonly List<Unit> units = new List<Unit>();
        private EnemyContext context;
        private EnemyBoostSettings settings;
        private Unit owner;
        private float untilNext;

        /// <summary>지금 연결된 유닛의 북으로 시작한다. 첫 강화는 다음 스텝에 바로 건다.</summary>
        public void Initialize(EnemyContext enemyContext, EnemyBoostSettings boost)
        {
            context = enemyContext;
            settings = boost;
            owner = GetComponent<UnitLink>().Unit;
            untilNext = 0f;
        }

        public void OnSpawned()
        {
        }

        public void OnDespawned()
        {
            context = null;
            settings = null;
            owner = null;
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        internal void Step(float deltaTime)
        {
            if (owner == null || settings == null || context == null || context.Registry == null
                || !context.IsMatchInProgress || owner.IsRemoved || owner.State != UnitLifeState.Alive || !(deltaTime > 0f))
            {
                return;
            }

            untilNext -= deltaTime;
            if (untilNext > 0f)
            {
                return;
            }

            untilNext = Mathf.Max(0f, untilNext + settings.Interval);
            context.Registry.GetUnits(Team.Enemy, UnitLifeState.Alive, units);
            foreach (var unit in units)
            {
                if (UnitLink.TryFind(unit, out var link) && link.TryGetComponent<EnemyBoostBody>(out var body))
                {
                    body.Apply(settings);
                }
            }

            units.Clear();
        }
    }
}
