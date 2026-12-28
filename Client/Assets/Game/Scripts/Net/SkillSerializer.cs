using System.Numerics;
using Game.Core;
using Mirror;

namespace Game.Net
{
    /// <summary>스킬 상태, 보고, 한 번뿐인 표시(#195)를 네트워크로 쓰고 읽는다. 값을 더하면 쓰기와 읽기를 같은 순서로 함께 고친다.</summary>
    public static class SkillSerializer
    {
        public static void WriteEmberKitSnapshot(this NetworkWriter writer, EmberKitSnapshot value)
        {
            writer.WriteInt(value.UnitSerial);
            if (!value.HasKit)
            {
                return;
            }

            WriteAbility(writer, value.Skill1);
            WriteAbility(writer, value.Skill2);
            WriteAbility(writer, value.Ultimate);
            writer.WriteFloat(value.SharedGapRemaining);
            writer.WriteInt(value.ChargeCount);
            writer.WriteBool(value.ChargeBegun);
            WriteVector(writer, value.ChargeDirection);
            writer.WriteBool(value.HornCallCasting);
            writer.WriteBool(value.HornCallActive);
            writer.WriteBool(value.HornCallOnSelf);
            writer.WriteInt(value.HornCallApplyCount);
            writer.WriteFloat(value.MoveSpeedMultiplier);
            writer.WriteFloat(value.ReloadSpeedMultiplier);
            writer.WriteFloat(value.FireRateMultiplier);
            writer.WriteFloat(value.DamageMultiplier);
            writer.WriteBool(value.AmmoFree);
            writer.WriteInt(value.SettledRequest);
        }

        public static EmberKitSnapshot ReadEmberKitSnapshot(this NetworkReader reader)
        {
            var serial = reader.ReadInt();
            if (serial == 0)
            {
                return default;
            }

            // 인자는 적힌 순서대로 계산되므로 쓴 순서와 같다.
            return new EmberKitSnapshot(serial, ReadAbility(reader), ReadAbility(reader), ReadAbility(reader),
                sharedGapRemaining: reader.ReadFloat(),
                chargeCount: reader.ReadInt(),
                chargeBegun: reader.ReadBool(),
                chargeDirection: ReadVector(reader),
                hornCallCasting: reader.ReadBool(),
                hornCallActive: reader.ReadBool(),
                hornCallOnSelf: reader.ReadBool(),
                hornCallApplyCount: reader.ReadInt(),
                moveSpeedMultiplier: reader.ReadFloat(),
                reloadSpeedMultiplier: reader.ReadFloat(),
                fireRateMultiplier: reader.ReadFloat(),
                damageMultiplier: reader.ReadFloat(),
                ammoFree: reader.ReadBool(),
                settledRequest: reader.ReadInt());
        }

        public static void WriteSkillReport(this NetworkWriter writer, SkillReport value)
        {
            writer.WriteByte((byte)value.Action);
            WriteVector(writer, value.Vector);
            WriteVector(writer, value.Normal);
            writer.WriteInt(value.Number);
            writer.WriteInt(value.UnitSerial);
        }

        public static SkillReport ReadSkillReport(this NetworkReader reader)
        {
            return new SkillReport((SkillAction)reader.ReadByte(), ReadVector(reader), ReadVector(reader),
                number: reader.ReadInt(),
                unitSerial: reader.ReadInt());
        }

        public static void WriteSkillEvent(this NetworkWriter writer, SkillEvent value)
        {
            writer.WriteByte((byte)value.Effect);
            WriteVector(writer, value.Point);
            WriteVector(writer, value.Normal);
        }

        public static SkillEvent ReadSkillEvent(this NetworkReader reader)
        {
            return new SkillEvent((SkillEffect)reader.ReadByte(), ReadVector(reader), ReadVector(reader));
        }

        private static void WriteAbility(NetworkWriter writer, AbilitySnapshot value)
        {
            writer.WriteBool(value.Active);
            writer.WriteFloat(value.ActiveRemaining);
            writer.WriteFloat(value.CooldownRemaining);
        }

        private static AbilitySnapshot ReadAbility(NetworkReader reader)
        {
            return new AbilitySnapshot(reader.ReadBool(), reader.ReadFloat(), reader.ReadFloat());
        }

        private static void WriteVector(NetworkWriter writer, Vector3 value)
        {
            writer.WriteFloat(value.X);
            writer.WriteFloat(value.Y);
            writer.WriteFloat(value.Z);
        }

        private static Vector3 ReadVector(NetworkReader reader)
        {
            return new Vector3(reader.ReadFloat(), reader.ReadFloat(), reader.ReadFloat());
        }
    }
}
