using Game.Core;
using Mirror;
using Vector3 = System.Numerics.Vector3;

namespace Game.Net
{
    /// <summary>
    /// 사격 보고, 그 결과, 무기 상태(#193)를 네트워크로 쓰고 읽는다. 값을 더하면 쓰기와 읽기를 같은 순서로 함께 고친다.
    /// 재장전은 번호와 동작만, 빗나간 발은 맞은 지점과 부위를 빼고 보낸다.
    /// </summary>
    public static class WeaponSerializer
    {
        public static void WriteWeaponReport(this NetworkWriter writer, WeaponReport value)
        {
            writer.WriteInt(value.Number);
            writer.WriteByte((byte)value.Action);
            if (value.Action != WeaponAction.Shot)
            {
                return;
            }

            WriteVector(writer, value.Origin);
            WriteVector(writer, value.Direction);
            writer.WriteBool(value.HasHit);
            if (value.HasHit)
            {
                WriteVector(writer, value.HitPoint);
                writer.WriteByte((byte)value.Zone);
            }
        }

        public static WeaponReport ReadWeaponReport(this NetworkReader reader)
        {
            var number = reader.ReadInt();
            var action = (WeaponAction)reader.ReadByte();
            if (action != WeaponAction.Shot)
            {
                return new WeaponReport(number, action);
            }

            var origin = ReadVector(reader);
            var direction = ReadVector(reader);
            return reader.ReadBool()
                ? new WeaponReport(number, action, origin, direction, true, ReadVector(reader), (HitZone)reader.ReadByte())
                : new WeaponReport(number, action, origin, direction);
        }

        public static void WriteWeaponVerdict(this NetworkWriter writer, WeaponVerdict value)
        {
            writer.WriteWeaponReport(value.Report);
            writer.WriteByte((byte)value.Outcome);
            if (value.Outcome == WeaponOutcome.Damaged)
            {
                writer.WriteInt(value.Damage);
                writer.WriteBool(value.Killed);
            }

            writer.WriteWeaponState(value.State);
        }

        public static WeaponVerdict ReadWeaponVerdict(this NetworkReader reader)
        {
            var report = reader.ReadWeaponReport();
            var outcome = (WeaponOutcome)reader.ReadByte();
            var damaged = outcome == WeaponOutcome.Damaged;
            var damage = damaged ? reader.ReadInt() : 0;
            var killed = damaged && reader.ReadBool();
            return new WeaponVerdict(report, outcome, damage, killed, reader.ReadWeaponState());
        }

        public static void WriteWeaponState(this NetworkWriter writer, WeaponState value)
        {
            writer.WriteInt(value.SettledNumber);
            writer.WriteInt(value.Ammo);
            writer.WriteBool(value.IsReloading);
            if (value.IsReloading)
            {
                writer.WriteFloat(value.ReloadProgress);
            }
        }

        public static WeaponState ReadWeaponState(this NetworkReader reader)
        {
            var settled = reader.ReadInt();
            var ammo = reader.ReadInt();
            return reader.ReadBool()
                ? new WeaponState(settled, ammo, true, reader.ReadFloat())
                : new WeaponState(settled, ammo);
        }

        // 확장 메서드로 두지 않는다. Mirror가 private 확장 메서드까지 등록하려다 실패해 이 어셈블리의 모든 값을 보내지 못하게 된다.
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
