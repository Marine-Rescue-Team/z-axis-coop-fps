using Game.Core;
using Mirror;

namespace Game.Net
{
    /// <summary>플레이어 상태(PlayerSnapshot, #194)를 네트워크로 쓰고 읽는다. 값을 더하면 쓰기와 읽기를 같은 순서로 함께 고친다.</summary>
    public static class PlayerSnapshotSerializer
    {
        public static void WritePlayerSnapshot(this NetworkWriter writer, PlayerSnapshot value)
        {
            writer.WriteInt(value.UnitSerial);
            if (!value.HasUnit)
            {
                return;
            }

            writer.WriteInt(value.GaugeCurrent);
            writer.WriteInt(value.GaugeMax);
            writer.WriteUnitSnapshot(value.Unit);
        }

        public static PlayerSnapshot ReadPlayerSnapshot(this NetworkReader reader)
        {
            var serial = reader.ReadInt();
            if (serial == 0)
            {
                return default;
            }

            var gaugeCurrent = reader.ReadInt();
            var gaugeMax = reader.ReadInt();
            return new PlayerSnapshot(serial, reader.ReadUnitSnapshot(), gaugeCurrent, gaugeMax);
        }
    }
}
