using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// "쓰러진 캐릭터와 제거된 적의 몸은 판정에서 빠진다" 규칙을 두는 한 곳. UnitLink가 하나씩 가지고, 연결·쓰러짐·부활·연결 해제 때 Refresh를 부른다.
    /// 쓰러진 적·플레이어(Downed, 제거되지 않음)나 제거된 적(IsRemoved)이면 UnitLink 오브젝트와 자식의 켜진 콜라이더(CharacterController 포함) 가운데
    /// 트리거가 아닌 것을 끈다. 그래서 다른 캐릭터의 이동(걷기·점프·돌진)을 막지 않고, 레이캐스트·캐스트(사격, 투사체, 넉백, 범위·시야 판정)에도 맞지 않는다.
    /// 끈 것만 기억해 두었다가 되살아나거나, 제거되지 않은 채 연결이 풀리거나, 빼지 않을 유닛이 새로 연결되면 그것만 다시 켠다
    /// (처음부터 꺼져 있던 콜라이더는 켜지 않는다).
    /// 제거돼 연결이 풀린 적의 몸은 뺀 채로 둔다. 실제 적은 쓰러지자마자 제거되고(removeOnDowned), 쓰러지는 연출 동안 오브젝트가
    /// 남아 있어도 시체가 이동·사격을 막지 않아야 하기 때문이다. 같은 오브젝트에 새 유닛을 연결하면(새 판, 풀 재사용) 그 유닛의 상태를 따른다.
    /// 제거된 플레이어(판에서 빠짐)는 되돌린다. 쓰러진 채 제거돼도 같다.
    /// 쓰러진 플레이어(#266): CharacterController가 꺼지므로 UnitMotorDriver가 스텝을 건너뛰어 그 자리에 멈춘다(중력으로 내려가지 않는다).
    /// 그래서 끄기 직전에 한 번 아래로 훑어 바닥에 내려놓는다(SettleOnGround). 공중(점프, 낙하, 넉백)에서 쓰러져도 캡슐과 그 자식의 쓰러짐 표시,
    /// Unit.Position(바로 맞춘다)이 바닥에 놓인다. 바닥은 트리거가 아니고 유닛(UnitLink 아래)이 아닌 충돌체다(부서지는 상자 포함, 다른 캐릭터 제외).
    /// 아래 MaxSettleDistance 안에 바닥이 없으면(맵 밖) 제자리에 둔다. 쓰러진 뒤 밑의 바닥이 사라져도 다시 내려가지 않는다.
    /// 적은 내려놓지 않는다(#79 그대로. 실제 적은 쓰러지자마자 제거된다).
    /// 부활하면 UnitLink가 부활 자리로 옮긴 뒤 켠다. 유닛 이벤트로 정하므로 내 캐릭터·남의 캐릭터·그래픽 없는 실행이 모두 같다.
    /// 트리거는 건드리지 않는다(사격·돌진 판정은 트리거를 보지 않는다). 렌더러도 그대로라 쓰러진 표시는 보인다.
    /// 자식 가운데 다른 UnitLink 아래에 있는 콜라이더는 그 링크의 몫이라 건드리지 않는다.
    /// Physics.IgnoreCollision이나 레이어를 바꾸지 않고 끄는 이유: CharacterController는 주변 콜라이더를 캐시해 두어
    /// 무시 설정이 바로 듣지 않고(#77), 레이어는 프로젝트 설정을 고쳐야 한다.
    /// 래그돌의 뼈 충돌체(CharacterRagdoll, #264)는 건드리지 않는다.
    /// 래그돌이 스스로 켜고 끄며 캐릭터와의 충돌을 따로 끄므로, 여기서 끈 것으로 기억했다가 부활 때 켜면 서 있는 몸에 충돌체가 남는다.
    /// </summary>
    internal sealed class DownedBodyColliders
    {
        private static readonly List<Collider> Found = new List<Collider>();
        private static readonly RaycastHit[] GroundHits = new RaycastHit[32];

        /// <summary>쓰러진 플레이어를 내려놓을 바닥을 찾는 최대 거리, m. 이 안에 바닥이 없으면(맵 밖) 제자리에 둔다.</summary>
        internal const float MaxSettleDistance = 100f;

        // 이보다 짧게(m) 내려가야 하면 이미 서 있는 것으로 보고 옮기지 않는다(평지에서 쓰러지면 이동 0).
        private const float SettleTolerance = 1e-3f;

        private readonly List<Collider> disabled = new List<Collider>();
        private bool excluding;

        /// <summary>
        /// 이 유닛의 몸을 판정에서 빼야 하는지. 쓰러졌거나 제거된 적, 제거되지 않은 쓰러진 플레이어면 true. 그 밖(null 포함)은 false.
        /// </summary>
        public static bool ShouldExclude(Unit unit)
        {
            if (unit == null)
            {
                return false;
            }

            switch (unit.Team)
            {
                case Team.Enemy:
                    return unit.IsRemoved || unit.State == UnitLifeState.Downed;
                case Team.Player:
                    return !unit.IsRemoved && unit.State == UnitLifeState.Downed;
                default:
                    return false;
            }
        }

        /// <summary>
        /// unit의 지금 상태에 맞춰 owner의 몸을 빼거나 되돌린다. 여러 번 불러도 된다.
        /// unit은 owner에 연결된 유닛, 제거돼 연결이 풀릴 때는 그 제거된 유닛, 그 밖의 연결 해제 뒤에는 null(되돌린다)이다.
        /// </summary>
        public void Refresh(UnitLink owner, Unit unit)
        {
            if (owner != null && ShouldExclude(unit))
            {
                var drop = !excluding && unit.Team == Team.Player ? GroundDrop(owner) : 0f;
                Exclude(owner);
                if (drop > 0f)
                {
                    // 컨트롤러를 끈 뒤에 옮긴다(켜진 컨트롤러는 transform을 직접 옮기면 이전 위치로 되돌릴 수 있다).
                    owner.transform.position += Vector3.down * drop;
                    owner.SyncPosition();
                }
            }
            else
            {
                Restore();
            }
        }

        /// <summary>
        /// 켜진 CharacterController의 바닥 반구를 아래로 훑어, 서 있는 높이(캡슐 바닥이 바닥 + skinWidth)까지 내려가야 할 거리를 잰다.
        /// 바닥은 트리거가 아니고 유닛(UnitLink 아래)이 아닌 충돌체다. 이미 서 있거나, 바닥이 없거나, 컨트롤러가 없거나 꺼져 있으면 0.
        /// </summary>
        internal static float GroundDrop(UnitLink owner)
        {
            if (!owner.TryGetComponent<CharacterController>(out var controller) || !controller.enabled)
            {
                return 0f;
            }

            var scale = owner.transform.lossyScale;
            var radius = controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            var halfHeight = Mathf.Max(controller.height * Mathf.Abs(scale.y) * 0.5f, radius);
            var bottomSphere = owner.transform.TransformPoint(controller.center) + Vector3.down * (halfHeight - radius);
            var count = Physics.SphereCastNonAlloc(bottomSphere, radius, Vector3.down, GroundHits, MaxSettleDistance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var nearest = float.PositiveInfinity;
            for (var i = 0; i < count; i++)
            {
                var hit = GroundHits[i];
                GroundHits[i] = default;
                // 처음부터 겹친 것(distance 0)은 밑의 바닥이 아니다.
                if (hit.distance > 0f && hit.distance < nearest && hit.collider.GetComponentInParent<UnitLink>() == null)
                {
                    nearest = hit.distance;
                }
            }

            var drop = nearest - controller.skinWidth;
            return float.IsInfinity(nearest) || drop <= SettleTolerance ? 0f : drop;
        }

        private void Exclude(UnitLink owner)
        {
            if (excluding)
            {
                return;
            }

            excluding = true;
            owner.GetComponentsInChildren(true, Found);
            foreach (var collider in Found)
            {
                if (!collider.enabled || collider.isTrigger || collider.GetComponentInParent<UnitLink>(true) != owner ||
                    Feedback.CharacterRagdoll.IsRagdollPart(collider))
                {
                    continue;
                }

                collider.enabled = false;
                disabled.Add(collider);
            }

            Found.Clear();
        }

        private void Restore()
        {
            if (!excluding)
            {
                return;
            }

            excluding = false;
            foreach (var collider in disabled)
            {
                // 그 사이 파괴된 콜라이더는 건너뛴다. Unity 오브젝트라 !=로 판정한다.
                if (collider != null)
                {
                    collider.enabled = true;
                }
            }

            disabled.Clear();
        }
    }
}
