using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Game.Core;
using Game.Runtime;
using Mirror;
using UnityEngine;

namespace Game.Net
{
    /// <summary>
    /// 서버의 거점과 파괴 가능한 상자를 모든 클라에 보인다(#200). MatchSync 프리팹에 함께 있어 방마다 하나다. 체력, 부서짐, 재생성은 서버에서만 센다.
    /// <para>
    /// 맵 물체에 네트워크 오브젝트를 두지 않고, 같은 씬을 연 서버와 클라가 같은 순서로 매긴 번호로 가리킨다.
    /// 새로 생김(새 판, 재생성), 피해, 부서짐을 일어날 때마다 순서대로 보내므로(Reliable) 한 프레임에 여러 번 바뀌어도 그대로 되풀이된다.
    /// 접속한 순간의 상태는 생성 데이터로 보낸다.
    /// </para>
    /// 서버와 클라의 맵이 다르면 오류를 남기고 그 클라에서는 맵 물체를 맞추지 않는다.
    /// </summary>
    public sealed class MapSync : NetworkBehaviour
    {
        // 이 씬의 거점, 상자, 지형 장치. 번호는 이 순서로 1부터다. 지형 장치는 번호만 매기고 상태는 DeviceSync가 보낸다.
        private readonly List<Component> objects = new List<Component>();

        // 서버와 클라가 같은 물체에 같은 번호를 매겼는지 견주는 값.
        private int mapHash;

        // 클라: MatchViews.Base에 넣은 뷰.
        private IGateView baseView;

        /// <summary>이 거점이나 상자의 번호. 서버와 클라 모두에서 쓴다. 맵 물체가 아니면 false.</summary>
        public bool TryGetId(Component target, out ushort id)
        {
            id = (ushort)(objects.FindIndex(item => item != null && item.gameObject == target.gameObject) + 1);
            return id != 0;
        }

        /// <summary>번호로 거점(GateLink)이나 상자(DestructibleLink)를 찾는다. 없는 번호면 false.</summary>
        public bool TryGet(ushort id, out Component target)
        {
            target = id > 0 && id <= objects.Count ? objects[id - 1] : null;
            return target != null;
        }

        // ---- 서버 ----

        public override void OnStartServer()
        {
            Collect();
            foreach (var item in objects)
            {
                if (item is GateLink gate)
                {
                    gate.Bound += OnGateBound;
                    Watch(gate.Gate);
                }
                else if (item is DestructibleLink crate)
                {
                    crate.Bound += OnCrateBound;
                    Watch(crate.Destructible);
                }
            }
        }

        public override void OnStopServer()
        {
            foreach (var item in objects)
            {
                if (item is GateLink gate)
                {
                    gate.Bound -= OnGateBound;
                    if (gate.Gate != null)
                    {
                        gate.Gate.Damaged -= OnGateDamaged;
                    }
                }
                else if (item is DestructibleLink crate)
                {
                    crate.Bound -= OnCrateBound;
                    if (crate.Destructible != null)
                    {
                        crate.Destructible.Damaged -= OnCrateDamaged;
                        crate.Destructible.Broken -= OnCrateBroken;
                    }
                }
            }
        }

        public override void OnSerialize(NetworkWriter writer, bool initialState)
        {
            base.OnSerialize(writer, initialState);
            if (!initialState)
            {
                return;
            }

            writer.WriteInt(mapHash);
            writer.WriteInt(objects.Count);
            foreach (var item in objects)
            {
                var (max, health) = StateOf(item);
                writer.WriteInt(max);
                writer.WriteInt(health);
            }
        }

        private void OnGateBound(GateLink link)
        {
            Watch(link.Gate);
            SendBound(link);
        }

        private void OnCrateBound(DestructibleLink link)
        {
            Watch(link.Destructible);
            SendBound(link);
        }

        private void Watch(Gate gate)
        {
            if (gate != null)
            {
                gate.Damaged += OnGateDamaged;
            }
        }

        private void Watch(Destructible crate)
        {
            if (crate != null)
            {
                crate.Damaged += OnCrateDamaged;
                crate.Broken += OnCrateBroken;
            }
        }

        private void SendBound(Component link)
        {
            TryGetId(link, out var id);
            var (max, health) = StateOf(link);
            RpcBound(id, max, health);
        }

        private void OnGateDamaged(Gate gate, DamageInfo damage)
        {
            if (TryGetBoundId(gate, out var id))
            {
                RpcDamaged(id, gate.CurrentDurability);
            }
        }

