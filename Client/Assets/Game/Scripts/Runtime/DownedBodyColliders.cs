using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// "쓰러진 적의 몸은 판정에서 빠진다" 규칙을 두는 한 곳. UnitLink가 하나씩 가지고, 연결·쓰러짐·부활·연결 해제 때 Refresh를 부른다.
    /// 쓰러진 적(Team.Enemy, Downed)이면 UnitLink 오브젝트와 자식의 켜진 콜라이더(CharacterController 포함) 가운데
    /// 트리거가 아닌 것을 끈다. 그래서 플레이어의 이동(걷기·점프·돌진)을 막지 않고, 레이캐스트·캐스트(사격, 나중의 투사체)에도 맞지 않는다.
    /// 끈 것만 기억해 두었다가 되살아나거나 연결이 풀리면 그것만 다시 켠다(처음부터 꺼져 있던 콜라이더는 켜지 않는다).
    /// 트리거는 건드리지 않는다(사격·돌진 판정은 트리거를 보지 않는다). 렌더러도 그대로라 쓰러진 표시는 보인다.
    /// 자식 가운데 다른 UnitLink 아래에 있는 콜라이더는 그 링크의 몫이라 건드리지 않는다.
    /// Physics.IgnoreCollision이나 레이어를 바꾸지 않고 끄는 이유: CharacterController는 주변 콜라이더를 캐시해 두어
    /// 무시 설정이 바로 듣지 않고(#77), 레이어는 프로젝트 설정을 고쳐야 한다.
    /// 쓰러진 플레이어는 이 규칙에 들지 않는다. 나중에 래그돌을 붙이면 래그돌의 몸도 여기서 빼면 된다.
    /// </summary>
    internal sealed class DownedBodyColliders
    {
        private static readonly List<Collider> Found = new List<Collider>();

        private readonly List<Collider> disabled = new List<Collider>();
        private bool excluding;

        /// <summary>이 유닛의 몸을 판정에서 빼야 하는지. 쓰러진 적이면 true. null이거나 제거된 유닛은 false.</summary>
        public static bool ShouldExclude(Unit unit)
        {
            return unit != null && !unit.IsRemoved && unit.Team == Team.Enemy && unit.State == UnitLifeState.Downed;
        }

        /// <summary>owner에 연결된 유닛의 지금 상태에 맞춰 몸을 빼거나 되돌린다. 여러 번 불러도 된다.</summary>
        public void Refresh(UnitLink owner)
        {
            if (owner != null && ShouldExclude(owner.Unit))
            {
                Exclude(owner);
            }
            else
            {
                Restore();
            }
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
                if (!collider.enabled || collider.isTrigger || collider.GetComponentInParent<UnitLink>(true) != owner)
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
