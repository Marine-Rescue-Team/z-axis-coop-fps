using System;
using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 오브젝트 하나와 코어 Unit 하나를 잇는다. 플레이어, 적, 표적이 함께 쓴다.
    /// Unit을 만들지는 않는다. 만드는 쪽이 Bind한다.
    /// <para>
    /// 위치 방향: 매 LateUpdate 오브젝트 위치 → Unit.Position. 반대 방향은 부활 한 가지뿐이다.
    /// Unit.Revived를 들으면 그 즉시 오브젝트를 Unit.Position(부활 지점)으로 옮긴다. 이벤트가 동기라
    /// 다음 LateUpdate는 옮겨진 위치를 그대로 Unit에 다시 쓴다(덮어쓰지 않는다).
    /// </para>
    /// <para>
    /// 쓰러진 몸: 연결된 유닛이 쓰러진 적·플레이어면 몸 콜라이더를 판정에서 뺀다(규칙은 DownedBodyColliders 한 곳).
    /// 되살아나거나 제거되지 않은 채 연결이 풀리면(Unbind, 다른 유닛 Bind, 파괴) 되돌린다. 이미 쓰러진 유닛을 Bind하면 바로 뺀다.
    /// 적이 Removed 돼 연결이 풀리면(쓰러진 뒤든 살아 있을 때든) 뺀 채로 둔다. 오브젝트가 남아도 시체가 막지 않게 하기 위해서다.
    /// 풀 때 유닛의 상태(IsRemoved)로 정하므로, Removed를 먼저 듣는 쪽(예: UnitRegistry.UnitRemoved)이 그 안에서 Unbind해도 같다.
    /// 지금 연결된 유닛이 아닌 유닛의 Downed·Revived(연결을 바꾼 뒤 남은 이벤트)는 무시한다.
    /// 그 오브젝트에 새 유닛을 Bind하면 새 유닛의 상태에 맞춘다.
    /// 적은 모두 UnitLink를 달므로 따로 붙이지 않아도 적용된다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UnitLink : MonoBehaviour, IDamageableSource
    {
        // 유닛 → 그 유닛에 연결된 오브젝트. Bind에서 넣고 Unbind에서 뺀다(TryFind용).
        private static readonly Dictionary<Unit, UnitLink> LinksByUnit = new Dictionary<Unit, UnitLink>();

        private readonly DownedBodyColliders downedBody = new DownedBodyColliders();

        /// <summary>연결된 유닛. 연결 전·해제 후 null.</summary>
        public Unit Unit { get; private set; }

        /// <summary>
        /// 표시 코드(피드백)가 보는 연결된 유닛의 읽기 전용 상태. 연결 전·해제 후 null. Bind마다 새로 만들어진다(Bound 전에).
        /// </summary>
        public IUnitView View { get; private set; }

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
            View = new CoreUnitView(unit);
            LinksByUnit[unit] = this;
            unit.Removed += OnUnitRemoved;
            unit.Downed += OnUnitDowned;
            unit.Revived += OnUnitRevived;

            var driver = GetComponent<UnitMotorDriver>();
            if (driver != null)
            {
                driver.Initialize(unit.Definition.Movement);
            }

            SyncPosition();
            downedBody.Refresh(this, unit);
            Bound?.Invoke(this);
        }

        /// <summary>
        /// 연결을 푼다. 연결돼 있지 않으면 아무 일도 하지 않는다. 쓰러진 몸을 빼 두었다면 되돌린다.
        /// 다만 이미 제거된 적(Removed 처리 중에 부른 경우)의 몸은 뺀 채로 둔다.
        /// </summary>
        public void Unbind()
        {
            var unit = Unit;
            if (unit == null)
            {
                return;
            }

            // 상태를 먼저 바꾼 뒤에 알린다. Unbound를 듣는 쪽은 이미 Unit이 null인 상태를 본다.
            unit.Removed -= OnUnitRemoved;
            unit.Downed -= OnUnitDowned;
            unit.Revived -= OnUnitRevived;
            if (LinksByUnit.TryGetValue(unit, out var registered) && ReferenceEquals(registered, this))
            {
                LinksByUnit.Remove(unit);
            }

            Unit = null;
            View = null;
            // 제거된 유닛이면 그 유닛을 넘겨 뺀 채로 두고, 아니면 null을 넘겨 되돌린다. 누가 Unbind를 불렀는지가 아니라 유닛 상태로 정한다.
            downedBody.Refresh(this, unit.IsRemoved ? unit : null);
            Unbound?.Invoke(this);
        }

        /// <summary>
        /// 유닛에 연결된 오브젝트를 찾는다(예: 밀려날 유닛의 UnitMotorDriver를 찾을 때). 연결된 것이 없으면 false.
        /// 한 유닛에 둘 이상 연결하면 마지막으로 Bind한 것을 돌려준다. 파괴된 오브젝트는 찾지 않는다.
        /// </summary>
        public static bool TryFind(Unit unit, out UnitLink link)
        {
            link = null;
            if (unit == null || !LinksByUnit.TryGetValue(unit, out var found))
            {
                return false;
            }

            // OnDestroy 없이 파괴된 경우(에디트 모드 등)까지 거른다. Unity 오브젝트라 ==로 판정한다.
            if (found == null)
            {
                LinksByUnit.Remove(unit);
                return false;
            }

            link = found;
            return true;
        }

        /// <summary>
        /// 지금 유닛에 연결된 오브젝트들(사격의 몸 판정이 후보를 훑을 때, #237). 파괴된 오브젝트(null)가 섞일 수 있어 쓰는 쪽이 거른다.
        /// 훑는 동안 Bind·Unbind를 부르지 않는다.
        /// </summary>
        internal static Dictionary<Unit, UnitLink>.ValueCollection Linked => LinksByUnit.Values;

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

        /// <summary>
        /// 연결된 복제 유닛(Unit.CreateReplica)에 받은 값을 적용한다(#194). 적용하기 전에 오브젝트의 지금 위치를 유닛에 맞춘다.
        /// 그래서 쓰러짐과 부활은 지금 자리에서 일어나고 오브젝트를 옮기지 않는다. 옮기는 것은 위치 동기화의 몫이다.
        /// 연결된 유닛이 없거나 복제가 아니면 예외.
        /// </summary>
        public void ApplySnapshot(UnitSnapshot snapshot)
        {
            if (Unit == null)
            {
                throw new InvalidOperationException("연결된 유닛이 없다.");
            }

            SyncPosition();
            Unit.ApplySnapshot(snapshot);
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
            // 판이 없는 PC의 복제 유닛은 시간을 흘려 줄 UnitRegistry가 없다. 진짜 유닛이면 아무 일도 하지 않는다.
            Unit?.TickReplica(Time.deltaTime);
        }

        // 도메인 리로드를 끈 채 플레이를 다시 시작해도 이전 플레이의 연결이 남지 않게 비운다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            LinksByUnit.Clear();
        }

        private void OnDestroy()
        {
            Unbind();
        }

        private void OnUnitRemoved(Unit unit)
        {
            Unbind();
        }

        // Downed·Revived는 지금 연결된 유닛의 것만 받는다. 앞서 듣는 쪽이 그 안에서 연결을 바꾸면(제거 후 새 유닛 Bind 등)
        // 아직 돌고 있는 이전 유닛의 이벤트가 여기 오는데, 그걸로 새 유닛의 몸을 빼거나 오브젝트를 옮기면 안 된다.
        private void OnUnitDowned(Unit unit)
        {
            if (!ReferenceEquals(unit, Unit))
            {
                return;
            }

            downedBody.Refresh(this, unit);
        }

        private void OnUnitRevived(Unit unit)
        {
            if (!ReferenceEquals(unit, Unit))
            {
                return;
            }

            // 쓰러진 적·플레이어면 몸 콜라이더(CharacterController 포함)가 꺼져 있어 아래는 위치만 옮긴다. 옮긴 뒤에 몸을 되돌린다.
            // CharacterController가 켜져 있으면 transform을 직접 옮겨도 컨트롤러가 이전 위치로 되돌릴 수 있어 잠깐 끈다.
            var controller = GetComponent<CharacterController>();
            var controllerWasEnabled = controller != null && controller.enabled;
            if (controllerWasEnabled)
            {
                controller.enabled = false;
            }

            transform.position = unit.Position.ToUnity();

            if (controllerWasEnabled)
            {
                controller.enabled = true;
            }

            downedBody.Refresh(this, unit);

            // 쓰러지기 전의 낙하·이동 속도가 부활 지점에서 이어지지 않게 한다.
            var driver = GetComponent<UnitMotorDriver>();
            if (driver != null)
            {
                driver.ResetMotion();
            }
        }
    }
}
