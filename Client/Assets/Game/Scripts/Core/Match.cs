using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.ExceptionServices;

namespace Game.Core
{
    /// <summary>
    /// 게임 한 판. 유닛 목록과 거점을 갖고, 시작과 승패 판정을 한다.
    /// <para>
    /// 판정 순서: 패배는 일어나는 즉시(거점 파괴, 쓰러짐, 플레이어 제거 이벤트 안에서) 확정한다.
    /// 승리는 Tick에서만 확인한다. 그래서 승리와 패배가 같은 순간(다음 Tick 전)에 일어나면 항상 패배다.
    /// Unity 쪽에서는 Update의 피해 처리 뒤에 오도록 Tick을 LateUpdate에서 부른다.
    /// </para>
    /// <para>
    /// 재시작 메서드는 없다. 재시작은 Match를 새로 만드는 것이다. 새 Match는 유닛 목록, 유닛 id, 거점, 상태가 모두 새것이다.
    /// 이전 Match는 그냥 버린다.
    /// </para>
    /// </summary>
    public sealed class Match
    {
        private readonly IVictoryCondition victoryCondition;
        private readonly List<Unit> connectedPlayers = new List<Unit>();
        private readonly Queue<MatchState> pendingNotifications = new Queue<MatchState>();
        private bool notifying;

        /// <summary>이 판의 유닛 목록. 판마다 새로 만들어진다.</summary>
        public UnitRegistry Registry { get; }

        /// <summary>이 판의 거점(창고 문). 판마다 새로 만들어진다.</summary>
        public Gate Base { get; }

        public MatchState State { get; private set; } = MatchState.Waiting;
        public MatchEndReason EndReason { get; private set; } = MatchEndReason.None;
        public bool IsEnded => State == MatchState.Won || State == MatchState.Lost;

        /// <summary>판에 있는 플레이어 수. 어떤 경로로든 제거된 플레이어는 빠진다. 진행 중에 접속이 끊긴 플레이어는 제거하지 않으므로 그대로 센다.</summary>
        public int ConnectedPlayerCount => connectedPlayers.Count;

        /// <summary>
        /// 상태가 바뀌었다. 인자는 그 전환의 새 상태이고, 전환마다 한 번씩 순서대로 올린다.
        /// 듣는 쪽이 다시 상태를 바꾸면(예: 시작 알림 안에서 거점을 파괴) 그 알림은 지금 알림을 마친 뒤에 올린다.
        /// 그래서 알림을 받을 때 State는 인자보다 더 진행돼 있을 수 있다.
        /// 다른 코어 이벤트처럼 보통의 멀티캐스트 호출이라, 듣는 쪽이 예외를 던지면 그 뒤의 듣는 쪽은 그 알림을 못 받을 수 있다.
        /// 그래도 대기 중인 다음 전환들은 계속 올린다.
        /// </summary>
        public event Action<Match, MatchState> StateChanged;

        /// <param name="baseMaxDurability">거점 최대 체력. 0 이하이면 예외.</param>
        /// <param name="victoryCondition">승리 조건. null이면 승리하지 않고 패배할 때까지 계속 진행한다.</param>
        public Match(int baseMaxDurability, IVictoryCondition victoryCondition = null)
        {
            this.victoryCondition = victoryCondition;
            Registry = new UnitRegistry();
            Base = new Gate(Team.Player, baseMaxDurability);

            // 다른 누구보다 먼저 구독한다. 그래서 같은 이벤트를 듣는 다른 쪽보다 먼저 판정한다.
            Registry.UnitDowned += OnUnitDowned;
            Registry.UnitRemoved += OnUnitRemoved;
            Base.Destroyed += OnBaseDestroyed;
        }

        /// <summary>플레이어를 만들어 접속한 플레이어로 등록한다. 시작 전(Waiting)에만 가능하다.</summary>
        public Unit AddPlayer(UnitDefinition definition, Vector3 position)
        {
            if (State != MatchState.Waiting)
            {
                throw new InvalidOperationException("시작한 판에는 플레이어를 넣을 수 없다.");
            }

            var unit = Registry.Create(definition, Team.Player, position);
            connectedPlayers.Add(unit);
            return unit;
        }

        public bool IsConnectedPlayer(Unit unit)
        {
            return unit != null && connectedPlayers.Contains(unit);
        }

        /// <summary>접속한 플레이어를 results에 담는다(먼저 비운다). 넣은 순서대로 담긴다.</summary>
        public void GetConnectedPlayers(List<Unit> results)
        {
            results.Clear();
            results.AddRange(connectedPlayers);
        }

        /// <summary>
        /// 플레이어를 판에서 완전히 뺀다. 캐릭터는 게임에서 제거되고 돌아올 수 없다(재접속할 수 있는 끊김에는 부르지 않는다). 접속한 플레이어가 아니면 아무 일도 하지 않고 false.
        /// 남은 인원으로 패배를 다시 판정한다.
        /// </summary>
        public bool RemovePlayer(Unit unit)
        {
            if (unit == null)
            {
                throw new ArgumentNullException(nameof(unit));
            }

            if (!connectedPlayers.Contains(unit))
            {
                return false;
            }

            // 목록에서 빼고 패배를 다시 판정하는 일은 UnitRemoved에서 한다. 다른 경로로 제거될 때와 같은 처리다.
            unit.Remove();
            return true;
        }

