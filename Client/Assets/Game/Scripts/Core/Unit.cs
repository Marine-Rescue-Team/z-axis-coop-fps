using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.ExceptionServices;

namespace Game.Core
{
    /// <summary>
    /// 게임 규칙상의 유닛 하나. 플레이어, 일반 적, 보스가 모두 이 클래스를 쓴다.
    /// 판의 유닛은 UnitRegistry.Create로만 만든다. 판이 없는 PC에서 받은 값을 보이기 위한 유닛은 CreateReplica로 만든다(IsReplica).
    /// </summary>
    public sealed class Unit : IDamageable
    {
        public int Id { get; }
        public Team Team { get; }
        public UnitDefinition Definition { get; }
        public int MaxHealth { get; private set; }
        public int CurrentHealth { get; private set; }
        public Vector3 Position { get; set; }
        public UnitLifeState State { get; private set; }

        /// <summary>
        /// 표시용 복제인지(#194, CreateReplica). 체력, 생사, 무적은 받은 값(ApplySnapshot)으로만 바뀌고
        /// TakeDamage, Stun, Revive는 아무 일도 하지 않는다. 읽는 값(CanBeDamaged 등)은 진짜 유닛과 같은 뜻이다.
        /// </summary>
        public bool IsReplica { get; private set; }

        /// <summary>마지막으로 쓰러진 위치. 한 번도 쓰러지지 않았으면 의미 없는 값.</summary>
        public Vector3 DownedPosition { get; private set; }

        /// <summary>
        /// 마지막으로 쓰러뜨린 피해의 방향(DamageInfo.Direction, #267). 방향 없는 피해였으면 Vector3.Zero.
        /// Downed(와 그 앞의 Damaged)를 올리기 전에 정해지고 다음 쓰러짐까지 남는다. 표시(쓰러지는 방향)에만 쓴다.
        /// </summary>
        public Vector3 DownedDirection { get; private set; }

        /// <summary>게임에서 완전히 빠졌는지. 한 번 빠지면 되돌릴 수 없다.</summary>
        public bool IsRemoved { get; private set; }

        /// <summary>
        /// 부활 직후 무적의 남은 시간, 초. 0이면 무적이 아니다.
        /// 부활할 때 Definition.ReviveInvincibleDuration으로 시작하고 UnitRegistry.Tick으로 줄어든다.
        /// </summary>
        public float InvincibleRemaining { get; private set; }

        public bool IsInvincible => InvincibleRemaining > 0f;

        public bool CanBeDamaged => State == UnitLifeState.Alive && !IsRemoved && !IsInvincible;

        /// <summary>
        /// 기절의 남은 시간, 초. 0이면 기절이 아니다. Stun으로 시작하고 UnitRegistry.Tick으로 줄어든다.
        /// 쓰러지거나 빠지면 그 즉시 0이 된다(이벤트를 올리기 전에). 기절한 유닛은 움직이지도 공격하지도 않는다(두뇌가 본다).
        /// </summary>
        public float StunRemaining { get; private set; }

        public bool IsStunned => StunRemaining > 0f;

        /// <summary>기절이 걸리거나 늘어난 횟수. 클라에 새 기절을 알릴 때 쓴다(UnitSnapshot).</summary>
        public int StunCount { get; private set; }

        /// <summary>
        /// 붙잡혀 있는지(#127 뿔 들이받기에 끌려가는 중, #159 띄워져 아직 착지하지 않음). Hold로 건 효과가 하나라도 남아 있으면 true.
        /// 붙잡힌 유닛은 스스로 움직이지도 공격하지도 않는다(두뇌가 본다). 시간이 정해진 상태가 아니라 효과를 끝내면 풀린다.
        /// 효과라서 쓰러지거나 빠지면 그 즉시 풀린다.
        /// </summary>
        public bool IsHeld => holdCount > 0;

        /// <summary>
        /// 피해를 받아 체력이 깎였다. 쓰러뜨린 피해에도 Downed보다 먼저 불리며, 그때 유닛은 이미 쓰러진 상태다.
        /// </summary>
        public event Action<Unit, DamageInfo> Damaged;
        public event Action<Unit> Downed;
        public event Action<Unit> Revived;
        public event Action<Unit> Removed;

        /// <summary>지금 걸려 있는 효과의 수(UnitEffect).</summary>
        public int EffectCount => effects.Count;

        private readonly List<UnitEffect> effects = new List<UnitEffect>();
        private int downedCount;
        private int holdCount;

