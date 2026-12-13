using System;

namespace Game.Core
{
    /// <summary>
    /// 플레이어를 무시하고 거점(창고 문)만 공격하는 적의 두뇌(심술궂은 배불뚝이). Unity를 모른다.
    /// 거점까지의 거리와 거점을 Tick마다 받아, 움직일지와 공격할지를 정한다.
    /// <para>
    /// 규칙
    /// - 거점이 공격 사거리 밖이면 움직인다(ShouldMove).
    /// - 사거리 안에 처음 들어온 Tick을 0초로 삼아 ArrivalDelay를 센다. 그 Tick의 시간은 세지 않는다.
    ///   사거리 밖으로 밀려나면 지연을 버리고, 다시 들어오면 처음부터 센다.
    /// - 지연이 끝나면 Attack.TryFire → Attack.ApplyHit(거점, 거리). 그 뒤 간격은 Attack의 발사 간격이 정한다.
    ///   피해가 실제로 들어갔을(Applied) 때만 공격한 것으로 치고 Attacked를 올린다.
    /// - 주인이 살아 있지 않으면(쓰러짐, 제거) 도착 상태를 버리고 제자리에 멈춘다. 공격의 시간도 흐르지 않는다.
    ///   그래서 부활한 뒤에는 도착 지연을 처음부터 다시 센다.
    /// - 주인이 기절해 있거나(Unit.IsStunned) 붙잡혀 있으면(Unit.IsHeld) 살아 있지 않을 때와 똑같이 한다. 풀리면 도착 지연을 처음부터 다시 센다.
    /// - 거점이 없거나 파괴됐거나(피해를 받을 수 없으면) 주인과 같은 편이면 제자리에 멈추고 공격하지 않는다.
    /// - 유닛(Unit)은 대상으로 받지 않는다. 거점 자리에 유닛이 들어와도 거점이 없는 것으로 본다.
    ///   그래서 이 두뇌는 어떤 경로로도 플레이어에게 피해를 주지 않는다.
    /// - Tick 중에(Attacked를 듣는 쪽 등에서) 같은 두뇌의 Tick을 다시 부르면 아무 일도 하지 않고 멈춤을 돌려준다.
    /// </para>
    /// </summary>
    public sealed class GateAttackerBrain
    {
        public Unit Owner { get; }
        public Attack Attack { get; }
        public GateAttackerSettings Settings { get; }

        /// <summary>마지막 Tick에서 거점이 사거리 안에 있었는지.</summary>
        public bool IsInRange { get; private set; }

        /// <summary>첫 공격까지 남은 도착 지연, 초. 사거리 밖이면 0이고 의미 없다.</summary>
        public float ArrivalDelayRemaining { get; private set; }

        /// <summary>거점을 한 번 공격했다(연출용). 피해는 이미 들어간 상태이고, 결과는 늘 Applied다.</summary>
        public event Action<GateAttackerBrain, IDamageable, AttackHitResult> Attacked;

        private static readonly GateAttackerDecision Stay = new GateAttackerDecision(false, false);
        private static readonly GateAttackerDecision Move = new GateAttackerDecision(true, false);

        // Tick 실행 중. 듣는 쪽에서 같은 두뇌를 다시 Tick하는 것을 막는다.
        private bool ticking;

        public GateAttackerBrain(Unit owner, Attack attack, GateAttackerSettings settings)
        {
            Owner = owner ?? throw new ArgumentNullException(nameof(owner));
            Attack = attack ?? throw new ArgumentNullException(nameof(attack));
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));

            if (!ReferenceEquals(attack.Owner, owner))
            {
                throw new ArgumentException("공격의 주인이 두뇌의 주인과 다르다.", nameof(attack));
            }
        }

        /// <summary>
        /// 시간을 흘리고 이번 스텝의 결정을 돌려준다.
        /// deltaTime이 0 이하나 NaN이면 시간이 흐르지 않고 공격도 하지 않는다(움직일지만 정한다).
        /// distanceToGate는 주인에서 거점 표면까지의 수평 거리, m. NaN이면 사거리 밖으로 본다.
        /// </summary>
        public GateAttackerDecision Tick(float deltaTime, float distanceToGate, IDamageable gate)
        {
            if (ticking)
            {
                return Stay;
            }

            ticking = true;
            try
            {
                return TickOnce(deltaTime, distanceToGate, gate);
            }
            finally
            {
                ticking = false;
            }
        }

        private GateAttackerDecision TickOnce(float deltaTime, float distanceToGate, IDamageable gate)
        {
            if (Owner.State != UnitLifeState.Alive || Owner.IsRemoved || Owner.IsStunned || Owner.IsHeld)
            {
                LeaveRange();
                return Stay;
            }

            var timeFlows = deltaTime > 0f;
            if (timeFlows)
            {
                Attack.Tick(deltaTime);
            }

            if (gate == null || gate is Unit || gate.Team == Owner.Team || !gate.CanBeDamaged)
            {
                LeaveRange();
                return Stay;
            }

            // 조건을 뒤집어 써서 NaN도 사거리 밖으로 본다.
            if (!(distanceToGate <= Attack.Definition.Range))
            {
                LeaveRange();
                return Move;
            }

            if (!IsInRange)
            {
                IsInRange = true;
                ArrivalDelayRemaining = Settings.ArrivalDelay;
            }
            else if (timeFlows)
            {
                // 무한대 deltaTime도 0에서 멈춘다.
                ArrivalDelayRemaining = Math.Max(0f, ArrivalDelayRemaining - deltaTime);
            }

            if (!timeFlows || ArrivalDelayRemaining > 0f || !Attack.TryFire())
            {
                return Stay;
            }

            var result = Attack.ApplyHit(gate, Math.Max(0f, distanceToGate));
            if (result != AttackHitResult.Applied)
            {
                return Stay;
            }

            Attacked?.Invoke(this, gate, result);
            return new GateAttackerDecision(false, true);
        }

        private void LeaveRange()
        {
            IsInRange = false;
            ArrivalDelayRemaining = 0f;
        }
    }
}
