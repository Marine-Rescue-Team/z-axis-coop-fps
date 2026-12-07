using System;

namespace Game.Core
{
    /// <summary>
    /// 유닛에게 걸린 효과 하나(버프, 둔화, 기절 등). Unit.AddEffect로 만든다.
    /// 효과를 거는 쪽은 효과를 먼저 낸 뒤(배율을 곱한 뒤) 되돌리는 동작을 넘겨 등록하고, 끝낼 때는 직접 되돌리지 않고 End를 부른다.
    /// 되돌리는 동작은 한 번만 불린다. 지속 시간이 끝나 End를 불러도, 유닛이 쓰러지거나 빠져 이미 끝났으면 아무 일도 하지 않는다.
    /// </summary>
    public sealed class UnitEffect
    {
        /// <summary>효과가 걸린 유닛.</summary>
        public Unit Target { get; }

        /// <summary>아직 끝나지 않았는지.</summary>
        public bool IsActive => end != null;

        private Action end;

        internal UnitEffect(Unit target, Action end)
        {
            Target = target;
            this.end = end;
        }

        /// <summary>효과를 끝낸다(되돌리는 동작을 부른다). 이미 끝났으면 아무 일도 하지 않는다.</summary>
        public void End()
        {
            if (end == null)
            {
                return;
            }

            // 되돌리는 동작이 다시 End를 불러도 두 번 되돌리지 않게, 부르기 전에 끝난 상태로 만든다.
            var action = end;
            end = null;
            Target.ForgetEffect(this);
            action();
        }
    }
}