        internal Unit(int id, Team team, UnitDefinition definition, Vector3 position)
        {
            Id = id;
            Team = team;
            Definition = definition;
            MaxHealth = definition.MaxHealth;
            CurrentHealth = MaxHealth;
            Position = position;
            State = UnitLifeState.Alive;
        }

        /// <summary>
        /// 판(UnitRegistry) 없이 받은 값으로만 움직이는 표시용 유닛을 만든다. 처음 상태는 initial 그대로이고 이벤트는 올리지 않는다
        /// (이미 쓰러져 있으면 쓰러진 채로 시작한다). 이후에는 ApplySnapshot으로 바꾸고 TickReplica로 무적 시간을 흘린다.
        /// 최대 체력은 definition이 아니라 받은 값을 쓴다. Id는 판의 번호가 아니므로 0이다.
        /// 빠지는 것은 Remove로 알린다. 효과(AddEffect, Hold)는 거는 쪽이 끝내는 표시라 진짜 유닛과 같이 걸린다.
        /// </summary>
        public static Unit CreateReplica(UnitDefinition definition, Team team, Vector3 position, UnitSnapshot initial)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            if (team == Team.Environment)
            {
                throw new ArgumentException("Team.Environment는 캐릭터가 아닌 대상 전용이라 유닛을 만들 수 없다.", nameof(team));
            }

            var unit = new Unit(0, team, definition, position) { IsReplica = true };
            unit.TakeValues(initial);
            unit.IsRemoved = initial.Removed;
            return unit;
        }

        /// <summary>지금 상태를 보낼 값으로 꺼낸다.</summary>
        public UnitSnapshot CaptureSnapshot()
        {
            return new UnitSnapshot(CurrentHealth, MaxHealth, State, InvincibleRemaining, DownedDirection, IsRemoved,
                StunRemaining, StunCount);
        }

        /// <summary>
        /// 복제 유닛을 받은 값에 맞추고, 바뀐 것을 진짜 유닛과 같은 순서로 알린다. 값을 모두 바꾼 뒤에 이벤트를 올린다.
        /// 살아 있는 채 체력이 줄었으면 Damaged, 쓰러졌으면 Damaged → Downed, 되살아났으면 Revived, 빠졌으면 그 뒤에 Removed.
        /// 같은 값이면 아무것도 올리지 않는다. Damaged의 피해량은 줄어든 체력이고 가해자와 종류는 알 수 없다(null, NormalAttack).
        /// 두 값 사이에 쓰러짐과 부활이 모두 지나갔으면 그 이벤트는 올리지 않는다(마지막 상태만 맞춘다).
        /// 위치는 받지 않는다. 쓰러진 위치는 지금 Position이고, 되살아날 때도 Position을 바꾸지 않는다.
        /// 이미 빠진 유닛이면 아무 일도 하지 않는다. 복제가 아니면 예외.
        /// </summary>
        public void ApplySnapshot(UnitSnapshot snapshot)
        {
            if (!IsReplica)
            {
                throw new InvalidOperationException("받은 값은 복제 유닛(CreateReplica)에만 적용할 수 있다.");
            }

            if (IsRemoved)
            {
                return;
            }

            var before = State;
            var lost = CurrentHealth - snapshot.Health;
            TakeValues(snapshot);
            var downed = before == UnitLifeState.Alive && State == UnitLifeState.Downed;
            if (downed)
            {
                BeginDowned(snapshot.DownedDirection);
            }

            try
            {
                if (downed || (before == UnitLifeState.Alive && lost > 0))
                {
                    RaiseDamaged(new DamageInfo(lost, DamageKind.NormalAttack, null,
                        downed ? snapshot.DownedDirection : Vector3.Zero), downed);
                }
                else if (before == UnitLifeState.Downed && State == UnitLifeState.Alive)
                {
                    Revived?.Invoke(this);
                }
            }
            finally
            {
                if (snapshot.Removed)
                {
                    Remove();
                }
            }
        }

        /// <summary>복제 유닛의 남은 무적과 기절 시간을 이 PC에서 줄인다. 복제가 아니거나 0 이하·NaN이면 아무 일도 하지 않는다(진짜 유닛은 UnitRegistry.Tick).</summary>
        public void TickReplica(float deltaTime)
        {
            if (IsReplica && deltaTime > 0f)
            {
                TickInvincibility(deltaTime);
                TickStun(deltaTime);
            }
        }

