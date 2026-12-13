using Game.Core;
using Game.Runtime;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 적이 향할 대상을 알려 주는 씬 컴포넌트. 적 오브젝트는 이것만 보고 거점과 지금 판의 유닛 목록을 얻는다.
    /// 한 판 연결(MatchRunner)을 직접 알지 않는다. 지금 판과 그 UnitRegistry는 바깥(웨이브 쪽)이 SetMatch로 넣는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyContext : MonoBehaviour
    {
        [Tooltip("적이 공격하러 가는 거점.")]
        [SerializeField] private GateLink gate;

        [Tooltip("거점까지의 거리를 재는 콜라이더. ClosestPoint를 쓰므로 Box·Sphere·Capsule 또는 볼록 Mesh여야 한다.")]
        [SerializeField] private Collider gateCollider;

        public GateLink Gate => gate;

        public Collider GateCollider => gateCollider;

        /// <summary>지금 판의 거점. 거점 오브젝트가 없거나 아직 연결 전이면 null.</summary>
        public IDamageable GateTarget => gate != null ? gate.Gate : null;

        /// <summary>지금 판의 유닛 목록. 판이 만들어지기 전이면 null.</summary>
        public UnitRegistry Registry { get; private set; }

        /// <summary>지금 판. 바깥(웨이브 쪽)이 SetMatch로 넣기 전이면 null.</summary>
        public Match Match { get; private set; }

        /// <summary>새 판을 받을 때마다 올라간다. 투척물이 발사된 판을 식별하는 데 쓴다.</summary>
        public int MatchGeneration { get; private set; }

        /// <summary>지금 판이 진행 중인지. 판 정보가 아직 없으면(SetMatch 전) 진행 중으로 본다.</summary>
        public bool IsMatchInProgress => Match == null || Match.State == MatchState.InProgress;

        /// <summary>거점을 코드에서 넣는다(빌더, 테스트). 인스펙터 값을 덮어쓴다.</summary>
        public void SetGate(GateLink gateLink, Collider collider)
        {
            gate = gateLink;
            gateCollider = collider;
        }

        /// <summary>새 판마다 그 판의 UnitRegistry를 넣는다. 판이 없으면 null.</summary>
        public void SetRegistry(UnitRegistry registry)
        {
            Registry = registry;
        }

        /// <summary>새 판과 그 판의 UnitRegistry를 넣고 세대를 올린다. 같은 판을 다시 넣어도 세대는 유지한다.</summary>
        public void SetMatch(Match match)
        {
            if (match != null && !ReferenceEquals(Match, match))
            {
                MatchGeneration++;
            }

            Match = match;
            Registry = match?.Registry;
        }
    }
}
