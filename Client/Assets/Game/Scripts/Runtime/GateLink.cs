using System;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 오브젝트 하나와 코어 Gate(거점, 창고 문) 하나를 잇는다. 이 오브젝트의 콜라이더(자식 포함)를 맞히면 그 Gate가 피해 대상이다.
    /// Gate를 만들지는 않는다. 판을 만드는 쪽(MatchRunner)이 새 판마다 Bind한다.
    /// 플레이어가 쏘면 같은 팀이라 코어가 SameTeam으로 거른다. 적의 공격은 이걸 통해 Gate에 피해를 준다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GateLink : MonoBehaviour, IDamageableSource
    {
        /// <summary>연결된 거점. 연결 전·해제 후 null.</summary>
        public Gate Gate { get; private set; }

        /// <summary>표시 코드(피드백)가 보는 연결된 거점의 읽기 전용 상태. 연결 전·해제 후 null. Bind마다 새로 만들어진다(Bound 전에).</summary>
        public IGateView View { get; private set; }

        /// <summary>피해 대상. 연결된 거점과 같다.</summary>
        public IDamageable Damageable => Gate;

        /// <summary>Bind 직후(같은 Gate를 다시 Bind해도). 표시(GateFeedback)가 이걸 듣고 새 거점에 붙는다.</summary>
        public event Action<GateLink> Bound;

        /// <summary>Unbind 직후. 연결돼 있었을 때만 올린다. 듣는 쪽은 이미 Gate가 null인 상태를 본다.</summary>
        public event Action<GateLink> Unbound;

        /// <summary>연결한다. 이미 다른 Gate에 연결돼 있으면 바꾼다(이때 Unbound는 올리지 않고 Bound만 올린다).</summary>
        public void Bind(Gate gate)
        {
            Gate = gate ?? throw new ArgumentNullException(nameof(gate));
            View = new CoreGateView(gate);
            Bound?.Invoke(this);
        }

        /// <summary>연결을 푼다. 연결돼 있지 않으면 아무 일도 하지 않는다.</summary>
        public void Unbind()
        {
            if (Gate == null)
            {
                return;
            }

            Gate = null;
            View = null;
            Unbound?.Invoke(this);
        }
    }
}
