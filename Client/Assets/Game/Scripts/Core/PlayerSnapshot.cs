namespace Game.Core
{
    /// <summary>
    /// 플레이어 캐릭터 하나의 상태를 서버에서 클라로 보내는 값(#194). 서버 쪽 캐릭터에서 꺼내(EmberPlayer.CaptureSnapshot) 클라 쪽의 같은 캐릭터에
    /// 적용한다(EmberPlayer.ApplySnapshot). default는 플레이어의 유닛이 없다는 뜻이다(아직 지정 전, 판에서 나감).
    /// 네트워크 직렬화가 공개 필드만 보므로 속성이 아니라 필드로 둔다.
    /// </summary>
    public readonly struct PlayerSnapshot
    {
        /// <summary>
        /// 이 캐릭터에 몇 번째로 이어진 유닛인지, 1부터. 0이면 유닛이 없다. 값이 달라지면 새 유닛이다(재시작).
        /// 그래서 쓰러진 채 재시작해도 부활로 보이지 않는다.
        /// </summary>
        public readonly int UnitSerial;

        public readonly UnitSnapshot Unit;
        public readonly int GaugeCurrent;

        /// <summary>궁극기 게이지 최대치. 스킬이 없으면 0.</summary>
        public readonly int GaugeMax;

        public bool HasUnit => UnitSerial != 0;

        public PlayerSnapshot(int unitSerial, UnitSnapshot unit, int gaugeCurrent, int gaugeMax)
        {
            UnitSerial = unitSerial;
            Unit = unit;
            GaugeCurrent = gaugeCurrent;
            GaugeMax = gaugeMax;
        }

        /// <summary>남은 무적 시간만 빼고 같은지. 서버 쪽은 이것이 false일 때만 보내면 된다.</summary>
        public bool EqualsExceptTime(PlayerSnapshot other)
        {
            return UnitSerial == other.UnitSerial && Unit.EqualsExceptTime(other.Unit)
                && GaugeCurrent == other.GaugeCurrent && GaugeMax == other.GaugeMax;
        }
    }
}
