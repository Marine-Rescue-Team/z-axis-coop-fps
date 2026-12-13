namespace Game.Core
{
    /// <summary>한 번의 피해. 가해자는 없을 수 있다(환경 피해 등). 종류는 반드시 정한다.</summary>
    public readonly struct DamageInfo
    {
        public readonly int Amount;
        public readonly DamageKind Kind;
        public readonly Unit Attacker;

        public DamageInfo(int amount, DamageKind kind, Unit attacker = null)
        {
            Amount = amount;
            Kind = kind;
            Attacker = attacker;
        }
    }
}
