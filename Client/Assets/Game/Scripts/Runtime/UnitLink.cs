using System;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 오브젝트 하나와 코어 Unit 하나를 잇는다. 플레이어, 적, 표적이 함께 쓴다.
    /// Unit을 만들지는 않는다. 만드는 쪽이 Bind한다.
    /// <para>
    /// 위치 방향: 매 LateUpdate 오브젝트 위치 → Unit.Position. Unit → 오브젝트 이동(예: 부활 순간이동)은
    /// Unit.Revived를 들은 쪽이 오브젝트를 옮긴다. 이벤트가 동기라 다음 LateUpdate가 덮어쓰지 않는다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UnitLink : MonoBehaviour, IDamageableSource
    {
        /// <summary>연결된 유닛. 연결 전·해제 후 null.</summary>
        public Unit Unit { get; private set; }

        /// <summary>피해 대상. 연결된 유닛과 같다.</summary>
        public IDamageable Damageable => Unit;

        /// <summary>Bind 직후. 무기·입력·보기 컴포넌트가 이걸 듣고 붙는다.</summary>
        public event Action<UnitLink> Bound;

        /// <summary>Unbind 직후, 또는 Unit이 Removed 돼 연결이 풀렸을 때.</summary>
        public event Action<UnitLink> Unbound;

        /// <summary>
        /// 연결한다. 같은 오브젝트에 UnitMotorDriver가 있으면 unit.Definition.Movement로 Initialize한다.
        /// 이미 다른 Unit에 연결돼 있으면 먼저 Unbind한다. 같은 Unit이면 아무 일도 하지 않는다.
        /// 위치는 즉시 오브젝트 → Unit.Position으로 맞춘다. 이미 제거된 유닛은 연결할 수 없다(예외).
        /// </summary>
        public void Bind(Unit unit)
        {
            if (unit == null)
            {
                throw new ArgumentNullException(nameof(unit));
            }

            if (unit.IsRemoved)
            {
                throw new ArgumentException("이미 제거된 유닛은 연결할 수 없다.", nameof(unit));
            }

            if (ReferenceEquals(unit, Unit))
            {
                return;
            }

            Unbind();

            Unit = unit;
            unit.Removed += OnUnitRemoved;

            var driver = GetComponent<UnitMotorDriver>();
            if (driver != null)
            {
                driver.Initialize(unit.Definition.Movement);
            }

            SyncPosition();
            Bound?.Invoke(this);
        }

        /// <summary>연결을 푼다. 연결돼 있지 않으면 아무 일도 하지 않는다.</summary>
        public void Unbind()
        {
            var unit = Unit;
            if (unit == null)
            {
                return;
            }

            // 상태를 먼저 바꾼 뒤에 알린다. Unbound를 듣는 쪽은 이미 Unit이 null인 상태를 본다.
            unit.Removed -= OnUnitRemoved;
            Unit = null;
            Unbound?.Invoke(this);
        }

        /// <summary>
        /// 콜라이더(자식 콜라이더 포함)에서 피해 대상을 찾는다. 부모 쪽으로 IDamageableSource를 찾고,
        /// 없거나 아직 연결 전이면 false.
        /// </summary>
        public static bool TryGetDamageable(Collider collider, out IDamageable damageable)
        {
            damageable = null;
            if (collider == null)
            {
                return false;
            }

            var source = collider.GetComponentInParent<IDamageableSource>();
            if (source == null)
            {
                return false;
            }

            damageable = source.Damageable;
            return damageable != null;
        }

        /// <summary>오브젝트 위치를 Unit.Position에 옮긴다. 연결 전이거나 제거된 유닛이면 아무 일도 하지 않는다.</summary>
        internal void SyncPosition()
        {
            if (Unit == null || Unit.IsRemoved)
            {
                return;
            }

            Unit.Position = transform.position.ToNumerics();
        }

        private void LateUpdate()
        {
            SyncPosition();
        }

        private void OnDestroy()
        {
            Unbind();
        }

        private void OnUnitRemoved(Unit unit)
        {
            Unbind();
        }
    }
}
