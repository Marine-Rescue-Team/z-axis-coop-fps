using System;

namespace Game.Runtime
{
    /// <summary>지형 장치 하나의 상태. 단계의 뜻은 장치마다 다르다(IcicleState, ConveyorState).</summary>
    public readonly struct TerrainDeviceState
    {
        public readonly byte Phase;

        /// <summary>이 단계가 시작된 뒤 흐른 초.</summary>
        public readonly float Elapsed;

        public readonly int Health;

        public TerrainDeviceState(byte phase, float elapsed, int health)
        {
            Phase = phase;
            Elapsed = elapsed;
            Health = health;
        }
    }

    /// <summary>
    /// 맵에 놓인 지형 장치(고드름, 컨베이어). 총알로 맞힐 수 있다. 규칙은 서버에서만 돌고, 네트워크(DeviceSync)가 상태가 바뀔 때마다
    /// Capture한 값을 다른 PC의 같은 장치에 Apply한다. 장치는 네트워크를 모른다.
    /// </summary>
    public interface ITerrainDevice : IDamageableSource
    {
        /// <summary>단계나 체력이 바뀌었다.</summary>
        event Action<ITerrainDevice> Changed;

        TerrainDeviceState Capture();

        /// <summary>클라: 서버의 상태를 받는다. 그 뒤로 이 장치는 스스로 단계를 바꾸지 않는다.</summary>
        void Apply(TerrainDeviceState state);
    }
}
