using System.Collections.Generic;
using Game.Core;
using Game.Runtime;
using UnityEngine;

namespace Game.MatchFlow
{
    /// <summary>
    /// 맵의 컨베이어(#360)를 판에 맞춰 돌린다. 맵 프리팹의 Conveyors에 하나 있다. 도는 벨트 위의 일반 적만 적 입구 쪽으로 민다.
    /// 플레이어는 밀지 않고, 보스와 보스가 만든 것(북, 포탑, 별)은 밀리지 않는 정의(ImmuneToPush)라 밀지 않는다.
    /// 판을 가진 쪽(서버, 혼자 하는 판)에서만 돈다. 클라는 서버가 보내는 적의 위치와 컨베이어의 상태(DeviceSync)만 받는다.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-5)] // 넣은 이동을 같은 프레임의 UnitMotorDriver(0)가 쓰게 먼저 돈다.
    public sealed class ConveyorField : MonoBehaviour
    {
        private readonly List<Unit> enemies = new List<Unit>();
        private ConveyorLink[] links;
        private MatchRunner runner;
        private Match match;

        private void Awake()
        {
            links = GetComponentsInChildren<ConveyorLink>(true);
        }

        private void Update()
        {
            if (runner == null)
            {
                runner = FindAnyObjectByType<MatchRunner>();
            }

            if (runner != null)
            {
                Step(runner.Current, Time.deltaTime);
            }
        }

        internal void Step(Match current, float deltaTime)
        {
            var running = current != null && current.State == MatchState.InProgress;
            if (!ReferenceEquals(match, current) || (match != null && !running))
            {
                // 새 판이거나 판이 끝났다. 끝난 뒤에 도는 모습이 남지 않게 모두 멈춘다.
                match = current;
                foreach (var link in links)
                {
                    link.Conveyor.Reset();
                }
            }

            if (!running)
            {
                return;
            }

            foreach (var link in links)
            {
                link.Conveyor.Tick(deltaTime);
                if (link.Conveyor.State == ConveyorState.Running)
                {
                    Push(link, deltaTime);
                }
            }
        }

        // 띄워진 적과 돌진에 끌려가는 적은 밀지 않는다.
        private void Push(ConveyorLink link, float deltaTime)
        {
            var move = link.Direction * (link.Conveyor.Settings.Speed * deltaTime);
            match.Registry.GetUnits(Team.Enemy, UnitLifeState.Alive, enemies);
            foreach (var enemy in enemies)
            {
                if (!enemy.Definition.ImmuneToPush && !enemy.IsHeld && link.IsOnBelt(enemy.Position.ToUnity())
                    && UnitLink.TryFind(enemy, out var body) && body.TryGetComponent<UnitMotorDriver>(out var motor)
                    && !motor.IsLaunched)
                {
                    motor.AddDisplacement(move);
                }
            }
        }
    }
}
