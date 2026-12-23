using System;
using System.Numerics;

namespace Game.Core
{
    /// <summary>스킬 한 칸의 지속과 재사용 대기(#195). 남은 시간은 꺼낸 순간의 값이고, 받은 쪽이 스스로 줄인다.</summary>
    public readonly struct AbilitySnapshot
    {
        public readonly bool Active;
        public readonly float ActiveRemaining;
        public readonly float CooldownRemaining;

        public AbilitySnapshot(bool active, float activeRemaining, float cooldownRemaining)
        {
            Active = active;
            ActiveRemaining = activeRemaining;
            CooldownRemaining = cooldownRemaining;
        }

        /// <summary>deltaTime초 뒤의 값. 지속이 끝나도 Active는 그대로다. 끝났다는 것은 권한 쪽이 알린다.</summary>
        public AbilitySnapshot After(float deltaTime)
        {
            return Active
                ? new AbilitySnapshot(true, Math.Max(0f, ActiveRemaining - deltaTime), CooldownRemaining)
                : new AbilitySnapshot(false, 0f, Math.Max(0f, CooldownRemaining - deltaTime));
        }

        /// <summary>남은 시간이 흐른 것만 다른지. 재사용 대기가 끝난 것은 다른 것으로 본다.</summary>
        public bool EqualsExceptTime(AbilitySnapshot other)
        {
            return Active == other.Active && CooldownRemaining > 0f == other.CooldownRemaining > 0f;
        }
    }

