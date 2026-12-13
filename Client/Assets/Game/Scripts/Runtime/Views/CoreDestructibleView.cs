using System;
using Game.Core;

namespace Game.Runtime
{
    /// <summary>
    /// 코어 Destructible로 채우는 IDestructibleView. 규칙은 바꾸지 않는다.
    /// 이벤트는 첫 구독자가 생길 때 Destructible 이벤트에 붙고 마지막 구독자가 빠지면 떨어진다(CoreUnitView와 같다).
    /// </summary>
    public sealed class CoreDestructibleView : IDestructibleView
    {
        private readonly Destructible destructible;
        private Action damaged;
        private Action broken;

        public CoreDestructibleView(Destructible destructible)
        {
            this.destructible = destructible ?? throw new ArgumentNullException(nameof(destructible));
        }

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
                    destructible.Damaged += OnDamaged;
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
                    destructible.Damaged -= OnDamaged;
                }
            }
        }

        public event Action Broken
        {
            add
            {
                if (value == null)
                {
                    return;
                }

                if (broken == null)
                {
                    destructible.Broken += OnBroken;
                }

                broken += value;
            }
            remove
            {
                if (broken == null || value == null)
                {
                    return;
                }

                broken -= value;
                if (broken == null)
                {
                    destructible.Broken -= OnBroken;
                }
            }
        }

        private void OnDamaged(Destructible source, DamageInfo damage)
        {
            damaged?.Invoke();
        }

        private void OnBroken(Destructible source)
        {
            broken?.Invoke();
        }
    }
}
