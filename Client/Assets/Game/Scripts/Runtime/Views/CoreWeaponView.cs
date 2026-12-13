using System;
using Game.Core;

namespace Game.Runtime
{
    /// <summary>코어 Attack으로 채우는 IWeaponView. 값은 읽을 때마다 Attack에서 읽는다.</summary>
    public sealed class CoreWeaponView : IWeaponView
    {
        private readonly Attack attack;

        public CoreWeaponView(Attack attack)
        {
            this.attack = attack ?? throw new ArgumentNullException(nameof(attack));
        }

        public bool IsReloading => attack.IsReloading;

        public float CurrentSpread => attack.CurrentSpread;
    }
}
