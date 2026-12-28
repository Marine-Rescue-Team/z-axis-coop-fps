using System;
using Game.Core;

namespace Game.Runtime
{
    /// <summary>
    /// 코어 Gate로 채우는 IGateView. 값은 읽을 때마다 Gate에서 읽는다. 규칙은 바꾸지 않는다.
    /// 이벤트는 첫 구독자가 생길 때 Gate 이벤트에 붙고 마지막 구독자가 빠지면 떨어진다(CoreUnitView와 같다).
    /// </summary>
    public sealed class CoreGateView : IGateView
    {
        private readonly Gate gate;
        private Action damaged;
        private Action destroyed;

        public CoreGateView(Gate gate)
        {
            this.gate = gate ?? throw new ArgumentNullException(nameof(gate));
        }

        public int CurrentDurability => gate.CurrentDurability;

        public int MaxDurability => gate.MaxDurability;

        public bool IsDestroyed => gate.IsDestroyed;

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
                    gate.Damaged += OnDamaged;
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
                    gate.Damaged -= OnDamaged;
                }
            }
        }

        public event Action Destroyed
        {
            add
            {
                if (value == null)
                {
                    return;
                }

                if (destroyed == null)
                {
                    gate.Destroyed += OnDestroyed;
                }

                destroyed += value;
            }
            remove
            {
                if (destroyed == null || value == null)
                {
                    return;
                }

                destroyed -= value;
                if (destroyed == null)
                {
                    gate.Destroyed -= OnDestroyed;
                }
            }
        }

        private void OnDamaged(Gate source, DamageInfo damage)
        {
            damaged?.Invoke();
        }

        private void OnDestroyed(Gate source)
        {
            destroyed?.Invoke();
        }
    }
}
