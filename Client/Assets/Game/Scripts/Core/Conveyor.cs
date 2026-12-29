using System;

namespace Game.Core
{
    /// <summary>하역 컨베이어(#360)의 수치. 만든 뒤에는 바뀌지 않는다.</summary>
    public sealed class ConveyorSettings
    {
        /// <summary>한 번 켜면 도는 시간, 초.</summary>
        public float RunTime { get; }

        /// <summary>멈춘 뒤 다시 켤 수 있을 때까지의 시간, 초.</summary>
        public float CooldownTime { get; }

        /// <summary>벨트 위의 적을 미는 속도, m/s.</summary>
        public float Speed { get; }

        public ConveyorSettings(float runTime, float cooldownTime, float speed)
        {
            // 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (!IsPositive(runTime) || !IsPositive(cooldownTime) || !IsPositive(speed))
            {
                throw new ArgumentOutOfRangeException(nameof(runTime),
                    $"컨베이어 수치가 잘못됐다: 가동 {runTime}, 재사용 {cooldownTime}, 속도 {speed}");
            }

            RunTime = runTime;
            CooldownTime = cooldownTime;
            Speed = speed;
        }

        private static bool IsPositive(float value) => value > 0f && !float.IsInfinity(value);
    }

    /// <summary>컨베이어의 단계. 네트워크로 보내므로 숫자를 바꾸지 않는다.</summary>
    public enum ConveyorState : byte
    {
        /// <summary>멈춰 있고, 패널을 맞히면 돈다.</summary>
        Ready = 0,

        /// <summary>도는 중.</summary>
        Running = 1,

        /// <summary>재사용 대기. 패널을 맞혀도 반응이 없다.</summary>
        Cooldown = 2,
    }

    /// <summary>
    /// 하역 컨베이어 하나(#360). 패널이 플레이어의 일반 공격에 한 번 맞으면 돌고, 끝나면 재사용을 기다린다.
    /// 어느 편도 아니고(Team.Environment) UnitRegistry를 거치지 않으므로 패널을 쏴도 궁극기가 차지 않는다.
    /// 벨트 위에 누가 있는지는 모른다. 미는 일은 바깥(ConveyorField)이 한다.
    /// </summary>
    public sealed class Conveyor : IDamageable
    {
        public Conveyor(ConveyorSettings settings)
        {
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        public ConveyorSettings Settings { get; }

        public ConveyorState State { get; private set; }

        /// <summary>이 단계가 시작된 뒤 흐른 초.</summary>
        public float Elapsed { get; private set; }

        public Team Team => Team.Environment;

        public bool CanBeDamaged => State == ConveyorState.Ready;

        /// <summary>단계가 바뀌었다.</summary>
        public event Action<Conveyor> Changed;

        /// <summary>플레이어의 일반 공격이면 켠다. 스킬, 지형 장치, 적의 공격에는 반응하지 않는다. 피해량은 보지 않는다.</summary>
        public void TakeDamage(DamageInfo damage)
        {
            if (CanBeDamaged && damage.Amount > 0 && damage.Kind == DamageKind.NormalAttack
                && damage.Attacker != null && damage.Attacker.Team == Team.Player)
            {
                Enter(ConveyorState.Running);
            }
        }

        public void Tick(float deltaTime)
        {
            if (!(deltaTime > 0f))
            {
                return;
            }

            Elapsed += deltaTime;
            if (State == ConveyorState.Running && Elapsed >= Settings.RunTime)
            {
                Enter(ConveyorState.Cooldown);
            }
            else if (State == ConveyorState.Cooldown && Elapsed >= Settings.CooldownTime)
            {
                Enter(ConveyorState.Ready);
            }
        }

        /// <summary>새 판: 멈추고 바로 쓸 수 있게 한다.</summary>
        public void Reset()
        {
            if (State != ConveyorState.Ready)
            {
                Enter(ConveyorState.Ready);
            }
        }

        /// <summary>클라: 서버의 상태를 그대로 받는다. 클라는 Tick을 부르지 않고 Advance로 표시할 시간만 흘린다.</summary>
        public void Apply(ConveyorState state, float elapsed)
        {
            State = state;
            Elapsed = Math.Max(0f, elapsed);
            Changed?.Invoke(this);
        }

        /// <summary>클라: 다음 상태를 받을 때까지 시간만 흘린다. 단계는 바뀌지 않는다.</summary>
        public void Advance(float deltaTime)
        {
            Elapsed += Math.Max(0f, deltaTime);
        }

        private void Enter(ConveyorState state)
        {
            State = state;
            Elapsed = 0f;
            Changed?.Invoke(this);
        }
    }
}
