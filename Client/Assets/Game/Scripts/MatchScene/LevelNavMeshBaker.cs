using Unity.AI.Navigation;
using UnityEngine;

namespace Game.MatchScene
{
    /// <summary>
    /// 씬이 시작될 때 맵의 NavMeshSurface를 굽는다. 구운 NavMesh 데이터를 커밋하지 않기 위해서다
    /// (개발 씬 EnemyWaveDev의 부트스트랩과 같은 방식). 맵 지오메트리만 모으도록 NavMeshSurface를 설정해 둔다.
    /// 적은 판이 시작되고 몇 초 뒤에 나오므로 Awake에서 한 번 구우면 된다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LevelNavMeshBaker : MonoBehaviour
    {
        [Tooltip("시작할 때 구울 NavMeshSurface. 비우면 같은 오브젝트에서 찾는다.")]
        [SerializeField] private NavMeshSurface surface;

        public NavMeshSurface Surface => surface;

        private void Awake()
        {
            if (surface == null)
            {
                surface = GetComponent<NavMeshSurface>();
            }

            if (surface == null)
            {
                Debug.LogWarning("LevelNavMeshBaker: NavMeshSurface가 비어 있어 적이 곧장 거점으로 간다.", this);
                return;
            }

            surface.BuildNavMesh();
        }
    }
}