    /// <summary>
    /// 엠버 스킬의 상태를 서버에서 클라로 보내는 값(#195). 서버 쪽 캐릭터에서 꺼내(EmberPlayer.CaptureSkills) 클라 쪽의 같은 캐릭터에
    /// 적용한다(EmberPlayer.ApplySkills). 클라는 이 값으로 표시, HUD, 이동 배율, 무기 배율을 맞추고, 내 캐릭터면 돌진 이동을 한다.
    /// 이름, 재사용 대기 전체 시간, 돌진 속도, 호령 반경은 두 쪽이 같은 에셋(EmberKitAsset)에서 읽으므로 보내지 않는다.
    /// 네트워크 직렬화가 공개 필드만 보므로 속성이 아니라 필드로 둔다.
    /// </summary>
    public readonly struct EmberKitSnapshot
    {
        /// <summary>몇 번째 유닛의 스킬인지(PlayerSnapshot.UnitSerial). 0이면 스킬이 없다.</summary>
        public readonly int UnitSerial;

        /// <summary>뿔 들이받기. Active면 돌진 중이다.</summary>
        public readonly AbilitySnapshot Skill1;

        /// <summary>방울 호령.</summary>
        public readonly AbilitySnapshot Skill2;

        /// <summary>붉은 코 폭주. Active면 폭주 중이다.</summary>
        public readonly AbilitySnapshot Ultimate;

        public readonly float SharedGapRemaining;

        /// <summary>돌진한 횟수. 끝나고 다시 쓴 돌진을 알아보는 데 쓴다.</summary>
        public readonly int ChargeCount;

        /// <summary>돌진 이동이 시작됐는지. 캐릭터를 옮기는 PC가 시작을 알리기 전에는 false다(EmberKit.IsChargeBegun).</summary>
        public readonly bool ChargeBegun;

        /// <summary>돌진 방향. 길이 1인 수평 벡터.</summary>
        public readonly Vector3 ChargeDirection;

        public readonly bool HornCallCasting;
        public readonly bool HornCallActive;
        public readonly bool HornCallOnSelf;

        /// <summary>방울 호령 효과를 건 횟수(EmberKit.HornCallApplyCount).</summary>
        public readonly int HornCallApplyCount;

        /// <summary>지금 걸린 배율. 남이 건 방울 호령까지 모두 곱한 값이다.</summary>
        public readonly float MoveSpeedMultiplier;

        public readonly float ReloadSpeedMultiplier;
        public readonly float FireRateMultiplier;
        public readonly float DamageMultiplier;

        /// <summary>쏴도 탄을 쓰지 않는지.</summary>
        public readonly bool AmmoFree;

        /// <summary>
        /// 캐릭터를 조종하는 PC의 요청(SkillReport.Number)을 몇 번까지 처리했는지(#298). 거절한 것도 처리한 것이다.
        /// 그 PC는 이 번호까지의 예측을 버리고 이 값을 따른다. 그래서 거절된 요청은 저절로 되돌아간다.
        /// </summary>
        public readonly int SettledRequest;

        public bool HasKit => UnitSerial != 0;

        public EmberKitSnapshot(int unitSerial, AbilitySnapshot skill1, AbilitySnapshot skill2, AbilitySnapshot ultimate,
            float sharedGapRemaining, int chargeCount, bool chargeBegun, Vector3 chargeDirection, bool hornCallCasting,
            bool hornCallActive, bool hornCallOnSelf, int hornCallApplyCount, float moveSpeedMultiplier,
            float reloadSpeedMultiplier, float fireRateMultiplier, float damageMultiplier, bool ammoFree, int settledRequest)
        {
            UnitSerial = unitSerial;
            Skill1 = skill1;
            Skill2 = skill2;
            Ultimate = ultimate;
            SharedGapRemaining = sharedGapRemaining;
            ChargeCount = chargeCount;
            ChargeBegun = chargeBegun;
            ChargeDirection = chargeDirection;
            HornCallCasting = hornCallCasting;
            HornCallActive = hornCallActive;
            HornCallOnSelf = hornCallOnSelf;
            HornCallApplyCount = hornCallApplyCount;
            MoveSpeedMultiplier = moveSpeedMultiplier;
            ReloadSpeedMultiplier = reloadSpeedMultiplier;
            FireRateMultiplier = fireRateMultiplier;
            DamageMultiplier = damageMultiplier;
            AmmoFree = ammoFree;
            SettledRequest = settledRequest;
        }

        /// <summary>deltaTime초 뒤의 값. 남은 시간만 줄인다.</summary>
        public EmberKitSnapshot After(float deltaTime)
        {
            return new EmberKitSnapshot(UnitSerial, Skill1.After(deltaTime), Skill2.After(deltaTime), Ultimate.After(deltaTime),
                Math.Max(0f, SharedGapRemaining - deltaTime), ChargeCount, ChargeBegun, ChargeDirection, HornCallCasting,
                HornCallActive, HornCallOnSelf, HornCallApplyCount, MoveSpeedMultiplier, ReloadSpeedMultiplier,
                FireRateMultiplier, DamageMultiplier, AmmoFree, SettledRequest);
        }

        /// <summary>흐른 시간만 빼고 같은지. 서버 쪽은 마지막으로 보낸 값과 견줘 이것이 false일 때만 보내면 된다.</summary>
        public bool EqualsExceptTime(EmberKitSnapshot other)
        {
            return UnitSerial == other.UnitSerial && Skill1.EqualsExceptTime(other.Skill1)
                && Skill2.EqualsExceptTime(other.Skill2) && Ultimate.EqualsExceptTime(other.Ultimate)
                && SharedGapRemaining > 0f == other.SharedGapRemaining > 0f
                && ChargeCount == other.ChargeCount && ChargeBegun == other.ChargeBegun
                && ChargeDirection == other.ChargeDirection && HornCallCasting == other.HornCallCasting
                && HornCallActive == other.HornCallActive && HornCallOnSelf == other.HornCallOnSelf
                && HornCallApplyCount == other.HornCallApplyCount && MoveSpeedMultiplier == other.MoveSpeedMultiplier
                && ReloadSpeedMultiplier == other.ReloadSpeedMultiplier && FireRateMultiplier == other.FireRateMultiplier
                && DamageMultiplier == other.DamageMultiplier && AmmoFree == other.AmmoFree
                && SettledRequest == other.SettledRequest;
        }
    }
}
