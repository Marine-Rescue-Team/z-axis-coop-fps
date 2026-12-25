using System;
using System.Collections.Generic;
using System.Numerics;

namespace Game.Core
{
    /// <summary>
    /// 게임 한 판의 유닛 목록. 유닛을 만들고 찾고, 자동 부활 타이머를 돌린다.
    /// 제거된 유닛은 목록에서 빠진다.
    /// </summary>
    public sealed class UnitRegistry
    {
        private readonly List<Unit> units = new List<Unit>();
        private readonly Dictionary<int, Unit> unitsById = new Dictionary<int, Unit>();
        private readonly Dictionary<Unit, float> autoReviveRemaining = new Dictionary<Unit, float>();
        private readonly Dictionary<Team, Vector3> revivePoints = new Dictionary<Team, Vector3>();
        private readonly List<Unit> dueForRevive = new List<Unit>();
        private int nextId = 1;

        /// <summary>등록된 유닛 누구든 쓰러지면 불린다. 즉시 제거되는 유닛도 UnitRemoved보다 먼저 불린다.</summary>
        public event Action<Unit> UnitDowned;

        /// <summary>
        /// 등록된 유닛 누구든 피해를 받아 체력이 깎이면 불린다. Unit.Damaged를 그대로 넘긴다.
        /// 쓰러뜨린 피해에도 UnitDowned보다 먼저 불린다. 궁극기 게이지가 이 길로 입힌 피해를 센다.
        /// </summary>
        public event Action<Unit, DamageInfo> UnitDamaged;

        public event Action<Unit> UnitRevived;
        public event Action<Unit> UnitRemoved;

        /// <summary>Tick마다 흐른 시간을 알린다. 스스로 시간을 흘릴 수 없게 된 효과(EmberKit.HandOverHornCall)가 듣는다.</summary>
        internal event Action<float> Ticked;

        public Unit Create(UnitDefinition definition, Team team, Vector3 position)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            if (team == Team.Environment)
            {
                throw new ArgumentException("Team.Environment는 캐릭터가 아닌 대상 전용이라 유닛을 만들 수 없다.", nameof(team));
            }

            var unit = new Unit(nextId++, team, definition, position);
            units.Add(unit);
            unitsById.Add(unit.Id, unit);
            // 제거된 유닛은 피해를 받지 않으므로 이 연결은 끊지 않아도 다시 불리지 않는다.
            unit.Damaged += (damagedUnit, damage) => UnitDamaged?.Invoke(damagedUnit, damage);
            unit.Downed += OnUnitDowned;
            unit.Revived += OnUnitRevived;
            unit.Removed += OnUnitRemoved;
            return unit;
        }

        /// <summary>
        /// 복제 유닛을 GetUnits에 나오게 한다. 판이 없는 PC가 대상을 고르는 데만 쓴다(#195). 번호가 없어 TryGet으로는 찾지 못하고, 이벤트와 시간은 다루지 않는다.
        /// </summary>
        public void AddReplica(Unit unit)
        {
            if (unit == null || !unit.IsReplica)
            {
                throw new ArgumentException("복제 유닛만 넣을 수 있다.", nameof(unit));
            }

            units.Add(unit);
        }

        public bool TryGet(int id, out Unit unit)
        {
            return unitsById.TryGetValue(id, out unit);
        }

        public int CountAlive(Team team)
        {
            return Count(team, UnitLifeState.Alive);
        }

        public int CountDowned(Team team)
        {
            return Count(team, UnitLifeState.Downed);
        }

        /// <summary>해당 팀, 해당 상태의 유닛을 results에 담는다(먼저 비운다). 만들어진 순서대로 담긴다.</summary>
        public void GetUnits(Team team, UnitLifeState state, List<Unit> results)
        {
            results.Clear();
            foreach (var unit in units)
            {
                if (unit.Team == team && unit.State == state)
                {
                    results.Add(unit);
                }
            }
        }

        public void SetRevivePoint(Team team, Vector3 position)
        {
            revivePoints[team] = position;
        }

        /// <summary>
        /// 쓰러진 유닛을 정의에 적힌 위치 규칙과 체력으로 되살린다. 자동 부활도 이 경로를 쓴다.
        /// 다른 위치나 체력으로 되살리려면 Unit.Revive를 직접 부른다.
        /// </summary>
        public bool Revive(Unit unit)
        {
            var position = unit.DownedPosition;
            if (unit.Definition.RevivePoint == RevivePointRule.TeamRevivePoint
                && revivePoints.TryGetValue(unit.Team, out var teamPoint))
            {
                position = teamPoint;
            }

            return unit.Revive(position, unit.Definition.ReviveHealth);
        }

        /// <summary>
        /// 시간을 흘려 부활 직후 무적, 기절, 자동 부활 타이머를 처리한다. 0 이하나 NaN은 무시한다.
        /// 무적을 먼저 줄인 뒤 되살리므로, 이 Tick에서 부활한 유닛의 무적은 줄지 않고 온전히 시작한다.
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (!(deltaTime > 0f))
            {
                return;
            }

            // 부활 이벤트를 듣는 쪽이 목록을 바꿀 수 있으므로, 대상을 먼저 모은 뒤 되살린다.
            // 무적과 기절을 줄이는 일은 이벤트를 올리지 않으므로 이 순회 안에서 해도 된다.
            dueForRevive.Clear();
            foreach (var unit in units)
            {
                unit.TickInvincibility(deltaTime);
                unit.TickStun(deltaTime);

                if (!autoReviveRemaining.TryGetValue(unit, out var remaining))
                {
                    continue;
                }

                remaining -= deltaTime;
                autoReviveRemaining[unit] = remaining;
                if (remaining <= 0f)
                {
                    dueForRevive.Add(unit);
                }
            }

            foreach (var unit in dueForRevive)
            {
                // 앞선 부활의 이벤트를 듣는 쪽이 이 유닛의 타이머를 없애거나 다시 시작했을 수 있다.
                if (autoReviveRemaining.TryGetValue(unit, out var remaining) && remaining <= 0f)
                {
                    Revive(unit);
                }
            }

            dueForRevive.Clear();
            Ticked?.Invoke(deltaTime);
        }

        private int Count(Team team, UnitLifeState state)
        {
            var count = 0;
            foreach (var unit in units)
            {
                if (unit.Team == team && unit.State == state)
                {
                    count++;
                }
            }

            return count;
        }

        private void OnUnitDowned(Unit unit)
        {
            if (unit.Definition.AutoRevive)
            {
                autoReviveRemaining[unit] = unit.Definition.AutoReviveDelay;
            }

            UnitDowned?.Invoke(unit);
        }

        private void OnUnitRevived(Unit unit)
        {
            autoReviveRemaining.Remove(unit);
            UnitRevived?.Invoke(unit);
        }

        private void OnUnitRemoved(Unit unit)
        {
            autoReviveRemaining.Remove(unit);
            units.Remove(unit);
            unitsById.Remove(unit.Id);
            unit.Downed -= OnUnitDowned;
            unit.Revived -= OnUnitRevived;
            unit.Removed -= OnUnitRemoved;
            UnitRemoved?.Invoke(unit);
        }
    }
}