        private void TakeValues(UnitSnapshot snapshot)
        {
            MaxHealth = snapshot.MaxHealth;
            CurrentHealth = snapshot.Health;
            State = snapshot.State;
            InvincibleRemaining = snapshot.InvincibleRemaining;
            DownedDirection = snapshot.DownedDirection;

            // 다른 값이 바뀌어 온 것이면 이 PC에서 줄이던 시간을 이어 간다(맞추면 지연만큼 늘어난다). 서버에 더 적게 남았으면 맞춘다.
            if (StunCount != snapshot.StunCount || State != UnitLifeState.Alive || snapshot.StunRemaining < StunRemaining)
            {
                StunRemaining = snapshot.StunRemaining;
            }

            StunCount = snapshot.StunCount;
        }

        public void TakeDamage(DamageInfo damage)
        {
            if (IsReplica || !CanBeDamaged || damage.Amount <= 0)
            {
                return;
            }

            // 상태를 모두 바꾼 뒤에 이벤트를 올린다. 듣는 쪽은 항상 일관된 상태를 본다.
            CurrentHealth = Math.Max(0, CurrentHealth - damage.Amount);
            var downed = CurrentHealth == 0;
            if (downed)
            {
                BeginDowned(damage.Direction);
            }

            RaiseDamaged(damage, downed);
        }

        private void BeginDowned(Vector3 direction)
        {
            State = UnitLifeState.Downed;
            DownedPosition = Position;
            DownedDirection = direction;
            StunRemaining = 0f;
            downedCount++;
        }

        // 상태를 바꾼 뒤 Damaged를 올리고, 쓰러뜨린 피해면 이어서 쓰러짐을 마친다.
        private void RaiseDamaged(DamageInfo damage, bool downed)
        {
            var downedCountAtDamage = downedCount;
            try
            {
                Damaged?.Invoke(this, damage);
            }
            finally
            {
                // Damaged를 듣는 쪽이 예외를 던져도 쓰러짐 처리는 끝낸다. 예외는 그대로 호출자에게 간다.
                if (downed)
                {
                    FinishDowned(downedCountAtDamage);
                }
            }
        }

        private void FinishDowned(int downedCountAtDamage)
        {
            // Damaged를 듣는 쪽이 유닛을 제거하거나 되살렸다면 이 쓰러짐의 Downed는 올리지 않는다.
            // 되살린 뒤 다시 쓰러뜨렸다면 그 쓰러짐의 Downed는 안쪽 호출이 이미 올렸다.
            if (IsRemoved || State != UnitLifeState.Downed || downedCount != downedCountAtDamage)
            {
                return;
            }

            // 기획서: 쓰러지면 본인에게 걸려 있던 효과는 모두 사라진다. Downed를 듣는 쪽은 효과가 끝난 상태를 본다.
            // 효과를 되돌리다 예외가 나도 쓰러짐 처리는 끝내고, 그 첫 예외를 마지막에 호출자에게 던진다.
            var effectException = EndAllEffects();
            try
            {
                Downed?.Invoke(this);

                // 복제는 받은 값(UnitSnapshot.Removed)으로만 빠진다.
                if (!IsReplica && Definition.RemoveOnDowned && State == UnitLifeState.Downed)
                {
                    Remove();
                }
            }
            catch (Exception) when (effectException != null)
            {
                // 첫 예외(효과)를 지키기 위해 이 예외는 버린다. 효과 예외가 없으면 걸러지지 않고 그대로 호출자에게 간다.
            }

            if (effectException != null)
            {
                ExceptionDispatchInfo.Capture(effectException).Throw();
            }
        }

        /// <summary>
        /// 쓰러진 유닛을 되살린다. 쓰러진 상태가 아니거나 제거된 유닛이면 아무 일도 하지 않고 false.
        /// 언제 어디서 되살릴지는 호출하는 쪽이 정한다. 체력은 1과 최대 체력 사이로 맞춘다. 복제 유닛이면 false(ApplySnapshot으로만 되살아난다).
        /// </summary>
        public bool Revive(Vector3 position, int health)
        {
            if (IsReplica || State != UnitLifeState.Downed || IsRemoved)
            {
                return false;
            }

            State = UnitLifeState.Alive;
            Position = position;
            CurrentHealth = Math.Clamp(health, 1, MaxHealth);
            InvincibleRemaining = Definition.ReviveInvincibleDuration;
            Revived?.Invoke(this);
            return true;
        }

