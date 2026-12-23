using System;
using Game.Core;

namespace Game.Runtime
{
    /// <summary>
    /// 코어 Attack으로 채우는 IWeaponView. 값은 읽을 때마다 Attack에서 읽는다.
    /// ShotCount만은 만들 때 Attack.Fired를 듣고 센다(Attack은 지난 발 수를 들고 있지 않다). 구독은 떼지 않는다(뷰는 Attack마다 하나이고, Attack이 버려질 때 함께 버려진다).
    /// </summary>
    public sealed class CoreWeaponView : IWeaponView
    {
        private readonly Attack attack;

        public CoreWeaponView(Attack attack)
        {
            this.attack = attack ?? throw new ArgumentNullException(nameof(attack));
            attack.Fired += OnFired;
        }

        public bool IsReloading => attack.IsReloading;

        public float ReloadProgress => attack.ReloadProgress;

        public float CurrentSpread => attack.CurrentSpread;

        public int ShotCount { get; private set; }

        private void OnFired(Attack source)
        {
            ShotCount++;
        }
    }
}
