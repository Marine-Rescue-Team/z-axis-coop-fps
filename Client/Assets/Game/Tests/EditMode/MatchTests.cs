using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class MatchTests
    {
        private const int BaseDurability = 5000;
        private static readonly Vector3 GateFront = new Vector3(0, 0, -20);

        /// <summary>테스트 전용 승리 조건. Met을 켜면 채운 것으로 답한다.</summary>
        private sealed class FakeVictory : IVictoryCondition
        {
            public bool Met;
            public int AskedCount;
            public Action OnAsked;

            public bool IsMet(Match match)
            {
                AskedCount++;
                OnAsked?.Invoke();
                return Met;
            }
        }

        private static Match NewMatch(IVictoryCondition victory = null)
        {
            var match = new Match(BaseDurability, victory);
            match.Registry.SetRevivePoint(Team.Player, GateFront);
            return match;
        }

        /// <summary>DamageInfo는 여기서만 만든다. 생성자가 바뀌면 이곳만 고친다.</summary>
        private static DamageInfo Damage(int amount)
        {
            // 판정은 피해 종류와 관계없으므로 일반 공격으로 통일한다.
            return new DamageInfo(amount, DamageKind.NormalAttack);
        }

        private static Unit AddPlayer(Match match)
        {
            return match.AddPlayer(TestDefinitions.Player(), Vector3.Zero);
        }

        private static void Down(Unit unit)
        {
            unit.TakeDamage(Damage(unit.CurrentHealth));
        }

        private static void DestroyBase(Match match)
        {
            match.Base.TakeDamage(Damage(match.Base.CurrentDurability));
        }

        private static List<MatchState> RecordStates(Match match)
        {
            var states = new List<MatchState>();
            match.StateChanged += (_, state) => states.Add(state);
            return states;
        }

        [Test]
        public void NewMatch_IsWaitingWithFreshBaseAndNoPlayers()
        {
            var match = new Match(BaseDurability);

            Assert.AreEqual(MatchState.Waiting, match.State);
            Assert.AreEqual(MatchEndReason.None, match.EndReason);
            Assert.IsFalse(match.IsEnded);
            Assert.AreEqual(0, match.ConnectedPlayerCount);
            Assert.AreEqual(Team.Player, match.Base.Team);
            Assert.AreEqual(BaseDurability, match.Base.MaxDurability);
            Assert.AreEqual(BaseDurability, match.Base.CurrentDurability);
        }

        [Test]
        public void Constructor_NonPositiveBaseDurability_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new Match(0));
        }

        [Test]
        public void AddPlayer_CreatesConnectedPlayerUnit()
        {
            var match = NewMatch();
            var players = new List<Unit>();

            var player = match.AddPlayer(TestDefinitions.Player(), new Vector3(1, 2, 3));
            match.GetConnectedPlayers(players);

            Assert.AreEqual(Team.Player, player.Team);
            Assert.AreEqual(new Vector3(1, 2, 3), player.Position);
            Assert.IsTrue(match.Registry.TryGet(player.Id, out var found));
            Assert.AreSame(player, found);
            Assert.AreEqual(1, match.ConnectedPlayerCount);
            Assert.IsTrue(match.IsConnectedPlayer(player));
            CollectionAssert.AreEqual(new[] { player }, players);
        }

        [Test]
        public void AddPlayer_NullDefinition_ThrowsAndAddsNothing()
        {
            var match = NewMatch();

            Assert.Throws<ArgumentNullException>(() => match.AddPlayer(null, Vector3.Zero));
            Assert.AreEqual(0, match.ConnectedPlayerCount);
        }

        [Test]
        public void Start_MovesToInProgressAndRaisesStateChanged()
        {
            var match = NewMatch();
            AddPlayer(match);
            var states = RecordStates(match);
            MatchState stateSeenByListener = MatchState.Waiting;
            match.StateChanged += (m, _) => stateSeenByListener = m.State;

            match.Start();

            Assert.AreEqual(MatchState.InProgress, match.State);
            Assert.AreEqual(MatchEndReason.None, match.EndReason);
            CollectionAssert.AreEqual(new[] { MatchState.InProgress }, states);
            Assert.AreEqual(MatchState.InProgress, stateSeenByListener);
        }

        [Test]
        public void Start_WithNoPlayers_IsAllowed()
        {
            var match = NewMatch();

            match.Start();

            Assert.AreEqual(MatchState.InProgress, match.State);
        }

        [Test]
        public void Start_Twice_Throws()
        {
            var match = NewMatch();
            match.Start();

            Assert.Throws<InvalidOperationException>(() => match.Start());
        }

        [Test]
        public void Start_AfterEnd_Throws()
        {
            var match = NewMatch();
            match.Start();
            DestroyBase(match);

            Assert.Throws<InvalidOperationException>(() => match.Start());
            Assert.AreEqual(MatchState.Lost, match.State);
        }

        [Test]
        public void AddPlayer_AfterStart_ThrowsAndAddsNothing()
        {
            var match = NewMatch();
            AddPlayer(match);
            match.Start();

            Assert.Throws<InvalidOperationException>(() => AddPlayer(match));
            Assert.AreEqual(1, match.ConnectedPlayerCount);
        }

        [Test]
        public void BaseDestroyed_InProgress_LosesImmediately()
        {
            var match = NewMatch();
            AddPlayer(match);
            match.Start();
            var states = RecordStates(match);

            match.Base.TakeDamage(Damage(BaseDurability - 1));
            Assert.AreEqual(MatchState.InProgress, match.State);

            match.Base.TakeDamage(Damage(1));

            Assert.AreEqual(MatchState.Lost, match.State);
            Assert.AreEqual(MatchEndReason.BaseDestroyed, match.EndReason);
            Assert.IsTrue(match.IsEnded);
            CollectionAssert.AreEqual(new[] { MatchState.Lost }, states);
        }

        [Test]
        public void BaseDestroyedWhileWaiting_StartLosesImmediately()
        {
            var match = NewMatch();
            AddPlayer(match);
            DestroyBase(match);
            Assert.AreEqual(MatchState.Waiting, match.State);
            var states = RecordStates(match);

            match.Start();

            Assert.AreEqual(MatchState.Lost, match.State);
            Assert.AreEqual(MatchEndReason.BaseDestroyed, match.EndReason);
            CollectionAssert.AreEqual(new[] { MatchState.InProgress, MatchState.Lost }, states);
        }

        [Test]
        public void SoloPlayerDowned_DoesNotLose_AndAutoRevives()
        {
            var match = NewMatch();
            var player = AddPlayer(match);
            match.Start();

            Down(player);
            Assert.AreEqual(MatchState.InProgress, match.State);

            match.Tick(TestDefinitions.PlayerReviveDelay);

            Assert.AreEqual(MatchState.InProgress, match.State);
            Assert.AreEqual(UnitLifeState.Alive, player.State);
            Assert.AreEqual(GateFront, player.Position);
        }

        [Test]
        public void SoloPlayer_OnlyBaseDestroyedLoses()
        {
            var match = NewMatch();
            var player = AddPlayer(match);
            match.Start();
            Down(player);

            DestroyBase(match);

            Assert.AreEqual(MatchState.Lost, match.State);
            Assert.AreEqual(MatchEndReason.BaseDestroyed, match.EndReason);
        }

        [Test]
        public void TwoPlayersBothDowned_Loses()
        {
            var match = NewMatch();
            var first = AddPlayer(match);
            var second = AddPlayer(match);
            match.Start();
            var states = RecordStates(match);

            Down(first);
            Assert.AreEqual(MatchState.InProgress, match.State);

            Down(second);

            Assert.AreEqual(MatchState.Lost, match.State);
            Assert.AreEqual(MatchEndReason.AllPlayersDowned, match.EndReason);
            CollectionAssert.AreEqual(new[] { MatchState.Lost }, states);
        }

        [Test]
        public void TwoPlayers_OneRevivedBeforeOtherDowned_DoesNotLose()
        {
            var match = NewMatch();
            var first = AddPlayer(match);
            var second = AddPlayer(match);
            match.Start();

            Down(first);
            match.Tick(TestDefinitions.PlayerReviveDelay);
            Assert.AreEqual(UnitLifeState.Alive, first.State);

            Down(second);

            Assert.AreEqual(MatchState.InProgress, match.State);
        }

        [Test]
        public void ThreePlayers_TwoDownedAndThirdLeaves_Loses()
        {
            var match = NewMatch();
            var first = AddPlayer(match);
            var second = AddPlayer(match);
            var third = AddPlayer(match);
            match.Start();
            Down(first);
            Down(second);
            Assert.AreEqual(MatchState.InProgress, match.State);

            Assert.IsTrue(match.RemovePlayer(third));

            Assert.IsTrue(third.IsRemoved);
            Assert.AreEqual(2, match.ConnectedPlayerCount);
            Assert.AreEqual(MatchState.Lost, match.State);
            Assert.AreEqual(MatchEndReason.AllPlayersDowned, match.EndReason);
        }

        [Test]
        public void TwoPlayers_OneDownedAndOtherLeaves_DoesNotLose()
        {
            var match = NewMatch();
            var first = AddPlayer(match);
            var second = AddPlayer(match);
            match.Start();
            Down(first);

            match.RemovePlayer(second);

            // 혼자 남았으므로 쓰러져 있어도 패배하지 않는다.
            Assert.AreEqual(1, match.ConnectedPlayerCount);
            Assert.AreEqual(MatchState.InProgress, match.State);
        }

        [Test]
        public void TwoPlayers_DownedOneLeaves_RemainingSoloDownedDoesNotLose()
        {
            var match = NewMatch();
            var first = AddPlayer(match);
            var second = AddPlayer(match);
            match.Start();
            Down(first);

            match.RemovePlayer(first);
            Down(second);

            Assert.AreEqual(MatchState.InProgress, match.State);
        }

        [Test]
        public void ConnectedPlayerRemovedByOtherPath_IsDroppedAndRechecked()
        {
            var match = NewMatch();
            var first = AddPlayer(match);
            var second = AddPlayer(match);
            var third = AddPlayer(match);
            match.Start();
            Down(first);
            Down(second);

            third.Remove();

            Assert.AreEqual(2, match.ConnectedPlayerCount);
            Assert.IsFalse(match.IsConnectedPlayer(third));
            Assert.AreEqual(MatchState.Lost, match.State);
        }

        [Test]
        public void RemovePlayer_UnknownOrAlreadyRemoved_ReturnsFalse()
        {
            var match = NewMatch();
            var player = AddPlayer(match);
            var enemy = match.Registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);

            Assert.IsFalse(match.RemovePlayer(enemy));
            Assert.IsFalse(enemy.IsRemoved);
            Assert.IsTrue(match.RemovePlayer(player));
            Assert.IsFalse(match.RemovePlayer(player));
            Assert.Throws<ArgumentNullException>(() => match.RemovePlayer(null));
        }

        [Test]
        public void RemovePlayer_WhileWaiting_DropsPlayer()
        {
            var match = NewMatch();
            var player = AddPlayer(match);

            match.RemovePlayer(player);

            Assert.AreEqual(0, match.ConnectedPlayerCount);
            Assert.AreEqual(MatchState.Waiting, match.State);
        }

        [Test]
        public void EnemyDowned_DoesNotAffectPlayerCheck()
        {
            var match = NewMatch();
            var first = AddPlayer(match);
            AddPlayer(match);
            var boss = match.Registry.Create(TestDefinitions.Boss(), Team.Enemy, Vector3.Zero);
            match.Start();
            Down(first);

            Down(boss);

            Assert.AreEqual(MatchState.InProgress, match.State);
        }

        [Test]
        public void PlayersDownedWhileWaiting_StartWithTwoOrMore_LosesImmediately()
        {
            var match = NewMatch();
            var first = AddPlayer(match);
            var second = AddPlayer(match);
            Down(first);
            Down(second);
            Assert.AreEqual(MatchState.Waiting, match.State);

            match.Start();

            Assert.AreEqual(MatchState.Lost, match.State);
            Assert.AreEqual(MatchEndReason.AllPlayersDowned, match.EndReason);
        }

        [Test]
        public void Tick_WhileWaiting_DoesNotAutoRevive()
        {
            var match = NewMatch();
            var player = AddPlayer(match);
            Down(player);

            match.Tick(TestDefinitions.PlayerReviveDelay * 2);

            Assert.AreEqual(UnitLifeState.Downed, player.State);
        }

        [Test]
        public void NoVictoryCondition_MatchKeepsGoing()
        {
            var match = NewMatch();
            AddPlayer(match);
            match.Start();

            for (var i = 0; i < 100; i++)
            {
                match.Tick(1f);
            }

            Assert.AreEqual(MatchState.InProgress, match.State);
        }

        [Test]
        public void VictoryMet_WinsOnlyOnTick()
        {
            var victory = new FakeVictory();
            var match = NewMatch(victory);
            AddPlayer(match);
            match.Start();
            var states = RecordStates(match);

            match.Tick(0.1f);
            Assert.AreEqual(MatchState.InProgress, match.State);

            victory.Met = true;
            Assert.AreEqual(MatchState.InProgress, match.State);

            match.Tick(0.1f);

            Assert.AreEqual(MatchState.Won, match.State);
            Assert.AreEqual(MatchEndReason.Victory, match.EndReason);
            CollectionAssert.AreEqual(new[] { MatchState.Won }, states);
        }

        [Test]
        public void VictoryCondition_NotAskedBeforeStartOrAfterEnd()
        {
            var victory = new FakeVictory { Met = true };
            var match = NewMatch(victory);

            match.Tick(1f);
            Assert.AreEqual(0, victory.AskedCount);
            Assert.AreEqual(MatchState.Waiting, match.State);

            match.Start();
            DestroyBase(match);
            match.Tick(1f);

            Assert.AreEqual(0, victory.AskedCount);
            Assert.AreEqual(MatchState.Lost, match.State);
        }

        [Test]
        public void VictoryAndDefeatInSameMoment_Loses()
        {
            var victory = new FakeVictory();
            var match = NewMatch(victory);
            AddPlayer(match);
            match.Start();

            // 같은 프레임에 승리 조건을 채우고 거점도 파괴됐다. Tick은 그 뒤에 온다.
            victory.Met = true;
            DestroyBase(match);
            match.Tick(0.1f);

            Assert.AreEqual(MatchState.Lost, match.State);
            Assert.AreEqual(MatchEndReason.BaseDestroyed, match.EndReason);
        }

        [Test]
        public void VictoryAndAllDownedInSameMoment_Loses()
        {
            var victory = new FakeVictory();
            var match = NewMatch(victory);
            var first = AddPlayer(match);
            var second = AddPlayer(match);
            match.Start();

            victory.Met = true;
            Down(first);
            Down(second);
            match.Tick(0.1f);

            Assert.AreEqual(MatchState.Lost, match.State);
            Assert.AreEqual(MatchEndReason.AllPlayersDowned, match.EndReason);
        }

        [Test]
        public void VictoryConditionCausingDefeatWhileAsked_StaysLost()
        {
            var victory = new FakeVictory { Met = true };
            var match = NewMatch(victory);
            AddPlayer(match);
            match.Start();
            victory.OnAsked = () => DestroyBase(match);

            match.Tick(0.1f);

            Assert.AreEqual(MatchState.Lost, match.State);
            Assert.AreEqual(MatchEndReason.BaseDestroyed, match.EndReason);
        }

        [Test]
        public void VictoryConditionCausingDefeatButNotMet_DoesNotAutoRevive()
        {
            var victory = new FakeVictory { Met = false };
            var match = NewMatch(victory);
            var first = AddPlayer(match);
            var second = AddPlayer(match);
            match.Start();
            Down(first);
            victory.OnAsked = () => DestroyBase(match);

            match.Tick(TestDefinitions.PlayerReviveDelay);

            Assert.AreEqual(MatchState.Lost, match.State);
            Assert.AreEqual(MatchEndReason.BaseDestroyed, match.EndReason);
            Assert.AreEqual(UnitLifeState.Downed, first.State, "끝난 판에서는 자동 부활하지 않는다.");
            Assert.AreEqual(UnitLifeState.Alive, second.State);
        }

        [Test]
        public void VictoryWon_SkipsAutoReviveOnThatTick()
        {
            var victory = new FakeVictory();
            var match = NewMatch(victory);
            var player = AddPlayer(match);
            match.Start();
            Down(player);

            victory.Met = true;
            match.Tick(TestDefinitions.PlayerReviveDelay);

            Assert.AreEqual(MatchState.Won, match.State);
            Assert.AreEqual(UnitLifeState.Downed, player.State);
        }

        [Test]
        public void AfterLost_NothingChanges()
        {
            var victory = new FakeVictory();
            var match = NewMatch(victory);
            var first = AddPlayer(match);
            var second = AddPlayer(match);
            match.Start();
            var states = RecordStates(match);
            Down(first);
            Down(second);

            // 끝난 뒤의 피해, 승리 조건, 시간 경과, 접속 끊김은 상태를 바꾸지 않는다.
            DestroyBase(match);
            victory.Met = true;
            match.Tick(TestDefinitions.PlayerReviveDelay * 2);
            match.RemovePlayer(first);

            Assert.AreEqual(MatchState.Lost, match.State);
            Assert.AreEqual(MatchEndReason.AllPlayersDowned, match.EndReason);
            Assert.AreEqual(UnitLifeState.Downed, second.State, "끝난 판에서는 자동 부활하지 않는다.");
            CollectionAssert.AreEqual(new[] { MatchState.Lost }, states);
        }

        [Test]
        public void AfterWon_DefeatDoesNotOverride()
        {
            var victory = new FakeVictory { Met = true };
            var match = NewMatch(victory);
            AddPlayer(match);
            match.Start();
            match.Tick(0.1f);
            var states = RecordStates(match);

            DestroyBase(match);

            Assert.AreEqual(MatchState.Won, match.State);
            Assert.AreEqual(MatchEndReason.Victory, match.EndReason);
            CollectionAssert.IsEmpty(states);
        }

        [Test]
        public void StateChangedListenerDestroyingBaseOnStart_NotifiesInOrder()
        {
            var match = NewMatch();
            AddPlayer(match);
            var first = new List<MatchState>();
            var second = new List<MatchState>();
            match.StateChanged += (m, state) =>
            {
                first.Add(state);
                if (state == MatchState.InProgress)
                {
                    DestroyBase(m);
                }
            };
            match.StateChanged += (_, state) => second.Add(state);

            match.Start();

            Assert.AreEqual(MatchState.Lost, match.State);
            var expected = new[] { MatchState.InProgress, MatchState.Lost };
            CollectionAssert.AreEqual(expected, first);
            CollectionAssert.AreEqual(expected, second);
        }

        [Test]
        public void StateChangedListenerThrows_StateStillChangesAndLaterTransitionsNotified()
        {
            var match = NewMatch();
            AddPlayer(match);
            var states = new List<MatchState>();
            match.StateChanged += (m, state) =>
            {
                states.Add(state);
                if (state == MatchState.InProgress)
                {
                    DestroyBase(m);
                    throw new InvalidOperationException("listener");
                }
            };

            Assert.Throws<InvalidOperationException>(() => match.Start());

            Assert.AreEqual(MatchState.Lost, match.State);
            CollectionAssert.AreEqual(new[] { MatchState.InProgress, MatchState.Lost }, states);
        }

        [Test]
        public void StartListenerThrows_BaseDestroyedWhileWaiting_StillLoses()
        {
            var match = NewMatch();
            AddPlayer(match);
            DestroyBase(match);
            var states = new List<MatchState>();
            match.StateChanged += (_, state) =>
            {
                states.Add(state);
                if (state == MatchState.InProgress)
                {
                    throw new InvalidOperationException("listener");
                }
            };

            Assert.Throws<InvalidOperationException>(() => match.Start());

            Assert.AreEqual(MatchState.Lost, match.State);
            Assert.AreEqual(MatchEndReason.BaseDestroyed, match.EndReason);
            CollectionAssert.AreEqual(new[] { MatchState.InProgress, MatchState.Lost }, states);
        }

        [Test]
        public void StartListenerThrowsOnBothNotifications_CallerGetsFirstException()
        {
            var match = NewMatch();
            AddPlayer(match);
            DestroyBase(match);
            var first = new InvalidOperationException("Ex1");
            var second = new ArgumentException("Ex2");
            match.StateChanged += (_, state) =>
            {
                if (state == MatchState.InProgress)
                {
                    throw first;
                }

                throw second;
            };

            var thrown = Assert.Throws<InvalidOperationException>(() => match.Start());

            Assert.AreSame(first, thrown);
            Assert.AreEqual(MatchState.Lost, match.State);
            Assert.AreEqual(MatchEndReason.BaseDestroyed, match.EndReason);
        }

        [Test]
        public void StartListenerThrows_AllPlayersDownedWhileWaiting_StillLoses()
        {
            var match = NewMatch();
            Down(AddPlayer(match));
            Down(AddPlayer(match));
            match.StateChanged += (_, state) =>
            {
                if (state == MatchState.InProgress)
                {
                    throw new InvalidOperationException("listener");
                }
            };

            Assert.Throws<InvalidOperationException>(() => match.Start());

            Assert.AreEqual(MatchState.Lost, match.State);
            Assert.AreEqual(MatchEndReason.AllPlayersDowned, match.EndReason);
        }

        [Test]
        public void DamagedListenerRevivingPlayer_DoesNotLose()
        {
            var match = NewMatch();
            var first = AddPlayer(match);
            var second = AddPlayer(match);
            match.Start();
            Down(first);

            // Damaged를 듣는 쪽이 바로 되살리면 그 쓰러짐의 Downed는 오지 않으므로 패배하지 않는다.
            second.Damaged += (unit, _) => match.Registry.Revive(unit);
            Down(second);

            Assert.AreEqual(MatchState.InProgress, match.State);
            Assert.AreEqual(UnitLifeState.Alive, second.State);
        }

        [Test]
        public void Restart_NewMatchAfterLost_IsFresh()
        {
            var lost = NewMatch();
            var oldPlayer = AddPlayer(lost);
            lost.Start();
            DestroyBase(lost);
            Assert.AreEqual(MatchState.Lost, lost.State);

            var restarted = NewMatch();
            var newPlayer = AddPlayer(restarted);

            Assert.AreEqual(MatchState.Waiting, restarted.State);
            Assert.AreEqual(MatchEndReason.None, restarted.EndReason);
            Assert.AreNotSame(lost.Registry, restarted.Registry);
            Assert.AreNotSame(lost.Base, restarted.Base);
            Assert.AreEqual(BaseDurability, restarted.Base.CurrentDurability);
            Assert.AreEqual(oldPlayer.Id, newPlayer.Id, "유닛 id도 처음부터 다시 매긴다.");
            Assert.AreEqual(newPlayer.MaxHealth, newPlayer.CurrentHealth);
            Assert.IsFalse(restarted.Registry.TryGet(oldPlayer.Id, out var found) && found == oldPlayer);

            restarted.Start();
            Assert.AreEqual(MatchState.InProgress, restarted.State);

            // 이전 판을 건드려도 새 판에는 영향이 없다.
            oldPlayer.TakeDamage(Damage(1));
            Assert.AreEqual(MatchState.InProgress, restarted.State);
        }
    }
}
