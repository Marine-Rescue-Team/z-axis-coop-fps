using System;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 서버가 보낸 값(EmberKitSnapshot)으로 채우는 IEmberKitView(#195). EmberKit을 돌리지 않는다. 남은 시간은 받은 뒤 스스로 줄인다(Tick).
    /// 유닛이 바뀌면 새로 만든다. 처음 받은 값에 이미 켜져 있던 것은 표시 코드가 기준으로만 삼아 시작 연출을 다시 틀지 않는다.
    /// <para>
    /// 예측(#298): 내 캐릭터가 스킬을 쓰면 Predict로 그 자리를 "누른 순간부터 흐르는 시간"으로 바꿔 보인다. 서버가 그 요청을 처리한 값
    /// (SettledRequest)이 오기 전에는 받은 값을 보지 않고, 온 뒤에도 서버의 그 스킬이 켜져 있는 동안은 내 시간을 이어 간다. 서버는 요청을
    /// 늦게 받은 만큼 늦게 끝나므로 받은 값으로 바꾸면 되감긴다. 서버의 스킬이 꺼져 있으면(끝났거나 거절됨) 예측을 버리고 받은 값을 따른다.
    /// 방울 호령이 누구에게 걸렸는지와 배율은 예측하지 않는다.
    /// </para>
    /// </summary>
    public sealed class ReplicaEmberKitView : IEmberKitView
    {
        /// <summary>답을 기다리는 최대 시간, 초. 접속이 끊겨 답이 오지 않아도 예측한 표시가 남지 않게 한다.</summary>
        internal const float MaxWait = 3f;

        private readonly ReplicaCharge ownCharge;
        private readonly Prediction[] predictions = new Prediction[3];
        private int hornCallCountBefore;

        /// <param name="ownCharge">이 PC가 캐릭터를 옮길 때의 돌진.</param>
        internal ReplicaEmberKitView(EmberKitSnapshot state, EmberKitDefinition definition, ReplicaCharge ownCharge)
        {
            this.ownCharge = ownCharge;
            State = state;
            Definition = definition;
        }

        /// <summary>마지막으로 받은 값에서 남은 시간을 줄인 것. 예측은 들어 있지 않다.</summary>
        public EmberKitSnapshot State { get; private set; }

        /// <summary>이 PC의 에셋에서 읽은 수치(지속·재사용 대기의 전체 시간, 돌진 속도, 호령 반경).</summary>
        public EmberKitDefinition Definition { get; }

        /// <summary>이 PC가 이 캐릭터를 옮기는지. 그러면 돌진은 서버의 값이 아니라 실제로 옮기고 있는 동안이다.</summary>
        internal bool IsMovedHere { get; set; }

        /// <summary>
        /// 돌진 중인지. 남의 캐릭터는 그 PC가 이동을 시작한 뒤부터다. 서버가 허락한 순간부터 보이면 제자리에서 돌진 동작을 먼저 한다.
        /// </summary>
        public bool IsCharging => IsMovedHere ? ownCharge.IsCharging : State.Skill1.Active && State.ChargeBegun;

        public Vector3 ChargeDirection => (IsMovedHere ? ownCharge.ChargeDirection : State.ChargeDirection).ToUnity();

        public bool IsHornCallCasting => IsHornCallPredicted
            ? predictions[(int)AbilitySlot.Skill2].Elapsed < Definition.HornCallWindUp
            : State.HornCallCasting;

        public bool IsHornCallActive => State.HornCallActive || IsHornCallStruck;

        public int HornCallApplyCount => State.HornCallApplyCount + (IsHornCallStruck ? 1 : 0);

        public bool IsHornCallOnSelf => State.HornCallOnSelf;

        public bool IsFrenzyActive => AbilityOf(AbilitySlot.Ultimate).Active;

        public float HornCallRadius => Definition.HornCallRadius;

        /// <summary>
        /// 연사 배율과 탄 소모 없음. 내가 쓴 폭주는 시작과 끝을 내 시간으로 맞춘다. 서버도 내 요청과 사격을 같은 만큼 늦게 받으므로,
        /// 내 시간으로 세어야 같은 발이 양쪽에서 공짜가 되고 탄 수가 튀지 않는다.
        /// </summary>
        public float FireRateMultiplier => IsFrenzyActive == State.Ultimate.Active ? State.FireRateMultiplier
            : IsFrenzyActive ? State.FireRateMultiplier * Definition.FrenzyFireRateMultiplier
            : State.FireRateMultiplier / Definition.FrenzyFireRateMultiplier;

        public bool AmmoFree => IsFrenzyActive == State.Ultimate.Active ? State.AmmoFree : IsFrenzyActive;

        public float SharedGapRemaining
        {
            get
            {
                var remaining = State.SharedGapRemaining;
                foreach (var prediction in predictions)
                {
                    if (prediction.Number != 0)
                    {
                        remaining = Mathf.Max(remaining, Definition.SharedGap - prediction.Elapsed);
                    }
                }

                return remaining;
            }
        }

        public event Action<Transform> ChargePushed;

        public event Action<Vector3, Vector3> ChargeWallHit;

        /// <summary>그 자리의 지금 사용 중·대기. 내가 쓴 스킬이면 누른 순간부터 센 값이다.</summary>
        public AbilitySnapshot AbilityOf(AbilitySlot slot)
        {
            var prediction = predictions[(int)slot];
            if (prediction.Number == 0)
            {
                return ServerAbility(slot);
            }

            var definition = DefinitionOf(slot);
            return prediction.IsEnded
                ? new AbilitySnapshot(false, 0f, Mathf.Max(0f, definition.Cooldown - prediction.SinceEnd))
                : new AbilitySnapshot(true, Mathf.Max(0f, definition.Duration - prediction.Elapsed), definition.Cooldown);
        }

        /// <summary>그 자리의 전체 지속과 재사용 대기.</summary>
        public AbilityDefinition DefinitionOf(AbilitySlot slot)
        {
            return slot switch
            {
                AbilitySlot.Skill1 => Definition.Charge,
                AbilitySlot.Skill2 => Definition.HornCall,
                AbilitySlot.Ultimate => Definition.Frenzy,
                _ => throw new ArgumentOutOfRangeException(nameof(slot)),
            };
        }

        /// <summary>내가 쓴 그 자리의 스킬을 서버가 아직 처리하지 않았는지.</summary>
        internal bool IsWaiting(AbilitySlot slot)
        {
            return predictions[(int)slot].Number > State.SettledRequest;
        }

        /// <summary>내 캐릭터가 number번 요청으로 그 자리의 스킬을 썼다. 지금부터 쓴 것으로 보인다.</summary>
        internal void Predict(AbilitySlot slot, int number)
        {
            predictions[(int)slot] = new Prediction { Number = number };
            if (slot == AbilitySlot.Skill2)
            {
                hornCallCountBefore = State.HornCallApplyCount;
            }
        }

        /// <summary>예측을 모두 버리고 받은 값만 보인다(쓰러짐, 꺼짐).</summary>
        internal void ClearPredictions()
        {
            Array.Clear(predictions, 0, predictions.Length);
        }

        internal void Apply(EmberKitSnapshot state)
        {
            State = state;
            DropSettled();
        }

        internal void Tick(float deltaTime)
        {
            if (!(deltaTime > 0f))
            {
                return;
            }

            State = State.After(deltaTime);
            for (var i = 0; i < predictions.Length; i++)
            {
                ref var prediction = ref predictions[i];
                if (prediction.Number == 0)
                {
                    continue;
                }

                prediction.Elapsed += deltaTime;
                if (prediction.IsEnded)
                {
                    prediction.SinceEnd += deltaTime;
                }
                else
                {
                    // 돌진은 벽에 막혀 일찍 끝날 수 있다.
                    prediction.IsEnded = i == (int)AbilitySlot.Skill1
                        ? !ownCharge.IsCharging
                        : prediction.Elapsed >= DefinitionOf((AbilitySlot)i).Duration;
                }
            }

            DropSettled();
        }

        internal void RaiseChargePushed(Transform target)
        {
            ChargePushed?.Invoke(target);
        }

        internal void RaiseChargeWallHit(Vector3 point, Vector3 normal)
        {
            ChargeWallHit?.Invoke(point, normal);
        }

        // 내가 쓴 호령의 효과가 서버에서 아직 걸리지 않았는지. 답을 기다리는 중이거나 서버가 시전 중이다.
        private bool IsHornCallPredicted => predictions[(int)AbilitySlot.Skill2].Number != 0
            && State.HornCallApplyCount == hornCallCountBefore
            && (IsWaiting(AbilitySlot.Skill2) || State.HornCallCasting);

        // 그중 내 화면에서는 팔을 내리친 뒤인지. 범위 표시는 그때 뜬다.
        private bool IsHornCallStruck => IsHornCallPredicted && !IsHornCallCasting;

        private AbilitySnapshot ServerAbility(AbilitySlot slot)
        {
            return slot switch
            {
                AbilitySlot.Skill1 => State.Skill1,
                AbilitySlot.Skill2 => State.Skill2,
                AbilitySlot.Ultimate => State.Ultimate,
                _ => throw new ArgumentOutOfRangeException(nameof(slot)),
            };
        }

        // 서버가 처리했고 그 스킬이 꺼져 있거나, 답이 너무 오래 오지 않는 예측을 버린다.
        private void DropSettled()
        {
            for (var i = 0; i < predictions.Length; i++)
            {
                var slot = (AbilitySlot)i;
                if (IsWaiting(slot) ? predictions[i].Elapsed > MaxWait : !ServerAbility(slot).Active)
                {
                    predictions[i] = default;
                }
            }
        }

        // 내가 쓴 스킬 하나. Number가 0이면 없다.
        private struct Prediction
        {
            public int Number;
            public float Elapsed;
            public bool IsEnded;
            public float SinceEnd;
        }
    }
}