        /// <summary>
        /// 무적 시간을 흘린다. UnitRegistry.Tick(복제는 TickReplica)에서만 부른다. 남은 시간이 정확히 0이 되면 그 순간부터 피해를 받는다.
        /// </summary>
        internal void TickInvincibility(float deltaTime)
        {
            if (InvincibleRemaining > 0f)
            {
                InvincibleRemaining = Math.Max(0f, InvincibleRemaining - deltaTime);
            }
        }

        /// <summary>
        /// 살아 있는 유닛을 duration초 동안 기절시킨다. 이미 기절 중이면 남은 시간과 duration 중 긴 쪽으로 맞춘다(더하지 않는다).
        /// 기절시켰으면 true. 쓰러졌거나 빠진 유닛, 기절 면역(Definition.ImmuneToStun, 보스), duration이 0 이하·NaN·무한대면
        /// 아무 일도 하지 않고 false.
        /// </summary>
        public bool Stun(float duration)
        {
            if (IsReplica || State != UnitLifeState.Alive || IsRemoved || Definition.ImmuneToStun || !(duration > 0f)
                || float.IsInfinity(duration))
            {
                return false;
            }

            if (duration > StunRemaining)
            {
                StunRemaining = duration;
                StunCount++;
            }

            return true;
        }

        /// <summary>
        /// 기절 시간을 흘린다. UnitRegistry.Tick(복제 유닛은 TickReplica)에서만 부른다. 남은 시간이 정확히 0이 되면 그 순간부터 기절이 아니다.
        /// </summary>
        internal void TickStun(float deltaTime)
        {
            if (StunRemaining > 0f)
            {
                StunRemaining = Math.Max(0f, StunRemaining - deltaTime);
            }
        }

        /// <summary>
        /// 살아 있는 유닛을 붙잡는다(IsHeld). 돌려받은 효과를 끝내면 풀리고, 그때 end(있으면)를 부른다.
        /// 쓰러지거나 빠지면 다른 효과와 함께 끝난다. 쓰러졌거나 빠진 유닛에는 걸 수 없다(InvalidOperationException, AddEffect와 같다).
        /// </summary>
        public UnitEffect Hold(Action end = null)
        {
            var effect = AddEffect(() =>
            {
                holdCount--;
                end?.Invoke();
            });
            holdCount++;
            return effect;
        }

        /// <summary>게임에서 완전히 뺀다. 살아 있든 쓰러져 있든 가능하다.</summary>
        public void Remove()
        {
            if (IsRemoved)
            {
                return;
            }

            IsRemoved = true;
            StunRemaining = 0f;

            // 효과를 되돌리다 예외가 나도 Removed는 올리고, 그 첫 예외를 마지막에 호출자에게 던진다.
            var effectException = EndAllEffects();
            try
            {
                Removed?.Invoke(this);
            }
            catch (Exception) when (effectException != null)
            {
                // 첫 예외(효과)를 지키기 위해 이 예외는 버린다.
            }

            if (effectException != null)
            {
                ExceptionDispatchInfo.Capture(effectException).Throw();
            }
        }

        /// <summary>
        /// 이 유닛에게 효과를 건다. end는 효과를 되돌리는 동작이고, 효과는 이미 낸 상태여야 한다.
        /// 효과는 돌려받은 UnitEffect.End로 끝내며, 유닛이 쓰러지거나 빠지면 Downed, Removed를 올리기 전에 모두 끝난다.
        /// 쓰러졌거나 빠진 유닛에는 걸 수 없다(InvalidOperationException). 거는 쪽이 먼저 살아 있는지 본다.
        /// </summary>
        public UnitEffect AddEffect(Action end)
        {
            if (end == null)
            {
                throw new ArgumentNullException(nameof(end));
            }

            if (State != UnitLifeState.Alive || IsRemoved)
            {
                throw new InvalidOperationException("쓰러졌거나 빠진 유닛에는 효과를 걸 수 없다.");
            }

            var effect = new UnitEffect(this, end);
            effects.Add(effect);
            return effect;
        }

        internal void ForgetEffect(UnitEffect effect)
        {
            effects.Remove(effect);
        }

        // 걸린 효과를 모두 끝낸다. 되돌리는 동작이 예외를 던져도 나머지를 끝내고, 첫 예외를 돌려준다(없으면 null).
        private Exception EndAllEffects()
        {
            Exception firstException = null;

            // End는 되돌리는 동작을 부르기 전에 목록에서 스스로 빠지므로, 예외가 나도 반복은 끝난다.
            while (effects.Count > 0)
            {
                try
                {
                    effects[effects.Count - 1].End();
                }
                catch (Exception exception)
                {
                    firstException ??= exception;
                }
            }

            return firstException;
        }
    }
}
