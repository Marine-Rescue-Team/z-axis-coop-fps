using System.IO;
using kcp2k;
using Mirror;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace Proto.EditorTools
{
    /// <summary>
    /// 검증용 씬과 프리팹을 코드로 만들고, 서버(Linux 헤드리스)와 클라이언트(Windows)를 빌드한다.
    /// 배치 모드: -executeMethod Proto.EditorTools.ProtoSetup.SetupAll / BuildServerLinux / BuildClientWindows
    /// </summary>
    public static class ProtoSetup
    {
        const string Root = "Assets/Proto";
        const string ScenePath = Root + "/Proto.unity";
        const string PrefabDir = Root + "/Prefabs";
        const string MaterialDir = Root + "/Materials";

        [MenuItem("Proto/Setup All")]
        public static void SetupAll()
        {
            Directory.CreateDirectory(PrefabDir);
            Directory.CreateDirectory(MaterialDir);

            var projectile = CreateProjectilePrefab();
            var box = CreateBoxPrefab();
            var plate = CreatePlatePrefab();
            var player = CreatePlayerPrefab(projectile, box);
            var enemy = CreateEnemyPrefab();
            var icicle = CreateIciclePrefab();
            CreateScene(player, enemy, icicle, projectile, box, plate);

            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 960;
            PlayerSettings.defaultScreenHeight = 540;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.visibleInBackground = true;

            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[PROTO] Setup complete");
        }

        static Material Mat(string name, Color color)
        {
            var path = $"{MaterialDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.color = color;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static GameObject CreatePlayerPrefab(GameObject projectile, GameObject box)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "ProtoPlayer";
            go.GetComponent<Renderer>().sharedMaterial = Mat("Player", new Color(0.2f, 0.5f, 1f));
            go.AddComponent<NetworkIdentity>();
            var nt = go.AddComponent<NetworkTransformUnreliable>();
            nt.syncDirection = SyncDirection.ClientToServer; // 내 PC가 이동을 확정
            nt.syncScale = false;
            nt.syncInterval = 1f / 30f;
            go.AddComponent<ProtoPlayer>();
            // 키네마틱 Rigidbody: 서버에서 발판 트리거(OnTriggerEnter)를 받기 위해 필요. 이동은 그대로 내 PC가 확정
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            var actions = go.AddComponent<ProtoPlayerActions>();
            actions.projectilePrefab = projectile;
            actions.boxPrefab = box;
            return Save(go, "ProtoPlayer");
        }

        static GameObject CreateEnemyPrefab()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "ProtoEnemy";
            go.GetComponent<Renderer>().sharedMaterial = Mat("Enemy", new Color(0.9f, 0.25f, 0.2f));
            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.5f;
            agent.height = 2f;
            agent.baseOffset = 1f;
            go.AddComponent<NetworkIdentity>();
            var nt = go.AddComponent<NetworkTransformUnreliable>();
            nt.syncDirection = SyncDirection.ServerToClient; // 서버가 이동을 확정
            nt.syncScale = false;
            nt.compressRotation = true;
            nt.syncInterval = 1f / 15f; // 15Hz
            go.AddComponent<ProtoEnemy>();
            return Save(go, "ProtoEnemy");
        }

        static GameObject CreateIciclePrefab()
        {
            var go = new GameObject("ProtoIcicle");
            go.AddComponent<NetworkIdentity>();
            var icicle = go.AddComponent<ProtoIcicle>();

            var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "Visual";
            visual.transform.SetParent(go.transform, false);
            visual.transform.localScale = new Vector3(1f, 3f, 1f);
            visual.GetComponent<Renderer>().sharedMaterial = Mat("Icicle", new Color(0.6f, 0.9f, 1f));

            var disk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disk.name = "Warning";
            disk.transform.SetParent(go.transform, false);
            disk.transform.localPosition = new Vector3(0f, -2.95f, 0f);
            disk.transform.localScale = new Vector3(ProtoIcicle.Radius * 2f, 0.01f, ProtoIcicle.Radius * 2f);
            Object.DestroyImmediate(disk.GetComponent<Collider>());
            disk.GetComponent<Renderer>().sharedMaterial = Mat("Warning", new Color(1f, 0.1f, 0.1f));
            disk.SetActive(false);

            icicle.visual = visual.transform;
            icicle.warningDisk = disk.transform;
            return Save(go, "ProtoIcicle");
        }

        // 서버 물리 투사체: 서버만 시뮬레이션, 클라는 위치만 받음 (프리팹은 키네마틱, 서버가 OnStartServer에서 풂)
        static GameObject CreateProjectilePrefab()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "ProtoProjectile";
            go.transform.localScale = Vector3.one * 0.4f;
            go.GetComponent<Renderer>().sharedMaterial = Mat("Projectile", new Color(1f, 0.85f, 0.2f));
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.mass = 0.3f;
            go.AddComponent<NetworkIdentity>();
            var nt = go.AddComponent<NetworkTransformUnreliable>();
            nt.syncDirection = SyncDirection.ServerToClient;
            nt.syncRotation = false;
            nt.syncScale = false;
            nt.syncInterval = 1f / 30f;
            go.AddComponent<ProtoProjectile>();
            return Save(go, "ProtoProjectile");
        }

        static GameObject CreateBoxPrefab()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "ProtoBox";
            go.transform.localScale = Vector3.one * 1.2f;
            go.GetComponent<Renderer>().sharedMaterial = Mat("Box", new Color(0.55f, 0.75f, 0.35f));
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.mass = 2f;
            go.AddComponent<NetworkIdentity>();
            var nt = go.AddComponent<NetworkTransformUnreliable>();
            nt.syncDirection = SyncDirection.ServerToClient;
            nt.syncScale = false;
            nt.syncInterval = 1f / 20f;
            go.AddComponent<ProtoBox>();
            return Save(go, "ProtoBox");
        }

        // 트리거 발판 + 문. 발판은 (4, 0, 8), 문은 (-12, 1.5, -4)에 놓인다 (문은 발판의 자식)
        static GameObject CreatePlatePrefab()
        {
            var go = new GameObject("ProtoPlate");
            var trigger = go.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(3f, 1f, 3f);
            trigger.center = new Vector3(0f, 0.5f, 0f);
            go.AddComponent<NetworkIdentity>();
            var plate = go.AddComponent<ProtoPlate>();

            var pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pad.name = "Pad";
            Object.DestroyImmediate(pad.GetComponent<Collider>());
            pad.transform.SetParent(go.transform, false);
            pad.transform.localScale = new Vector3(3f, 0.05f, 3f);
            pad.GetComponent<Renderer>().sharedMaterial = Mat("Plate", new Color(1f, 0.85f, 0.2f));

            var door = GameObject.CreatePrimitive(PrimitiveType.Cube);
            door.name = "Door";
            door.transform.SetParent(go.transform, false);
            door.transform.localPosition = new Vector3(-16f, 1.5f, -12f);
            door.transform.localScale = new Vector3(1f, 3f, 10f);
            door.GetComponent<Renderer>().sharedMaterial = Mat("Door", new Color(0.35f, 0.35f, 0.45f));
            var obstacle = door.AddComponent<NavMeshObstacle>();
            obstacle.carving = true;

            plate.door = door.transform;
            plate.plateRenderer = pad.GetComponent<Renderer>();
            return Save(go, "ProtoPlate");
        }

        static GameObject Save(GameObject go, string name)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/{name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        static void CreateScene(GameObject player, GameObject enemy, GameObject icicle, GameObject projectile, GameObject box, GameObject plate)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var cam = Camera.main;
            cam.transform.position = new Vector3(0f, 45f, -50f);
            cam.transform.rotation = Quaternion.Euler(45f, 0f, 0f);

            var nm = new GameObject("NetworkManager");
            nm.AddComponent<KcpTransport>();
            var manager = nm.AddComponent<ProtoNetworkManager>();
            manager.playerPrefab = player;
            manager.enemyPrefab = enemy;
            manager.iciclePrefab = icicle;
            manager.worldMaterial = Mat("World", Color.white);
            manager.spawnPrefabs.Add(enemy);
            manager.spawnPrefabs.Add(icicle);
            manager.spawnPrefabs.Add(projectile);
            manager.spawnPrefabs.Add(box);
            manager.spawnPrefabs.Add(plate);
            manager.platePrefab = plate;
            manager.headlessStartMode = HeadlessStartOptions.DoNothing; // -mode 인자로 정한다
            // 접속 화면은 ProtoDemoUI가 실행 중에 붙는다 (Mirror 기본 HUD는 Host 버튼이 있어 쓰지 않는다)

            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        // ---------- 빌드 ----------

        /// <summary>R&D·개발용 서버. Windows 헤드리스(Dedicated Server) 빌드.</summary>
        [MenuItem("Proto/Build Server (Windows)")]
        public static void BuildServerWindows()
        {
            Build(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                target = BuildTarget.StandaloneWindows64,
                subtarget = (int)StandaloneBuildSubtarget.Server,
                locationPathName = "dist/server/proto-server.exe",
            });
        }

        /// <summary>배포용 서버. Linux 헤드리스 빌드. 결과(dist/server-linux)는 커밋하지 않는다.</summary>
        [MenuItem("Proto/Build Server (Linux, 배포용)")]
        public static void BuildServerLinux()
        {
            Build(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                target = BuildTarget.StandaloneLinux64,
                subtarget = (int)StandaloneBuildSubtarget.Server,
                locationPathName = "dist/server-linux/proto-server.x86_64",
            });
        }

        [MenuItem("Proto/Build Client (Windows)")]
        public static void BuildClientWindows()
        {
            Build(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                target = BuildTarget.StandaloneWindows64,
                subtarget = (int)StandaloneBuildSubtarget.Player,
                locationPathName = "dist/client/proto.exe",
            });
        }

        static void Build(BuildPlayerOptions options)
        {
            var report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log($"[PROTO] BUILD {options.target} {s.result} size={s.totalSize / (1024 * 1024)}MB time={s.totalTime.TotalSeconds:0}s errors={s.totalErrors}");
            if (Application.isBatchMode && s.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}
