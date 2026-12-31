using Game.Core;
using Mirror;

namespace Game.Net
{
    /// <summary>유닛 상태(UnitSnapshot, #194)를 네트워크로 쓰고 읽는다. 플레이어와 적이 함께 쓴다. 값을 더하면 쓰기와 읽기를 같은 순서로 함께 고친다.</summary>
    public static class UnitSnapshotSerializer
    {
        public static void WriteUnitSnapshot(this NetworkWriter writer, UnitSnapshot value)
        {
            writer.WriteInt(value.Health);
            writer.WriteInt(value.MaxHealth);
            writer.WriteByte((byte)value.State);
            writer.WriteFloat(value.InvincibleRemaining);
            writer.WriteFloat(value.DownedDirection.X);
            writer.WriteFloat(value.DownedDirection.Y);
            writer.WriteFloat(value.DownedDirection.Z);
            writer.WriteBool(value.Removed);
            writer.WriteFloat(value.StunRemaining);
            writer.WriteInt(value.StunCount);
        }

        public static UnitSnapshot ReadUnitSnapshot(this NetworkReader reader)
        {
            var health = reader.ReadInt();
            var maxHealth = reader.ReadInt();
            var state = (UnitLifeState)reader.ReadByte();
            var invincible = reader.ReadFloat();
            var direction = new System.Numerics.Vector3(reader.ReadFloat(), reader.ReadFloat(), reader.ReadFloat());
            return new UnitSnapshot(health, maxHealth, state, invincible, direction, reader.ReadBool(),
                reader.ReadFloat(), reader.ReadInt());
        }
    }
}