        /// <summary>
        /// 판을 시작한다. 인원과 관계없이 시작하며 Waiting에서만 가능하다.
        /// 시작 전에 이미 거점이 파괴됐거나 2명 이상 전원이 쓰러져 있었다면 시작 직후 바로 패배한다.
        /// </summary>
        public void Start()
        {
            if (State != MatchState.Waiting)
            {
                throw new InvalidOperationException("이미 시작한 판이다.");
            }

            // 시작 알림을 듣는 쪽이 예외를 던져도 시작 전부터 있던 패배 조건은 판정한다.
            // 예외가 여러 번 나면 ChangeState와 같이 첫 예외를 호출자에게 보낸다.
            Exception firstException = null;
            try
            {
                ChangeState(MatchState.InProgress, MatchEndReason.None);
            }
            catch (Exception exception)
            {
                firstException = exception;
            }

            try
            {
                if (Base.IsDestroyed)
                {
                    Lose(MatchEndReason.BaseDestroyed);
                }
                else
                {
                    CheckAllPlayersDowned();
                }
            }
            catch (Exception) when (firstException != null)
            {
                // 첫 예외를 지키기 위해 이 예외는 버린다. 첫 예외가 없으면 걸러지지 않고 그대로 호출자에게 간다.
            }

            if (firstException != null)
            {
                ExceptionDispatchInfo.Capture(firstException).Throw();
            }
        }

        /// <summary>
        /// 시간을 흘린다. 진행 중일 때만 승리 조건을 확인하고, 그다음 유닛 목록의 자동 부활을 돌린다.
        /// 끝난 판에서는 아무 일도 하지 않는다(자동 부활도 멈춘다).
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (State != MatchState.InProgress)
            {
                return;
            }

            // 패배는 이벤트에서 이미 확정됐으므로, 여기까지 왔다면 같은 순간의 패배는 없다.
            // 거점이 남아 있다는 승리 조건의 전제도 여기서 함께 보장된다.
            if (victoryCondition != null)
            {
                var met = victoryCondition.IsMet(this);

                // IsMet 안에서 판이 끝났을 수 있다(답과 관계없이). 그러면 승리도 자동 부활도 하지 않는다.
                if (State != MatchState.InProgress)
                {
                    return;
                }

                if (met)
                {
                    ChangeState(MatchState.Won, MatchEndReason.Victory);
                    return;
                }
            }

            Registry.Tick(deltaTime);
        }

        private void OnBaseDestroyed(Gate gate)
        {
            Lose(MatchEndReason.BaseDestroyed);
        }

        private void OnUnitDowned(Unit unit)
        {
            if (connectedPlayers.Contains(unit))
            {
                CheckAllPlayersDowned();
            }
        }

        private void OnUnitRemoved(Unit unit)
        {
            if (connectedPlayers.Remove(unit))
            {
                CheckAllPlayersDowned();
            }
        }

        /// <summary>2명 이상 접속해 있고 그 전원이 쓰러져 있으면 패배. 혼자일 때는 쓰러져도 패배하지 않는다.</summary>
        private void CheckAllPlayersDowned()
        {
            if (connectedPlayers.Count < 2)
            {
                return;
            }

            foreach (var player in connectedPlayers)
            {
                if (player.State != UnitLifeState.Downed)
                {
                    return;
                }
            }

            Lose(MatchEndReason.AllPlayersDowned);
        }

        /// <summary>진행 중일 때만 패배로 끝낸다. 시작 전이거나 이미 끝났으면 아무 일도 하지 않는다.</summary>
        private void Lose(MatchEndReason reason)
        {
            if (State != MatchState.InProgress)
            {
                return;
            }

            ChangeState(MatchState.Lost, reason);
        }

        private void ChangeState(MatchState state, MatchEndReason reason)
        {
            // 상태를 모두 바꾼 뒤에 알린다.
            State = state;
            EndReason = reason;
            pendingNotifications.Enqueue(state);

            // 알리는 중에 듣는 쪽이 다시 상태를 바꿨다면, 바깥 호출이 지금 알림을 마친 뒤 순서대로 알린다.
            if (notifying)
            {
                return;
            }

            notifying = true;
            Exception firstException = null;
            while (pendingNotifications.Count > 0)
            {
                var notified = pendingNotifications.Dequeue();
                try
                {
                    StateChanged?.Invoke(this, notified);
                }
                catch (Exception exception)
                {
                    // 듣는 쪽이 예외를 던져도 남은 전환은 알린다. 첫 예외는 그대로 호출자에게 간다.
                    firstException ??= exception;
                }
            }

            notifying = false;
            if (firstException != null)
            {
                ExceptionDispatchInfo.Capture(firstException).Throw();
            }
        }
    }
}
