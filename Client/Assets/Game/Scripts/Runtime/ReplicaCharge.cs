using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 내 PC가 뿔 들이받기로 자기 캐릭터를 옮기는 부분(#195). 누른 프레임에 시작한다(#298). EmberKitDriver가 하나 가진다. 피해, 끌고 가기, 상자 부수기는 하지 않는다.
    /// 서버가 옮기고 부수는 적과 상자는 왕복 지연만큼 늦게 바뀌므로, 돌진하는 동안 그 몸에 걸리지 않게 충돌을 끈다.
    /// 돌진이 끝나면 몸이 떨어진 것부터 다시 부딪힌다. 끌려가지 않는 적(ImmuneToPush, 보스)에는 혼자 하는 판과 같이 막힌다.
    /// </summary>
    internal sealed class ReplicaCharge : ICharge
    {
        private readonly ChargeMotion motion = new ChargeMotion();
        private readonly HashSet<DestructibleLink> hitCrates = new HashSet<DestructibleLink>();
        private readonly List<Collider> passing = new List<Collider>();
        private float wallStopAngle;
        private float remaining;

        public bool IsCharging => remaining > 0f;

        /// <summary>이번 프레임에 돌진 이동이 있었는지(지속이 이번에 끝났어도).</summary>
        public bool Moved => motion.Moved;

        public System.Numerics.Vector3 ChargeDirection { get; private set; } = System.Numerics.Vector3.UnitZ;

        public System.Numerics.Vector3 ChargeStep => motion.Step;

        /// <summary>쓰지 않는다. 상자는 서버가 부순다(ChargeSweep.BeforeMove에 HitCrate를 넘긴다).</summary>
        public ChargeBreaker Breaker => null;

        public void Start(System.Numerics.Vector3 direction, float duration)
        {
            ChargeDirection = direction;
            remaining = duration;
            hitCrates.Clear();
            motion.Begin();
        }

        public void Stop()
        {
            remaining = 0f;
        }

        public void Tick(float deltaTime, EmberKitDefinition definition, CharacterController controller)
        {
            motion.Clear();
            wallStopAngle = definition.ChargeWallStopAngle;
            if (IsCharging && deltaTime > 0f)
            {
                PassEnemies(controller);
                var moveTime = Mathf.Min(deltaTime, remaining);
                remaining -= moveTime;
                motion.Advance(ChargeDirection, definition.ChargeSpeed, moveTime);
            }
            else if (passing.Count > 0)
            {
                Restore(controller, onlySeparated: true);
            }
        }

        public bool TryStopAtWall(System.Numerics.Vector3 surfaceNormal)
        {
            if (!IsCharging || !ChargeWallRule.IsBlockedHeadOn(ChargeDirection, surfaceNormal, wallStopAngle))
            {
                return false;
            }

            Stop();
            return true;
        }

        /// <summary>상자에 닿았다. 이번 돌진에 처음 닿은 상자면 지나갈 수 있게 하고 잠깐 멈춘 뒤 true.</summary>
        public bool HitCrate(DestructibleLink crate, float distance, float pause, CharacterController controller)
        {
            if (!hitCrates.Add(crate))
            {
                return false;
            }

            foreach (var part in crate.GetComponentsInChildren<Collider>())
            {
                Pass(controller, part);
            }

            motion.PauseAt(distance, pause);
            return true;
        }

        /// <summary>돌진을 버리고 꺼 둔 충돌을 모두 되돌린다.</summary>
        public void Reset(CharacterController controller)
        {
            Stop();
            motion.Clear();
            Restore(controller, onlySeparated: false);
        }

        private void PassEnemies(CharacterController controller)
        {
            foreach (var link in UnitLink.Linked)
            {
                if (link != null && link.Unit.Team == Team.Enemy && !link.Unit.Definition.ImmuneToPush
                    && link.TryGetComponent<CharacterController>(out var body))
                {
                    Pass(controller, body);
                }
            }
        }

        private void Pass(CharacterController controller, Collider other)
        {
            // 바깥에서 이미 꺼 둔 충돌은 맡지 않는다. 돌진이 끝나도 되돌리지 않는다.
            if (controller != null && !passing.Contains(other) && !Physics.GetIgnoreCollision(controller, other))
            {
                Physics.IgnoreCollision(controller, other, true);
                passing.Add(other);
            }
        }

        private void Restore(CharacterController controller, bool onlySeparated)
        {
            for (var i = passing.Count - 1; i >= 0; i--)
            {
                var other = passing[i];
                if (other != null && controller != null)
                {
                    if (onlySeparated && other.enabled && other.bounds.Intersects(controller.bounds))
                    {
                        continue;
                    }

                    Physics.IgnoreCollision(controller, other, false);
                }

                passing.RemoveAt(i);
            }
        }
    }
}
