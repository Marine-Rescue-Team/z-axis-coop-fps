using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Game.Runtime;
using Mirror;
using UnityEngine;

namespace Game.Net
{
    /// <summary>지형 장치 하나의 상태. 시각은 서버의 NetworkTime.localTime이다.</summary>
    public struct DeviceState
    {
        public byte Phase;
        public double StartedAt;
        public int Health;
    }

    /// <summary>
    /// 서버의 지형 장치(고드름 #359, 컨베이어 #360)를 모든 클라에 보인다. MatchSync 프리팹에 함께 있어 방마다 하나다.
    /// 맵 물체에 네트워크 오브젝트를 두지 않고, 같은 씬을 연 서버와 클라가 같은 순서로 세어 맞춘다(MapSync와 같은 방식).
    /// 단계가 시작된 시각을 보내므로 늦게 받은 PC도 같은 만큼 진행된 모습을 보인다. 총알이 맞은 장치는 MapSync의 번호로 가리킨다.
    /// </summary>
    public sealed class DeviceSync : NetworkBehaviour
    {
        private readonly SyncList<DeviceState> states = new SyncList<DeviceState>();
        // 서버와 클라가 같은 장치에 같은 번호를 매겼는지 견주는 값.
        [SyncVar] private int mapHash;

        private readonly List<ITerrainDevice> devices = new List<ITerrainDevice>();

        public override void OnStartServer()
        {
            mapHash = Collect();
            foreach (var device in devices)
            {
                states.Add(Capture(device));
                device.Changed += OnDeviceChanged;
            }
        }

        public override void OnStopServer()
        {
            foreach (var device in devices)
            {
                device.Changed -= OnDeviceChanged;
            }
        }

        public override void OnStartClient()
        {
            if (isServer)
            {
                return;
            }

            if (Collect() != mapHash || devices.Count != states.Count)
            {
                Debug.LogError($"[Room] 맵이 서버와 달라 지형 장치를 맞출 수 없다. 서버 {states.Count}개, 이 PC {devices.Count}개.");
                return;
            }

            for (var i = 0; i < devices.Count; i++)
            {
                Apply(i, states[i]);
            }

            states.OnSet += OnStateSet;
        }

        public override void OnStopClient()
        {
            states.OnSet -= OnStateSet;
        }

        private void OnDeviceChanged(ITerrainDevice device)
        {
            states[devices.IndexOf(device)] = Capture(device);
        }

        private void OnStateSet(int index, DeviceState old)
        {
            Apply(index, states[index]);
        }

        // 보낸 순간까지 흐른 시간만 센다. 접속 직후에는 NetworkTime.time이 아직 맞지 않는다(RoundSync와 같다).
        private void Apply(int index, DeviceState state)
        {
            var elapsed = Math.Max(0d, NetworkClient.connection.remoteTimeStamp - state.StartedAt);
            devices[index].Apply(new TerrainDeviceState(state.Phase, (float)elapsed, state.Health));
        }

        private static DeviceState Capture(ITerrainDevice device)
        {
            var state = device.Capture();
            return new DeviceState
            {
                Phase = state.Phase, StartedAt = NetworkTime.localTime - state.Elapsed, Health = state.Health,
            };
        }

        private int Collect()
        {
            devices.Clear();
            var names = new StringBuilder();
            foreach (var root in gameObject.scene.GetRootGameObjects().OrderBy(item => item.name, StringComparer.Ordinal))
            {
                foreach (var device in root.GetComponentsInChildren<ITerrainDevice>(true))
                {
                    devices.Add(device);
                    names.Append(root.name).Append('/').Append(((Component)device).name).Append(';');
                }
            }

            return names.ToString().GetStableHashCode();
        }
    }
}
