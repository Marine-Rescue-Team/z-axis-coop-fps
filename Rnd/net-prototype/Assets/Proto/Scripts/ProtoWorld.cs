using Unity.AI.Navigation;
using UnityEngine;

namespace Proto
{
    /// <summary>
    /// 검증용 고정 맵. 서버와 클라이언트가 같은 코드로 같은 지형을 만든다.
    /// 거점은 왼쪽 아래, 적 입구는 오른쪽 세 곳 (기획의 하역장 배치를 단순화).
    /// </summary>
    public static class ProtoWorld
    {
        public static readonly Vector3 GatePosition = new Vector3(-30f, 0f, -30f);
        public static readonly Vector3 RevivePoint = new Vector3(-24f, 0f, -24f);
        public static readonly Vector3 IciclePosition = new Vector3(0f, 0f, 0f);

        public static readonly Vector3[] Entrances =
        {
            new Vector3(35f, 0f, 25f),
            new Vector3(35f, 0f, 0f),
            new Vector3(35f, 0f, -25f),
        };

        static GameObject root;
        static Material baseMaterial; // URP Lit. 빌드에 포함되도록 씬(NetworkManager)이 참조하는 에셋을 받는다

        public static void Build(bool bakeNavMesh, Material material)
        {
            if (root != null) return;
            baseMaterial = material;
            root = new GameObject("World");

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.SetParent(root.transform);
            ground.transform.localScale = new Vector3(8f, 1f, 8f); // 80m x 80m
            Paint(ground, new Color(0.75f, 0.8f, 0.85f));

            var gate = Box("Gate", GatePosition + new Vector3(0f, 2f, 0f), new Vector3(6f, 4f, 2f), new Color(0.9f, 0.7f, 0.2f));
            gate.transform.rotation = Quaternion.Euler(0f, 45f, 0f);

            // 고정 엄폐물 (상자 더미)
            Box("Crates1", new Vector3(10f, 1.5f, 12f), new Vector3(4f, 3f, 4f), new Color(0.5f, 0.35f, 0.2f));
            Box("Crates2", new Vector3(12f, 1.5f, -10f), new Vector3(4f, 3f, 6f), new Color(0.5f, 0.35f, 0.2f));
            Box("Crates3", new Vector3(-8f, 1.5f, 4f), new Vector3(6f, 3f, 3f), new Color(0.5f, 0.35f, 0.2f));

            if (bakeNavMesh)
            {
                var surface = root.AddComponent<NavMeshSurface>();
                surface.collectObjects = CollectObjects.Children;
                surface.BuildNavMesh();
            }
        }

        static GameObject Box(string name, Vector3 position, Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(root.transform);
            go.transform.position = position;
            go.transform.localScale = size;
            Paint(go, color);
            return go;
        }

        public static void Paint(GameObject go, Color color)
        {
            if (Application.isBatchMode) return; // 헤드리스는 그리지 않는다
            var r = go.GetComponent<Renderer>();
            if (r == null || baseMaterial == null) return;
            // CreatePrimitive의 기본 머티리얼(Standard 셰이더)은 URP 빌드에서 빠져 분홍색이 된다
            r.sharedMaterial = new Material(baseMaterial) { color = color };
        }
    }
}
