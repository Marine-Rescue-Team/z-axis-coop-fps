using System;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 서버가 보낸 값(EmberKitSnapshot)으로 채우는 IEmberKitView(#195). EmberKit을 돌리지 않는다. 남은 시간은 받은 뒤 스스로 줄인다(Tick).
    /// 유닛이 바뀌면 새로 만든다. 처음 받은 값에 이미 켜져 있던 것은 표시 코드가 기준으로만 삼아 시작 연출을 다시 틀지 않는다.
    /// </summary>
    public sealed class ReplicaEmberKitView : IEmberKitView
    {
        private readonly ReplicaCharge ownCharge;

        /// <param name="ownCharge">이 PC가 캐릭터를 옮길 때의 돌진.</param>
        internal ReplicaEmberKitView(EmberKitSnapshot state, EmberKitDefinition definition, ReplicaCharge ownCharge)
        {
            this.ownCharge = ownCharge;
            State = state;
            Definition = definition;
        }

        /// <summary>마지막으로 받은 값에서 남은 시간을 줄인 것.</summary>
        public EmberKitSnapshot State { get; private set; }

        /// <summary>이 PC의 에셋에서 읽은 수치(지속·재사용 대기의 전체 시간, 돌진 속도, 호령 반경).</summary>
        public EmberKitDefinition Definition { get; }

        /// <summary>이 PC가 이 캐릭터를 옮기는지. 그러면 돌진은 서버의 값이 아니라 실제로 옮기고 있는 동안이다.</summary>
        internal bool IsMovedHere { get; set; }

        /// <summary>
        /// 돌진 중인지. 남의 캐릭터는 그 PC가 이동을 시작한 뒤부터다. 서버가 허락한 순간부터 보이면 제자리에서 돌진 동작을 먼저 한다.
        /// </summary>
        public bool IsCharging => IsMovedHere ? ownCharge.IsCharging : State.Skill1.Active && State.ChargeBegun;

        public Vector3 ChargeDirection => State.ChargeDirection.ToUnity();

        public bool IsHornCallCasting => State.HornCallCasting;

        public bool IsHornCallActive => State.HornCallActive;

        public int HornCallApplyCount => State.HornCallApplyCount;

        public bool IsHornCallOnSelf => State.HornCallOnSelf;

        public bool IsFrenzyActive => State.Ultimate.Active;

        public float HornCallRadius => Definition.HornCallRadius;

        public event Action<Transform> ChargePushed;

        public event Action<Vector3, Vector3> ChargeWallHit;

        internal void Apply(EmberKitSnapshot state)
        {
            State = state;
        }

        internal void Tick(float deltaTime)
        {
            if (deltaTime > 0f)
            {
                State = State.After(deltaTime);
            }
        }

        internal void RaiseChargePushed(Transform target)
        {
            ChargePushed?.Invoke(target);
        }

        internal void RaiseChargeWallHit(Vector3 point, Vector3 normal)
        {
            ChargeWallHit?.Invoke(point, normal);
        }
    }
}
