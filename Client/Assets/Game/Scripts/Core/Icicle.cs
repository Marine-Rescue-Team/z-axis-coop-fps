using System;

namespace Game.Core
{
    /// <summary>고드름의 단계. 네트워크로 보내므로 숫자를 바꾸지 않는다.</summary>
    public enum IcicleState : byte
    {
        /// <summary>이 라운드에는 쓰지 않는 자리.</summary>
        Off = 0,

        /// <summary>형성 중. 맞아도 반응이 없다.</summary>
        Forming = 1,

        /// <summary>파괴 가능. 저절로 떨어지지 않는다.</summary>
        Ready = 2,

        /// <summary>부서져서 낙하 범위를 보이는 중. 끝나면 떨어진다.</summary>
        Falling = 3,

        /// <summary>재생성 대기.</summary>
        Regrowing = 4,
    }

    /// <summary>
    /// 고드름 하나(#359). 형성 중 → 파괴 가능 → 파괴(낙하 경고) → 재생성 대기를 되풀이한다.
    /// 어느 편도 아니고(Team.Environment) UnitRegistry를 거치지 않으므로, 고드름에 입힌 피해로는 궁극기가 차지 않는다.
    /// 자리와 범위 안에 누가 있는지는 모른다. 떨어지면 Landed를 올리고 피해는 바깥(IcicleField)이 준다.
    /// </summary>
    public sealed class Icicle : IDamageable
    {
        private bool turnOffAfterFall;

        public Icicle(IcicleSettings settings)
        {
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        public IcicleSettings Settings { get; }

        public IcicleState State { get; private set; }

        /// <summary>이 단계가 시작된 뒤 흐른 초.</summary>
        public float Elapsed { get; private set; }

        public int CurrentHealth { get; private set; }

        public Team Team => Team.Environment;

        public bool CanBeDamaged => State == IcicleState.Ready;

        /// <summary>단계나 체력이 바뀌었다.</summary>
        public event Action<Icicle> Changed;

        /// <summary>바닥에 떨어졌다. 이미 재생성 대기(또는 Off)로 바뀐 뒤에 올린다.</summary>
        public event Action<Icicle> Landed;

        /// <summary>이 자리를 쓴다. 꺼져 있었으면 자라기 시작하고, 이미 쓰는 중이면 하던 단계를 이어 간다.</summary>
        public void TurnOn()
        {
            turnOffAfterFall = false;
            if (State == IcicleState.Off)
            {
                Enter(IcicleState.Forming);
            }
        }

        /// <summary>이 자리를 쓰지 않는다. 떨어지는 중이면 마저 떨어진 뒤에 꺼진다.</summary>
        public void TurnOff()
        {
            if (State == IcicleState.Falling)
            {
                turnOffAfterFall = true;
            }
            else if (State != IcicleState.Off)
            {
                Enter(IcicleState.Off);
            }
        }

        /// <summary>새 판: 떨어지는 중이어도 바로 끈다.</summary>
        public void Reset()
        {
            turnOffAfterFall = false;
            if (State != IcicleState.Off)
            {
                Enter(IcicleState.Off);
            }
        }

        public void Tick(float deltaTime)
        {
            if (!(deltaTime > 0f) || State == IcicleState.Off)
            {
                return;
            }

            Elapsed += deltaTime;
            switch (State)
            {
                case IcicleState.Forming when Elapsed >= Settings.FormingTime:
                    CurrentHealth = Settings.MaxHealth;
                    Enter(IcicleState.Ready);
                    break;
                case IcicleState.Falling when Elapsed >= Settings.WarningTime:
                    Enter(turnOffAfterFall ? IcicleState.Off : IcicleState.Regrowing);
                    turnOffAfterFall = false;
                    Landed?.Invoke(this);
                    break;
                case IcicleState.Regrowing when Elapsed >= Settings.RegrowTime:
                    Enter(IcicleState.Forming);
                    break;
            }
        }

        public void TakeDamage(DamageInfo damage)
        {
            if (!CanBeDamaged || damage.Amount <= 0)
            {
                return;
            }

            CurrentHealth = Math.Max(0, CurrentHealth - damage.Amount);
            if (CurrentHealth == 0)
            {
                Enter(IcicleState.Falling);
            }
            else
            {
                Changed?.Invoke(this);
            }
        }

        /// <summary>클라: 서버의 상태를 그대로 받는다. 클라는 Tick을 부르지 않고 Advance로 표시할 시간만 흘린다.</summary>
        public void Apply(IcicleState state, float elapsed, int health)
        {
            State = state;
            Elapsed = Math.Max(0f, elapsed);
            CurrentHealth = health;
            Changed?.Invoke(this);
        }

        /// <summary>클라: 다음 상태를 받을 때까지 시간만 흘린다. 단계는 바뀌지 않고 피해도 없다.</summary>
        public void Advance(float deltaTime)
        {
            Elapsed += Math.Max(0f, deltaTime);
        }

        private void Enter(IcicleState state)
        {
            State = state;
            Elapsed = 0f;
            Changed?.Invoke(this);
        }
    }
}