        private void OnCrateDamaged(Destructible crate, DamageInfo damage)
        {
            if (TryGetBoundId(crate, out var id))
            {
                RpcDamaged(id, crate.CurrentHealth);
            }
        }

        private void OnCrateBroken(Destructible crate)
        {
            if (TryGetBoundId(crate, out var id))
            {
                RpcBroken(id);
            }
        }

        // 지금 이어져 있는 것만 찾는다. 이미 새것으로 바뀐 옛 거점이나 상자에 생긴 일은 보내지 않는다.
        private bool TryGetBoundId(IDamageable target, out ushort id)
        {
            id = (ushort)(objects.FindIndex(item =>
                item != null && ReferenceEquals(((IDamageableSource)item).Damageable, target)) + 1);
            return id != 0;
        }

        // 아직 판이 시작되지 않아 이어지지 않았으면 (0, 0).
        private static (int Max, int Health) StateOf(Component link)
        {
            return link switch
            {
                GateLink { Gate: not null } gate => (gate.Gate.MaxDurability, gate.Gate.CurrentDurability),
                DestructibleLink { Destructible: not null } crate => (crate.Destructible.MaxHealth, crate.Destructible.CurrentHealth),
                _ => (0, 0),
            };
        }

        // ---- 클라 ----

        public override void OnDeserialize(NetworkReader reader, bool initialState)
        {
            base.OnDeserialize(reader, initialState);
            if (!initialState)
            {
                return;
            }

            Collect();
            var serverHash = reader.ReadInt();
            var count = reader.ReadInt();
            if (serverHash != mapHash || count != objects.Count)
            {
                Debug.LogError($"[Room] 맵이 서버와 달라 거점과 상자를 맞출 수 없다. 서버 {count}개, 이 PC {objects.Count}개.");
                objects.Clear();
            }

            for (var id = 1; id <= count; id++)
            {
                var max = reader.ReadInt();
                var health = reader.ReadInt();
                if (max > 0)
                {
                    ApplyBound((ushort)id, max, health);
                }
            }
        }

        public override void OnStopClient()
        {
            ClearBaseView();
        }

        private void OnDestroy()
        {
            ClearBaseView();
        }

        [ClientRpc]
        private void RpcBound(ushort id, int max, int health)
        {
            ApplyBound(id, max, health);
        }

        [ClientRpc]
        private void RpcDamaged(ushort id, int health)
        {
            if (!TryGet(id, out var target))
            {
                return;
            }

            if (target is GateLink gate)
            {
                gate.Gate?.TakeDamage(new DamageInfo(gate.Gate.CurrentDurability - health, DamageKind.NormalAttack));
            }
            else if (target is DestructibleLink crate)
            {
                crate.ApplyHealth(health);
            }
        }

        [ClientRpc]
        private void RpcBroken(ushort id)
        {
            if (TryGet(id, out var target) && target is DestructibleLink crate)
            {
                crate.ApplyBroken();
            }
        }

        // 클라의 거점과 상자는 받은 값을 되풀이하는 사본이다. 잇기 전에 체력을 맞추므로 지난 피해의 표시는 나오지 않는다.
        private void ApplyBound(ushort id, int max, int health)
        {
            if (!TryGet(id, out var target))
            {
                return;
            }

            if (target is GateLink link)
            {
                var gate = new Gate(Team.Player, max);
                gate.TakeDamage(new DamageInfo(max - health, DamageKind.NormalAttack));
                link.Bind(gate);
                baseView = link.View;
                MatchViews.Base = baseView;
            }
            else if (target is DestructibleLink crate)
            {
                crate.BindReplica(max, health);
            }
        }

        private void ClearBaseView()
        {
            if (baseView != null && ReferenceEquals(MatchViews.Base, baseView))
            {
                MatchViews.Base = null;
            }

            baseView = null;
        }

        // ---- 번호 ----

        // 루트는 실행 중에 늘고 줄며 순서가 바뀔 수 있어 이름순으로, 그 아래는 계층 순서로 센다. 꺼져 있는 물체도 센다.
        private void Collect()
        {
            objects.Clear();
            var names = new StringBuilder();
            foreach (var root in gameObject.scene.GetRootGameObjects().OrderBy(item => item.name, StringComparer.Ordinal))
            {
                foreach (var source in root.GetComponentsInChildren<IDamageableSource>(true))
                {
                    if (source is GateLink || source is DestructibleLink || source is ITerrainDevice)
                    {
                        var link = (Component)source;
                        objects.Add(link);
                        names.Append(root.name).Append('/').Append(link.name).Append(link.GetType().Name).Append(';');
                    }
                }
            }

            mapHash = names.ToString().GetStableHashCode();
        }
    }
}
