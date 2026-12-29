using Game.Core;
using Game.Data;
using Game.Enemies;
using Game.Pooling;
using Game.Runtime;
using UnityEngine;

namespace Game.Waves
{
    /// <summary>
    /// 보스의 스킬과 궁극기를 언제 쓸지 정한다(#354). 규칙은 Core의 BossSkillClock이고, 무엇을 하는지는 보스마다 다르다.
    /// 일반 공격과 이동(RangedHarasserDriver)과 따로 돌며 서로 멈추지 않는다. 서버에서만 돈다(클라에서는 Initialize를 부르지 않는다).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink))]
    public abstract class BossSkillDriver : MonoBehaviour, IPoolable
    {
        protected EnemyContext Context { get; private set; }

        protected WaveSpawner Spawner { get; private set; }

        /// <summary>이 보스의 유닛. 초기화하기 전이면 null.</summary>
        protected Unit Owner { get; private set; }

        /// <summary>기술의 대기시간. 초기화하기 전이면 null.</summary>
        internal BossSkillClock Clock { get; private set; }

        /// <summary>지금 연결된 유닛으로 처음부터 시작한다. 기술 수치가 이 보스의 것이 아니면 경고하고 아무 기술도 쓰지 않는다.</summary>
        public void Initialize(EnemyContext context, WaveSpawner spawner, BossSkillsAsset skills)
        {
            Stop();
            if (skills == null || !Accept(skills))
            {
                Debug.LogWarning($"{name}: 보스 기술 수치가 비어 있거나 다른 보스의 것이다.", this);
                return;
            }

            Context = context;
            Spawner = spawner;
            Owner = GetComponent<UnitLink>().Unit;
            Clock = skills.CreateClock();
        }

        public void OnSpawned()
        {
        }

        public void OnDespawned()
        {
            Stop();
        }

        /// <summary>이 보스의 기술 수치이면 기억하고 true.</summary>
        protected abstract bool Accept(BossSkillsAsset skills);

        protected abstract bool CanUseSkill { get; }

        protected abstract bool CanUseUltimate { get; }

        protected abstract void UseSkill();

        protected abstract void UseUltimate();

        private void Update()
        {
            Step(Time.deltaTime);
        }

        internal void Step(float deltaTime)
        {
            if (Clock == null || Spawner == null || Context == null || !Context.IsMatchInProgress
                || Owner == null || Owner.IsRemoved || Owner.State != UnitLifeState.Alive)
            {
                return;
            }

            Clock.Tick(deltaTime);
            var kind = Clock.Next(CanUseSkill, CanUseUltimate);
            if (kind == BossSkillKind.None)
            {
                return;
            }

            // 쓰는 동안 판이 끝나거나 이 보스가 사라질 수 있으므로 대기시간을 먼저 시작한다.
            Clock.Use(kind);
            if (kind == BossSkillKind.Ultimate)
            {
                UseUltimate();
            }
            else
            {
                UseSkill();
            }
        }

        private void Stop()
        {
            Context = null;
            Spawner = null;
            Owner = null;
            Clock = null;
        }
    }
}
