using Game.Core;
using Game.Pooling;
using Game.Runtime;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 강화를 받는 적(배불뚝이, 키다리)의 몸(#354). 서버에서는 걸린 강화를 이동 속도와 공격 피해에 옮기고,
    /// 어디서나 강화 표시(발밑 하늘색, 몸통 붉은색)를 켜고 끈다. 클라에서는 서버가 보낸 표시만 받는다(Show).
    /// 보스와 북에는 붙이지 않아 강화를 받지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink))]
    public sealed class EnemyBoostBody : MonoBehaviour, IPoolable
    {
        [Tooltip("이동 속도 강화 표시. 꺼 둔 자식 오브젝트.")]
        [SerializeField] private GameObject speedAura;

        [Tooltip("공격력 강화 표시. 꺼 둔 자식 오브젝트.")]
        [SerializeField] private GameObject attackAura;

        private readonly EnemyBoost boost = new EnemyBoost();
        private Unit boosted;

        /// <summary>지금 보이는 강화 표시.</summary>
        public EnemyBoostFlags Flags { get; private set; }

        /// <summary>서버: 강화를 건다. 살아 있는 유닛이 없으면 아무 일도 하지 않는다.</summary>
        public void Apply(EnemyBoostSettings settings)
        {
            var unit = GetComponent<UnitLink>().Unit;
            if (!CanBoost(unit))
            {
                return;
            }

            boosted = unit;
            boost.Apply(settings);
            Refresh();
        }

        /// <summary>강화 표시만 바꾼다. 클라가 서버에서 받은 값을 보일 때 쓴다.</summary>
        public void Show(EnemyBoostFlags flags)
        {
            Flags = flags;
            SetActive(speedAura, (flags & EnemyBoostFlags.Speed) != 0);
            SetActive(attackAura, (flags & EnemyBoostFlags.Attack) != 0);
        }

        public void OnSpawned()
        {
            Clear();
        }

        public void OnDespawned()
        {
            Clear();
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        internal void Step(float deltaTime)
        {
            if (boosted == null)
            {
                return;
            }

            // 쓰러지면 강화도 끝난다. 풀에서 다른 적으로 다시 나왔으면 이전 적의 강화를 넘기지 않는다.
            if (!CanBoost(boosted) || !ReferenceEquals(GetComponent<UnitLink>().Unit, boosted))
            {
                Clear();
                return;
            }

            boost.Tick(deltaTime);
            Refresh();
        }

        private static bool CanBoost(Unit unit)
        {
            return unit != null && !unit.IsReplica && !unit.IsRemoved && unit.State == UnitLifeState.Alive;
        }

        private void Clear()
        {
            boost.Clear();
            if (boosted != null)
            {
                Refresh();
            }
            else
            {
                Show(EnemyBoostFlags.None);
            }

            boosted = null;
        }

        private void Refresh()
        {
            if (TryGetComponent<UnitMotorDriver>(out var motor))
            {
                motor.SpeedMultiplier = boost.SpeedMultiplier;
            }

            if (TryGetComponent<GateAttackerDriver>(out var gateAttacker))
            {
                gateAttacker.SetDamageMultiplier(boost.DamageMultiplier);
            }

            if (TryGetComponent<RangedHarasserDriver>(out var harasser))
            {
                harasser.SetDamageMultiplier(boost.DamageMultiplier);
            }

            var flags = boost.Flags;
            if (flags != Flags)
            {
                Show(flags);
            }

            if (flags == EnemyBoostFlags.None)
            {
                boosted = null;
            }
        }

        private static void SetActive(GameObject aura, bool active)
        {
            if (aura != null && aura.activeSelf != active)
            {
                aura.SetActive(active);
            }
        }
    }
}
