using System;
using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 코어 EmberKit(과 그 Kit을 돌리는 EmberKitDriver)로 채우는 IEmberKitView. 값은 읽을 때마다 Kit에서 읽는다. 규칙은 바꾸지 않는다.
    /// ChargePushed는 밀린 유닛의 오브젝트를 UnitLink.TryFind로 찾아 넘기고, ChargeWallHit은 EmberKitDriver.ChargeWallHit에서 유닛을 뺀 값이다.
    /// 이벤트는 첫 구독자가 생길 때 원래 이벤트에 붙고 마지막 구독자가 빠지면 떨어진다(CoreUnitView와 같다).
    /// </summary>
    public sealed class CoreEmberKitView : IEmberKitView
    {
        private readonly EmberKit kit;
        private readonly EmberKitDriver driver;
        private Action<Transform> chargePushed;
        private Action<Vector3, Vector3> chargeWallHit;

        public CoreEmberKitView(EmberKit kit, EmberKitDriver driver)
        {
            this.kit = kit ?? throw new ArgumentNullException(nameof(kit));
            this.driver = driver != null ? driver : throw new ArgumentNullException(nameof(driver));
        }

        public bool IsCharging => kit.IsCharging;

        public Vector3 ChargeDirection => kit.ChargeDirection.ToUnity();

        public bool IsHornCallCasting => kit.IsHornCallCasting;

        public bool IsHornCallActive => kit.IsHornCallActive;

        public int HornCallApplyCount => kit.HornCallApplyCount;

        public bool IsHornCallOnSelf => IsHornCallActive && Contains(kit.HornCallTargets, kit.Hero);

        public bool IsFrenzyActive => kit.Hero.Abilities.Get(AbilitySlot.Ultimate).IsActive;

        public float HornCallRadius => kit.Definition.HornCallRadius;

        public event Action<Transform> ChargePushed
        {
            add
            {
                if (value == null)
                {
                    return;
                }

                if (chargePushed == null)
                {
                    kit.ChargePushed += OnChargePushed;
                }

                chargePushed += value;
            }
            remove
            {
                if (chargePushed == null || value == null)
                {
                    return;
                }

                chargePushed -= value;
                if (chargePushed == null)
                {
                    kit.ChargePushed -= OnChargePushed;
                }
            }
        }

        public event Action<Vector3, Vector3> ChargeWallHit
        {
            add
            {
                if (value == null)
                {
                    return;
                }

                if (chargeWallHit == null)
                {
                    driver.ChargeWallHit += OnChargeWallHit;
                }

                chargeWallHit += value;
            }
            remove
            {
                if (chargeWallHit == null || value == null)
                {
                    return;
                }

                chargeWallHit -= value;
                if (chargeWallHit == null)
                {
                    driver.ChargeWallHit -= OnChargeWallHit;
                }
            }
        }

        private void OnChargePushed(Unit target, System.Numerics.Vector3 displacement)
        {
            if (chargePushed != null && UnitLink.TryFind(target, out var targetLink))
            {
                chargePushed.Invoke(targetLink.transform);
            }
        }

        private void OnChargeWallHit(Unit unit, Vector3 point, Vector3 normal)
        {
            chargeWallHit?.Invoke(point, normal);
        }

        private static bool Contains(IReadOnlyList<Hero> heroes, Hero hero)
        {
            for (var i = 0; i < heroes.Count; i++)
            {
                if (heroes[i] == hero)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
