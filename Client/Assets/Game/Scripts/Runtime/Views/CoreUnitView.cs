using System;
using Game.Core;

namespace Game.Runtime
{
    /// <summary>
    /// 코어 Unit으로 채우는 IUnitView. 값은 읽을 때마다 Unit에서 읽는다. 규칙은 바꾸지 않는다.
    /// 이벤트는 첫 구독자가 생길 때 Unit 이벤트에 붙고 마지막 구독자가 빠지면 떨어진다. 그래서 따로 해제할 필요가 없고,
    /// Unit 이벤트를 듣는 순서는 표시가 Unit을 직접 듣던 때와 같다.
    /// </summary>
    public sealed class CoreUnitView : IUnitView
    {
        private readonly Unit unit;
        private Action damaged;
        private Action downed;
        private Action revived;

        public CoreUnitView(Unit unit)
        {
            this.unit = unit ?? throw new ArgumentNullException(nameof(unit));
        }

        public int CurrentHealth => unit.CurrentHealth;

        public int MaxHealth => unit.MaxHealth;

        public UnitLifeState State => unit.State;

        public bool IsRemoved => unit.IsRemoved;

        public bool IsInvincible => unit.IsInvincible;

        public float StunRemaining => unit.StunRemaining;

        public bool IsHeld => unit.IsHeld;

        public UnityEngine.Vector3 DownedDirection => unit.DownedDirection.ToUnity();

        public event Action Damaged
        {
            add
            {
                if (value == null)
                {
                    return;
                }

                if (damaged == null)
                {
                    unit.Damaged += OnDamaged;
                }

                damaged += value;
            }
            remove
            {
                if (damaged == null || value == null)
                {
                    return;
                }

                damaged -= value;
                if (damaged == null)
                {
                    unit.Damaged -= OnDamaged;
                }
            }
        }

        public event Action Downed
        {
            add
            {
                if (value == null)
                {
                    return;
                }

                if (downed == null)
                {
                    unit.Downed += OnDowned;
                }

                downed += value;
            }
            remove
            {
                if (downed == null || value == null)
                {
                    return;
                }

                downed -= value;
                if (downed == null)
                {
                    unit.Downed -= OnDowned;
                }
            }
        }

        public event Action Revived
        {
            add
            {
                if (value == null)
                {
                    return;
                }

                if (revived == null)
                {
                    unit.Revived += OnRevived;
                }

                revived += value;
            }
            remove
            {
                if (revived == null || value == null)
                {
                    return;
                }

                revived -= value;
                if (revived == null)
                {
                    unit.Revived -= OnRevived;
                }
            }
        }

        private void OnDamaged(Unit source, DamageInfo damage)
        {
            damaged?.Invoke();
        }

        private void OnDowned(Unit source)
        {
            downed?.Invoke();
        }

        private void OnRevived(Unit source)
        {
            revived?.Invoke();
        }
    }
}
