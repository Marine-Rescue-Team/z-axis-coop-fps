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
        // 쓰지 못한 기술을 다시 해 볼 때까지의 시간, 초.
        private const float RetryDelay = 0.5f;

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
            OnInitialized();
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

        /// <summary>판, 유닛, 수치가 모두 정해진 뒤 한 번 불린다.</summary>
        protected virtual void OnInitialized()
        {
        }

        protected abstract bool CanUseSkill { get; }

        protected abstract bool CanUseUltimate { get; }

        /// <summary>스킬을 쓴다. 자리가 없는 등 쓰지 못했으면 false이고, 조금 뒤에 다시 부른다.</summary>
        protected abstract bool UseSkill();

        /// <summary>궁극기를 쓴다. 돌려주는 값은 UseSkill과 같다.</summary>
        protected abstract bool UseUltimate();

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
            if (Owner.IsStunned || Owner.IsHeld)
            {
                // 기절하거나 붙잡힌 동안에도 대기시간은 흐르고, 새 기술만 시작하지 않는다.
                return;
            }

            var kind = Clock.Next(CanUseSkill, CanUseUltimate);
            if (kind == BossSkillKind.None)
            {
                return;
            }

            // 쓰는 동안 판이 끝나거나 이 보스가 사라질 수 있으므로 대기시간을 먼저 시작한다.
            var clock = Clock;
            clock.Use(kind);
            if (!(kind == BossSkillKind.Ultimate ? UseUltimate() : UseSkill()))
            {
                clock.Postpone(kind, RetryDelay);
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
