using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Game.Core;
using Game.Data;
using Game.Enemies;
using Game.MatchFlow;
using Game.MatchScene;
using Game.Pooling;
using Game.Runtime;
using Game.Runtime.Feedback;
using Game.Waves;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Game.Maps.Editor
{
    /// <summary>
    /// 하역장(#54) 더미 맵 프리팹과 한 판을 할 수 있는 개발 씬을 만든다. 배치는 데이터 파일(Data/Maps/LoadingDock.json). 여러 번 돌려도 같은 결과를 낸다.
    /// NavMesh는 굽지 않는다. 맵 프리팹의 LevelNavMeshBaker가 플레이를 시작할 때 굽는다(구운 데이터를 커밋하지 않기 위해).
    /// 다시 빌드할 때 프리팹 안의 오브젝트는 이름으로 짝지어지므로, 모든 오브젝트 이름을 프리팹 전체에서 고유하게 짓는다.
    /// </summary>
    internal enum MapBuildStatus
    {
        Built,
        Problems,
        Cancelled,
        Failed,
    }

    /// <summary>LoadingDockBuilder.BuildForEditor의 결과: 상태, 창에 보일 한 줄, 배치 문제(Problems일 때).</summary>
    internal sealed class MapBuildResult
    {
        public MapBuildResult(MapBuildStatus status, string message, IReadOnlyList<string> problems)
        {
            Status = status;
            Message = message;
            Problems = problems;
        }

        public MapBuildStatus Status { get; }
        public string Message { get; }
        public IReadOnlyList<string> Problems { get; }

        public static MapBuildResult Of(MapBuildStatus status, string message) =>
            new MapBuildResult(status, message, Array.Empty<string>());
    }

    public static class LoadingDockBuilder
    {
        private const string GameFolder = "Assets/Game";
        private const string PrefabFolder = GameFolder + "/Prefabs";
        private const string MapFolder = PrefabFolder + "/Maps";
        private const string MaterialFolder = MapFolder + "/Materials";
        internal const string MapPrefabPath = MapFolder + "/LoadingDock.prefab";

        private const string DevFolder = GameFolder + "/Scenes/Dev";
        private const string SceneFolder = DevFolder + "/LoadingDock";
        internal const string ScenePath = SceneFolder + "/LoadingDockDev.unity";
        internal const string RoundPath = SceneFolder + "/LoadingDockRound.asset";

        internal const string WoodenCratePath = PrefabFolder + "/Crates/WoodenCrate.prefab";
        internal const string GiftCratePath = PrefabFolder + "/Crates/GiftCrate.prefab";
        private const string EmberPrefabPath = PrefabFolder + "/EmberPlayer.prefab";
        private const string HudPrefabPath = PrefabFolder + "/UI/MatchHud.prefab";
        private const string EmberUnitPath = GameFolder + "/Data/Heroes/Ember.asset";
        private const string PotbellyTypePath = GameFolder + "/Data/Enemies/PotbellyType.asset";
        private const string LankyTypePath = GameFolder + "/Data/Enemies/LankyType.asset";
        private const string GateDamagedPath = PrefabFolder + "/Feedback/FB_Gate_Damaged.prefab";
        private const string GateDestroyedPath = PrefabFolder + "/Feedback/FB_Gate_Destroyed.prefab";

        // 상자 프리팹의 한 변(m). 크기를 맞출 때 나눈다.
        private const float WoodenCrateSize = 1f;
        private const float GiftCrateSize = 0.8f;

        // 디딤판 한 칸의 높이(m). 보이기만 하므로 걷는 면(경사)과 상관없다.
        private const float StepRise = 0.2f;

        // 경사 콜라이더를 경사면 아래로 이만큼 더 두껍게 해, 아래쪽이 위층 덩어리와 받침 속에 묻히게 한다.
        private const float RampExtraThickness = 1f;

        // 바깥 바닥판은 입구 밖 공간까지 덮는다.
        private const float GroundThickness = 1f;

        // 거점 표시는 문 앞면에서 조금 앞.
        private const float GateFeedbackForward = 1.1f;

        // 트리 잎(더미): 겹친 원기둥 세 단. 아래에서 위로 지름 비율과 높이(m).
        private static readonly (float DiameterRatio, float Height)[] TreeTiers = { (1f, 1.6f), (0.72f, 1.4f), (0.42f, 1.2f) };

        [MenuItem("Game/Dev/Build Loading Dock Scene")]
        public static void Build()
        {
            // 배치 파일은 빌드할 때마다 새로 읽는다.
            BuildFrom(LoadingDockLayoutFile.Load());
        }

        /// <summary>배치로 맵 프리팹과 개발 씬을 만든다. 검사(개발 라운드 조건 포함)에서 문제가 나오면 에셋을 쓰기 전에 멈춘다.</summary>
        internal static void BuildFrom(MapLayout layout)
        {
            EnsureBuildable(layout);

            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            Write(layout);
        }

        /// <summary>
        /// 맵 편집 창의 "맵 다시 만들기". layoutPath의 파일로 BuildFrom과 같은 일을 하되, 멈춘 이유를 예외나 오류 로그가 아니라 결과로 돌려준다:
        /// 파일을 읽지 못함·배치 문제(에셋을 쓰기 전에 멈춤)·사용자가 열린 씬 저장을 취소함·빌드 중 실패(어디까지 바뀌었는지 함께).
        /// 열려 있던 씬은 닫히고, 끝나면 개발 씬(LoadingDockDev)이 열려 있다.
        /// 적 길(NavMesh)은 따로 굽지 않는다: 맵 프리팹의 LevelNavMeshBaker가 플레이를 시작할 때 새 지오메트리로 굽는다.
        /// </summary>
        internal static MapBuildResult BuildForEditor(string layoutPath)
        {
            var stopped = CheckForEditor(layoutPath, out var layout);
            if (stopped != null)
            {
                return stopped;
            }

            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return MapBuildResult.Of(MapBuildStatus.Cancelled, "열린 씬 저장을 취소해 맵을 다시 만들지 않았습니다.");
            }

            var progress = new WriteProgress();
            try
            {
                Write(layout, progress);
            }
            catch (Exception exception)
            {
                // 어느 단계의 실패든 창에 결과로 알린다(창이 예외로 멈추면 결과 상자에 이전 성공 메시지가 남는다).
                Debug.LogException(exception);
                return MapBuildResult.Of(MapBuildStatus.Failed, FailureMessage(progress, exception));
            }

            return MapBuildResult.Of(MapBuildStatus.Built, $"맵 프리팹과 개발 씬을 다시 만들었습니다. ({DateTime.Now:HH:mm:ss})");
        }

        /// <summary>
        /// BuildForEditor의 에셋을 쓰기 전 단계(파일 읽기, 배치 검사, 필요한 에셋 확인). 멈출 이유가 있으면 그 결과를, 없으면 null을 돌려준다.
        /// 아무것도 쓰지 않으므로 테스트가 실패 경로를 실제 프리팹·씬을 건드릴 걱정 없이 확인할 수 있다.
        /// </summary>
        internal static MapBuildResult CheckForEditor(string layoutPath, out MapLayout layout)
        {
            layout = null;
            try
            {
                layout = LoadingDockLayoutFile.Load(layoutPath);
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is IOException
                || exception is UnauthorizedAccessException)
            {
                return MapBuildResult.Of(MapBuildStatus.Failed, $"배치 파일을 읽지 못해 멈췄습니다. 맵은 바뀌지 않았습니다.\n{exception.Message}");
            }

            var problems = CheckBuildable(layout);
            if (problems.Count > 0)
            {
                layout = null;
                return new MapBuildResult(MapBuildStatus.Problems, $"배치 문제 {problems.Count}개로 멈췄습니다. 맵은 바뀌지 않았습니다.", problems);
            }

            var missing = RequiredAssetPaths.Where(path => string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets))).ToList();
            if (missing.Count > 0)
            {
                layout = null;
                return MapBuildResult.Of(MapBuildStatus.Failed, "필요한 에셋이 없어 멈췄습니다. 맵과 열린 씬은 바뀌지 않았습니다.\n" + string.Join("\n", missing));
            }

            return null;
        }

        private static string FailureMessage(WriteProgress progress, Exception exception)
        {
            if (progress.PrefabSaved)
            {
                return $"맵 프리팹은 새로 만들었지만 확인용 씬(LoadingDockDev)과 라운드는 예전 것일 수 있습니다. 문제를 고친 뒤 다시 만드세요.\n{exception.Message}";
            }

            return progress.SceneClosed
                ? $"맵을 만들다 멈췄습니다. 맵 프리팹과 확인용 씬은 바뀌지 않았지만 열려 있던 씬은 닫혔습니다.\n{exception.Message}"
                : $"맵을 만들기 전에 멈췄습니다. 맵은 바뀌지 않았습니다.\n{exception.Message}";
        }

        // Write가 읽는 에셋. 씬을 닫기 전에 있는지만 확인한다(읽는 것은 새 씬을 연 뒤: Write의 설명).
        private static readonly string[] RequiredAssetPaths =
        {
            WoodenCratePath, GiftCratePath, EmberPrefabPath, HudPrefabPath, EmberUnitPath, PotbellyTypePath, LankyTypePath,
            GateDamagedPath, GateDestroyedPath,
        };

        /// <summary>Write가 어디까지 했는지. 중간에 실패했을 때 무엇이 바뀌었는지 알리는 데 쓴다.</summary>
        private sealed class WriteProgress
        {
            public bool SceneClosed;
            public bool PrefabSaved;
        }

        private static void Write(MapLayout layout, WriteProgress progress = null)
        {
            progress = progress ?? new WriteProgress();

            // 엠버 프리팹에 카메라와 AudioListener가 있으므로 빈 씬에서 시작한다.
            // 에셋은 새 씬을 연 뒤에 읽는다. 먼저 읽으면 씬을 바꿀 때 안 쓰는 에셋으로 내려가(ScriptableObject)
            // 참조가 null로 저장된다(라운드의 적 종류, MatchRunner의 플레이어 정의).
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            progress.SceneClosed = true;
            var woodenCrate = LoadRequired<GameObject>(WoodenCratePath);
            var giftCrate = LoadRequired<GameObject>(GiftCratePath);
            var emberPrefab = LoadRequired<GameObject>(EmberPrefabPath);
            var hudPrefab = LoadRequired<GameObject>(HudPrefabPath);
            var emberUnit = LoadRequired<UnitDefinitionAsset>(EmberUnitPath);
            var potbelly = LoadRequired<EnemyTypeAsset>(PotbellyTypePath);
            var lanky = LoadRequired<EnemyTypeAsset>(LankyTypePath);
            var gateDamaged = LoadRequired<GameObject>(GateDamagedPath);
            var gateDestroyed = LoadRequired<GameObject>(GateDestroyedPath);
            EnsureFolder(PrefabFolder, "Maps");
            EnsureFolder(MapFolder, "Materials");
            EnsureFolder(DevFolder, "LoadingDock");

            var materials = new MapMaterials(WriteMaterial);
            var mapPrefab = BuildMapPrefab(layout, materials, woodenCrate, giftCrate, gateDamaged, gateDestroyed);
            progress.PrefabSaved = true;
            var round = BuildRound(layout, potbelly, lanky);

            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var map = (GameObject)PrefabUtility.InstantiatePrefab(mapPrefab, scene);
            // HUD는 MatchViews에서 읽으므로 이을 참조가 없다(#192).
            PrefabUtility.InstantiatePrefab(hudPrefab, scene);
            ConnectScene(layout, scene, map, emberPrefab, emberUnit, round);

            // 이 빌더가 만든 에셋만 저장한다(프리팹은 SaveAsPrefabAsset이 이미 저장했다).
            foreach (var material in materials.All)
            {
                AssetDatabase.SaveAssetIfDirty(material);
            }

            AssetDatabase.SaveAssetIfDirty(round);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                throw new InvalidOperationException($"개발 씬을 저장하지 못했다. {ScenePath}");
            }
        }

        /// <summary>
        /// 층별 단색 머티리얼. 색은 평면도 범례와 비슷하게. 머티리얼은 make(이름, 색)으로 얻는다:
        /// 빌드는 에셋을 만들거나 색을 덮어쓰고(WriteMaterial), 테스트는 에셋을 건드리지 않는 것을 넘긴다.
        /// </summary>
        internal sealed class MapMaterials
        {
            public readonly Material Floor2;
            public readonly Material Floor15;
            public readonly Material Floor1;
            public readonly Material Stairs;
            public readonly Material Railing;
            public readonly Material Wall;
            public readonly Material Ice;
            public readonly Material Entrance;
            public readonly Material Gate;
            public readonly Material Conveyor;
            public readonly Material Gantry;
            public readonly Material Icicle;
            public readonly Material TreeTrunk;
            public readonly Material TreeFoliage;

            public MapMaterials(Func<string, Color, Material> make)
            {
                Floor2 = make("LoadingDock_Floor2F", new Color(0.24f, 0.27f, 0.45f));
                Floor15 = make("LoadingDock_Floor1_5F", new Color(0.42f, 0.46f, 0.62f));
                Floor1 = make("LoadingDock_Floor1F", new Color(0.24f, 0.24f, 0.25f));
                Stairs = make("LoadingDock_Stairs", new Color(0.8f, 0.8f, 0.8f));
                Railing = make("LoadingDock_Railing", new Color(1f, 0.55f, 0.2f));
                Wall = make("LoadingDock_Wall", new Color(0.16f, 0.16f, 0.18f));
                Ice = make("LoadingDock_IcePillar", new Color(0.31f, 0.4f, 0.88f));
                Entrance = make("LoadingDock_Entrance", new Color(1f, 0.42f, 0.6f));
                Gate = make("LoadingDock_Gate", new Color(0.91f, 0.83f, 0.45f));
                Conveyor = make("LoadingDock_Conveyor", new Color(0.42f, 0.42f, 0.42f));
                Gantry = make("LoadingDock_Gantry", new Color(0.75f, 0.47f, 0.23f));
                Icicle = make("LoadingDock_Icicle", new Color(0.55f, 0.84f, 0.93f));
                TreeTrunk = make("LoadingDock_TreeTrunk", new Color(0.52f, 0.3f, 0.18f));
                TreeFoliage = make("LoadingDock_TreeFoliage", new Color(0.19f, 0.41f, 0.3f));
            }

            public IEnumerable<Material> All => new[]
            {
                Floor2, Floor15, Floor1, Stairs, Railing, Wall, Ice, Entrance, Gate, Conveyor, Gantry, Icicle, TreeTrunk,
                TreeFoliage,
            };
        }

        private static GameObject BuildMapPrefab(MapLayout layout, MapMaterials materials, GameObject woodenCrate,
            GameObject giftCrate, GameObject gateDamaged, GameObject gateDestroyed)
        {
            var root = CreateMapObject(layout, materials, woodenCrate, giftCrate, gateDamaged, gateDestroyed);
            try
            {
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, MapPrefabPath);
                return prefab != null ? prefab : throw new InvalidOperationException($"프리팹을 저장하지 못했다. {MapPrefabPath}");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 배치대로 맵 오브젝트를 만든다(저장하지 않는다). 프리팹으로 저장하는 것은 BuildMapPrefab이다.
        /// 테스트는 이것으로 에셋을 덮어쓰지 않고 배치가 오브젝트에 반영되는지 본다. 돌려받은 오브젝트는 부른 쪽이 지운다.
        /// </summary>
        internal static GameObject CreateMapObject(MapLayout layout, MapMaterials materials, GameObject woodenCrate,
            GameObject giftCrate, GameObject gateDamaged, GameObject gateDestroyed)
        {
            var root = new GameObject(Path.GetFileNameWithoutExtension(MapPrefabPath));
            try
            {
                // NavMesh는 맵 지오메트리(이 아래의 콜라이더)만 굽는다. 플레이어와 적은 여기 넣지 않는다.
                var surface = root.AddComponent<NavMeshSurface>();
                surface.collectObjects = CollectObjects.Children;
                surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
                var baker = new SerializedObject(root.AddComponent<LevelNavMeshBaker>());
                baker.FindProperty("surface").objectReferenceValue = surface;
                baker.ApplyModifiedPropertiesWithoutUndo();

                var rails = Group(root.transform, MapObjectNames.Rails);
                BuildFloors(layout, Group(root.transform, MapObjectNames.Floors), materials);
                BuildStairs(layout, Group(root.transform, MapObjectNames.Stairs), materials);
                BuildWalls(layout, Group(root.transform, MapObjectNames.Walls), materials);
                BuildRailings(layout, Group(root.transform, MapObjectNames.Railings), materials);
                BuildGantry(layout, rails, materials);
                BuildProps(layout, materials, woodenCrate, giftCrate, Group(root.transform, MapObjectNames.Crates),
                    Group(root.transform, MapObjectNames.GiftBoxes), Group(root.transform, MapObjectNames.IcePillars),
                    Group(root.transform, MapObjectNames.Conveyors), rails);
                BuildIcicleMarks(layout, Group(root.transform, MapObjectNames.Icicles), materials);
                BuildTree(layout, Group(root.transform, MapObjectNames.Tree), materials);
                BuildGate(layout, Group(root.transform, MapObjectNames.Gate), materials, gateDamaged, gateDestroyed);
                BuildEntrances(layout, Group(root.transform, MapObjectNames.Entrances), materials);

                var revive = new GameObject(MapObjectNames.RevivePoint).transform;
                revive.SetParent(root.transform, false);
                revive.localPosition = layout.ToUnity(layout.RespawnX, layout.RespawnY,
                    layout.FloorAt(layout.RespawnX, layout.RespawnY));
                return root;
            }
            catch
            {
                Object.DestroyImmediate(root);
                throw;
            }
        }

        private static void BuildFloors(MapLayout layout, Transform parent, MapMaterials materials)
        {
            // 1F 지면: 맵과 입구 밖 공간까지 덮는 판 하나.
            var groundArea = new MapRect(-layout.WallThickness, -layout.WallThickness,
                layout.Width + layout.EntranceAlcoveDepth + layout.WallThickness,
                layout.Depth + layout.WallThickness);
            PlaceBox(layout, parent, MapObjectNames.Ground, groundArea, layout.Floor1 - GroundThickness, layout.Floor1,
                materials.Floor1);

            foreach (var floor in layout.Floors)
            {
                var material = floor.Top >= layout.Floor2 ? materials.Floor2 : materials.Floor15;
                PlaceBox(layout, parent, floor.Name, floor.Area, layout.Floor1, floor.Top, material);
            }

            // 입구 밖 공간의 바닥. 입구 1은 2F 높이다.
            foreach (var entrance in layout.Entrances)
            {
                if (entrance.Floor <= layout.Floor1)
                {
                    continue;
                }

                var area = new MapRect(layout.Width, entrance.MinY,
                    layout.Width + layout.EntranceAlcoveDepth, entrance.MaxY);
                PlaceBox(layout, parent, MapObjectNames.EntranceAlcoveFloor(entrance.Number), area, layout.Floor1,
                    entrance.Floor, materials.Floor2);
            }
        }

        /// <summary>
        /// 계단마다 걷는 면은 기울인 상자 콜라이더 하나(보이지 않음), 보이는 것은 콜라이더 없는 디딤판이다.
        /// 낮은 쪽 끝이 1F보다 높으면 그 높이까지 받침을 채운다.
        /// </summary>
        private static void BuildStairs(MapLayout layout, Transform parent, MapMaterials materials)
        {
            foreach (var ramp in layout.Ramps)
            {
                var group = Group(parent, ramp.Name);
                if (ramp.Low > layout.Floor1)
                {
                    PlaceBox(layout, group, MapObjectNames.RampSupport(ramp.Name), ramp.Area, layout.Floor1, ramp.Low,
                        materials.Stairs);
                }

                PlaceRampCollider(layout, group, ramp);

                // 디딤판 i의 윗면은 그 칸의 낮은 쪽 끝(앞 모서리)의 경사면 높이다. 경사면이 디딤판 앞 모서리들을 이어
                // 발이 디딤판에 묻히지 않는다. 마지막 칸은 윗면이 아래층 높이라 아래층 바닥이 대신한다.
                var steps = Mathf.CeilToInt(ramp.Rise / StepRise);
                for (var i = 0; i < steps - 1; i++)
                {
                    var from = ramp.Run * i / steps;
                    var to = ramp.Run * (i + 1) / steps;
                    var area = ramp.DescendsAlongX
                        ? new MapRect(ramp.Area.MinX + from, ramp.Area.MinY, ramp.Area.MinX + to, ramp.Area.MaxY)
                        : new MapRect(ramp.Area.MinX, ramp.Area.MinY + from, ramp.Area.MaxX, ramp.Area.MinY + to);
                    var top = ramp.High - ramp.Rise * (i + 1) / steps;
                    var step = PlaceBox(layout, group, MapObjectNames.RampStep(ramp.Name, i), area, ramp.Low, top,
                        materials.Stairs);
                    Object.DestroyImmediate(step.GetComponent<Collider>());
                }
            }
        }

        private static void PlaceRampCollider(MapLayout layout, Transform parent, Ramp ramp)
        {
            var angle = ramp.AngleDegrees;
            var radians = angle * Mathf.Deg2Rad;
            var length = Mathf.Sqrt(ramp.Run * ramp.Run + ramp.Rise * ramp.Rise);
            var thickness = ramp.Rise / Mathf.Cos(radians) + RampExtraThickness;

            // 걷는 면의 가운데에서 면의 법선 반대로 두께의 반만큼 내려간 곳이 상자 중심이다.
            var top = layout.ToUnity(ramp.Area.CenterX, ramp.Area.CenterY, (ramp.High + ramp.Low) * 0.5f);
            Quaternion rotation;
            Vector3 size;
            if (ramp.DescendsAlongX)
            {
                // +X로 내려간다. 윗면 법선이 +X 쪽으로 기운다.
                rotation = Quaternion.Euler(0f, 0f, -angle);
                size = new Vector3(length, thickness, ramp.Width);
            }
            else
            {
                // 평면도 +y(Unity -Z)로 내려간다. 윗면 법선이 -Z 쪽으로 기운다.
                rotation = Quaternion.Euler(-angle, 0f, 0f);
                size = new Vector3(ramp.Width, thickness, length);
            }

            var collider = new GameObject(MapObjectNames.RampCollider(ramp.Name));
            collider.transform.SetParent(parent, false);
            collider.transform.localPosition = top - rotation * Vector3.up * (thickness * 0.5f);
            collider.transform.localRotation = rotation;
            collider.transform.localScale = size;
            collider.AddComponent<BoxCollider>();
        }

        /// <summary>바깥 벽은 1F 지면(Floor1)에서 WallHeight까지 선다.</summary>
        private static void BuildWalls(MapLayout layout, Transform parent, MapMaterials materials)
        {
            var t = layout.WallThickness;
            var width = layout.Width;
            var depth = layout.Depth;
            var alcove = layout.EntranceAlcoveDepth;
            var bottom = layout.Floor1;
            var top = layout.WallHeight;
            var wall = materials.Wall;

            PlaceBox(layout, parent, MapObjectNames.WallWest, new MapRect(-t, -t, 0f, depth + t), bottom, top, wall);
            PlaceBox(layout, parent, MapObjectNames.WallNorth, new MapRect(-t, -t, width + alcove + t, 0f), bottom, top,
                wall);
            PlaceBox(layout, parent, MapObjectNames.WallSouth, new MapRect(-t, depth, width + alcove + t, depth + t),
                bottom, top, wall);

            // 오른쪽 벽은 입구 자리만 뚫는다. 뚫린 곳 뒤는 막힌 공간(입구 밖)이다.
            var from = 0f;
            foreach (var entrance in layout.Entrances)
            {
                PlaceBox(layout, parent, MapObjectNames.WallEast(entrance.Number),
                    new MapRect(width, from, width + alcove, entrance.MinY), bottom, top, wall);
                from = entrance.MaxY;
            }

            PlaceBox(layout, parent, MapObjectNames.WallEastEnd, new MapRect(width, from, width + alcove, depth), bottom,
                top, wall);
            PlaceBox(layout, parent, MapObjectNames.WallEastBack,
                new MapRect(width + alcove, -t, width + alcove + t, depth + t), bottom, top, wall);
        }

        private static void BuildRailings(MapLayout layout, Transform parent, MapMaterials materials)
        {
            foreach (var railing in layout.Railings)
            {
                PlaceBox(layout, parent, railing.Name, railing.Area, railing.Bottom, railing.Top, materials.Railing);
            }
        }

        private static void BuildGantry(MapLayout layout, Transform parent, MapMaterials materials)
        {
            for (var i = 0; i < layout.GantryBeams.Count; i++)
            {
                PlaceBox(layout, parent, MapObjectNames.GantryBeam(i), layout.GantryBeams[i],
                    layout.GantryTop - layout.GantryBeamThickness, layout.GantryTop,
                    materials.Gantry);
            }
        }

        private static void BuildProps(MapLayout layout, MapMaterials materials, GameObject woodenCrate,
            GameObject giftCrate, Transform crates, Transform giftBoxes, Transform icePillars, Transform conveyors, Transform rails)
        {
            foreach (var prop in layout.Props)
            {
                var floor = layout.FloorAt(prop.Area.CenterX, prop.Area.CenterY);
                switch (prop.Kind)
                {
                    case PropKind.WoodenCrate:
                        PlaceCrate(layout, crates, woodenCrate, WoodenCrateSize, prop, floor);
                        break;
                    case PropKind.GiftCrate:
                        PlaceCrate(layout, giftBoxes, giftCrate, GiftCrateSize, prop, floor);
                        break;
                    case PropKind.IcePillar:
                        // 원기둥이라 돌리지 않는다(검증기가 rotation 0만 받는다, CheckPropRotations).
                        PlaceCylinder(layout, icePillars, prop.Name, prop.Area.CenterX, prop.Area.CenterY,
                            prop.Area.SizeX, floor, floor + prop.Height, materials.Ice, true);
                        break;
                    case PropKind.GantryPillar:
                        Rotate(PlaceBox(layout, rails, prop.Name, prop.Area, floor, floor + prop.Height, materials.Gantry)
                            .transform, prop);
                        break;
                    case PropKind.Conveyor:
                        Rotate(PlaceBox(layout, conveyors, prop.Name, prop.Area, floor, floor + prop.Height,
                            materials.Conveyor).transform, prop);
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(prop), prop.Kind, prop.Name);
                }
            }
        }

        /// <summary>고드름 기믹 자리의 더미 표시. 레일 보 아래에 매단 상자이고 콜라이더가 없다.</summary>
        private static void BuildIcicleMarks(MapLayout layout, Transform parent, MapMaterials materials)
        {
            var top = layout.GantryTop - layout.GantryBeamThickness;
            for (var i = 0; i < layout.IcicleMarks.Count; i++)
            {
                var mark = PlaceBox(layout, parent, MapObjectNames.IcicleMark(i + 1), layout.IcicleMarks[i],
                    top - layout.IcicleMarkHeight, top, materials.Icicle);
                Object.DestroyImmediate(mark.GetComponent<Collider>());
            }
        }

        /// <summary>왼쪽 위 트리 더미. 줄기만 콜라이더가 있고, 잎은 겹친 원기둥이다.</summary>
        private static void BuildTree(MapLayout layout, Transform parent, MapMaterials materials)
        {
            var area = layout.TreeFoliage;
            var floor = layout.FloorAt(area.CenterX, area.CenterY);
            var bottom = floor + layout.TreeTrunkHeight;
            PlaceCylinder(layout, parent, MapObjectNames.TreeTrunk, area.CenterX, area.CenterY, layout.TreeTrunkDiameter, floor,
                bottom, materials.TreeTrunk, true);
            var diameter = Mathf.Min(area.SizeX, area.SizeY);
            for (var i = 0; i < TreeTiers.Length; i++)
            {
                var (ratio, height) = TreeTiers[i];
                PlaceCylinder(layout, parent, MapObjectNames.TreeFoliage(i + 1), area.CenterX, area.CenterY, diameter * ratio,
                    bottom, bottom + height, materials.TreeFoliage, false);
                bottom += height;
            }
        }

        /// <summary>파괴 가능한 상자 프리팹을 놓고 크기를 평면도에 맞춘다. 콜라이더와 재생성 검사는 스케일을 따른다.</summary>
        private static void PlaceCrate(MapLayout layout, Transform parent, GameObject prefab, float prefabSize, Prop prop,
            float floor)
        {
            var crate = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            crate.name = prop.Name;
            crate.transform.SetParent(parent, false);
            crate.transform.localPosition = layout.ToUnity(prop.Area.CenterX, prop.Area.CenterY,
                floor + prop.Height * 0.5f);
            crate.transform.localScale = new Vector3(prop.Area.SizeX, prop.Height, prop.Area.SizeY) / prefabSize;
            Rotate(crate.transform, prop);
        }

        /// <summary>
        /// 물체를 Area 가운데(오브젝트의 기준점)를 축으로 Y축 회전한다. 평면도 회전 방향은 MapFootprint와 같다.
        /// 돌리지 않은 물체는 손대지 않는다: 회전 값을 쓰지 않아야 회전을 넣기 전과 같은 프리팹(바이트 단위)이 나온다.
        /// </summary>
        private static void Rotate(Transform target, Prop prop)
        {
            if (prop.Rotation != 0f)
            {
                target.localRotation = Quaternion.Euler(0f, prop.Rotation, 0f);
            }
        }

        /// <summary>
        /// 평면도 점 (x, y)에 bottom~top 높이의 원기둥을 세운다. 기본 원기둥은 지름 1, 높이 2다.
        /// 콜라이더를 남길 때는 캡슐 대신 볼록 메시 콜라이더(둥근 끝 없음)로 바꾼다.
        /// </summary>
        private static void PlaceCylinder(MapLayout layout, Transform parent, string name, float x, float y,
            float diameter, float bottom, float top, Material material, bool collides)
        {
            var cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cylinder.name = name;
            Object.DestroyImmediate(cylinder.GetComponent<Collider>());
            if (collides)
            {
                var collider = cylinder.AddComponent<MeshCollider>();
                collider.sharedMesh = cylinder.GetComponent<MeshFilter>().sharedMesh;
                collider.convex = true;
            }

            cylinder.GetComponent<Renderer>().sharedMaterial = material;
            cylinder.transform.SetParent(parent, false);
            cylinder.transform.localPosition = layout.ToUnity(x, y, (bottom + top) * 0.5f);
            cylinder.transform.localScale = new Vector3(diameter, (top - bottom) * 0.5f, diameter);
        }

        /// <summary>
        /// 거점(창고 문). Match 씬과 같은 구성(상자 + GateLink + GateFeedback)이고, 앞면이 맵 안쪽(+X)을 본다.
        /// 콜라이더 길이 10.5m는 문의 로컬 x축.
        /// </summary>
        private static void BuildGate(MapLayout layout, Transform parent, MapMaterials materials, GameObject damaged,
            GameObject destroyed)
        {
            var area = layout.Gate;
            var gate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            gate.name = MapObjectNames.GateBase;
            gate.GetComponent<Renderer>().sharedMaterial = materials.Gate;
            gate.transform.SetParent(parent, false);
            gate.transform.localPosition = layout.ToUnity(area.CenterX, area.CenterY,
                layout.FloorAt(area.CenterX, area.CenterY) + layout.GateHeight * 0.5f);
            gate.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            gate.transform.localScale = new Vector3(area.SizeY, layout.GateHeight, area.SizeX);
            gate.AddComponent<GateLink>();
            var feedback = new SerializedObject(gate.AddComponent<GateFeedback>());
            feedback.FindProperty("offset").vector3Value = new Vector3(0f, 0f, GateFeedbackForward);
            feedback.FindProperty("damagedPrefab").objectReferenceValue = damaged;
            feedback.FindProperty("destroyedPrefab").objectReferenceValue = destroyed;
            feedback.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>입구마다 스폰 자리 Transform(적이 맵 안쪽 -X를 보고 나온다)과 콜라이더 없는 분홍 표시.</summary>
        private static void BuildEntrances(MapLayout layout, Transform parent, MapMaterials materials)
        {
            foreach (var entrance in layout.Entrances)
            {
                var point = new GameObject(MapObjectNames.Entrance(entrance.Number)).transform;
                point.SetParent(parent, false);
                point.localPosition = layout.ToUnity(layout.EntranceSpawnX, entrance.CenterY,
                    entrance.Floor);
                point.localRotation = Quaternion.Euler(0f, -90f, 0f);

                var markArea = new MapRect(entrance.Area.MinX, entrance.MinY,
                    layout.Width + layout.EntranceAlcoveDepth, entrance.MaxY);
                var mark = PlaceBox(layout, parent, MapObjectNames.EntranceMarker(entrance.Number), markArea, entrance.Floor,
                    entrance.Floor + 0.02f, materials.Entrance);
                Object.DestroyImmediate(mark.GetComponent<Collider>());
                mark.transform.SetParent(point, true);
            }
        }

        /// <summary>개발 라운드의 스폰 한 줄. Lanky가 false면 배불뚝이. Entrance는 WaveSpawner 입구 번호(0부터) 또는 모든 입구.</summary>
        internal readonly struct DevSpawn
        {
            public readonly bool Lanky;
            public readonly int Entrance;
            public readonly int Count;
            public readonly float Interval;
            public readonly float Delay;

            public DevSpawn(bool lanky, int entrance, int count, float interval, float delay)
            {
                Lanky = lanky;
                Entrance = entrance;
                Count = count;
                Interval = interval;
                Delay = delay;
            }
        }

        internal readonly struct DevWave
        {
            public readonly string Name;
            public readonly float Start;
            public readonly DevSpawn[] Spawns;

            public DevWave(string name, float start, DevSpawn[] spawns)
            {
                Name = name;
                Start = start;
                Spawns = spawns;
            }
        }

        /// <summary>
        /// 개발 라운드 구성. EnemyWaveRound와 같은 구성: 모든 입구 동시, 순환, 입구별. 입구 번호 0부터 = 기획서 입구 1부터.
        /// 배치 파일의 입구 수에 맞춘다: 입구별 웨이브는 입구마다 한 줄이고, 특정 입구를 쓰는 줄은 번호를 입구 수로 나눈 나머지로 돌린다.
        /// 입구가 셋이면 #54의 구성과 같다.
        /// </summary>
        internal static DevWave[] DevRoundPlan(int entranceCount)
        {
            int At(int entrance) => entranceCount > 0 ? entrance % entranceCount : entrance;

            var perEntrance = new List<DevSpawn>();
            for (var i = 0; i < entranceCount; i++)
            {
                perEntrance.Add(new DevSpawn(false, i, 2, 1.5f, i));
            }

            perEntrance.Add(new DevSpawn(true, At(0), 1, 0f, 3f));
            return new[]
            {
                new DevWave(entranceCount == 3 ? "세 입구 동시 스폰" : "모든 입구 동시 스폰", 3f, new[]
                {
                    new DevSpawn(false, WaveSpawnEntry.AllEntrances, 3, 0f, 0f),
                    new DevSpawn(true, At(1), 1, 0f, 3f),
                }),
                new DevWave("순환 스폰", 22f, new[]
                {
                    new DevSpawn(false, WaveSpawnEntry.AllEntrances, 6, 0.65f, 0f),
                    new DevSpawn(true, At(2), 1, 0f, 1.5f),
                }),
                new DevWave("입구별 스폰", 44f, perEntrance.ToArray()),
            };
        }

        /// <summary>
        /// 빌드할 수 있는지 본다. 배치 검사(MapLayoutValidator), 맵 루트 이름과의 충돌, 개발 라운드가 요구하는 입구.
        /// 에셋을 하나도 쓰지 않는다. Build()는 이것이 빈 목록일 때만 에셋을 쓴다.
        /// </summary>
        internal static List<string> CheckBuildable(MapLayout layout)
        {
            var problems = MapLayoutValidator.Validate(layout);
            var root = Path.GetFileNameWithoutExtension(MapPrefabPath);
            foreach (var name in layout.Floors.Select(floor => floor.Name).Concat(layout.Ramps.Select(ramp => ramp.Name))
                .Concat(layout.Railings.Select(railing => railing.Name)).Concat(layout.Props.Select(prop => prop.Name)))
            {
                if (name == root)
                {
                    problems.Add($"이름 '{name}'이 맵 프리팹 루트 이름과 겹친다.");
                }
            }

            var count = layout.Entrances.Count;
            if (count < 1)
            {
                problems.Add("개발 라운드에 쓸 입구가 없다.");
            }

            var plan = DevRoundPlan(count);
            for (var w = 0; w < plan.Length; w++)
            {
                foreach (var spawn in plan[w].Spawns)
                {
                    if (spawn.Entrance != WaveSpawnEntry.AllEntrances && (spawn.Entrance < 0 || spawn.Entrance >= count))
                    {
                        problems.Add($"개발 라운드 웨이브 '{plan[w].Name}'이 없는 입구 번호 {spawn.Entrance}를 쓴다. 입구는 {count}곳이다.");
                    }
                }
            }

            return problems;
        }

        /// <summary>CheckBuildable에서 문제가 나오면 문제마다 오류를 남기고 InvalidOperationException으로 멈춘다.</summary>
        internal static void EnsureBuildable(MapLayout layout)
        {
            var problems = CheckBuildable(layout);
            if (problems.Count == 0)
            {
                return;
            }

            foreach (var problem in problems)
            {
                Debug.LogError($"{LoadingDockLayoutFile.AssetPath}: {problem}");
            }

            throw new InvalidOperationException($"하역장 배치 파일에 문제가 {problems.Count}개 있어 빌드를 멈춘다. "
                + $"{LoadingDockLayoutFile.AssetPath}\n" + string.Join("\n", problems));
        }

        private static RoundWavesAsset BuildRound(MapLayout layout, EnemyTypeAsset potbelly, EnemyTypeAsset lanky)
        {
            var plan = DevRoundPlan(layout.Entrances.Count);
            var round = WriteAsset<RoundWavesAsset>(RoundPath, data =>
            {
                data.FindProperty("duration").floatValue = 60f;
                data.FindProperty("entranceCount").intValue = layout.Entrances.Count;
                var waves = data.FindProperty("waves");
                waves.arraySize = plan.Length;
                for (var w = 0; w < plan.Length; w++)
                {
                    var entries = SetWave(waves, w, plan[w].Name, plan[w].Start, plan[w].Spawns.Length);
                    for (var i = 0; i < plan[w].Spawns.Length; i++)
                    {
                        var spawn = plan[w].Spawns[i];
                        SetEntry(entries, i, spawn.Lanky ? lanky : potbelly, spawn.Entrance, spawn.Count, spawn.Interval,
                            spawn.Delay);
                    }
                }
            });

            // 적 종류가 빠지는 등 잘못 저장되면 조용히 넘어가지 않는다.
            var problems = round.Validate();
            if (problems.Count > 0)
            {
                throw new InvalidOperationException($"라운드 데이터가 잘못 만들어졌다. {RoundPath}: "
                    + string.Join("; ", problems.ConvertAll(problem =>
                        $"웨이브 {problem.WaveIndex} 항목 {problem.EntryIndex}: {problem.Message}")));
            }

            return round;
        }

        private static SerializedProperty SetWave(SerializedProperty waves, int index, string name, float start, int count)
        {
            var wave = waves.GetArrayElementAtIndex(index);
            wave.FindPropertyRelative("name").stringValue = name;
            wave.FindPropertyRelative("startTime").floatValue = start;
            var entries = wave.FindPropertyRelative("entries");
            entries.arraySize = count;
            return entries;
        }

        private static void SetEntry(SerializedProperty entries, int index, EnemyTypeAsset enemy, int entrance,
            int count, float interval, float delay)
        {
            var entry = entries.GetArrayElementAtIndex(index);
            entry.FindPropertyRelative("enemy").objectReferenceValue = enemy;
            entry.FindPropertyRelative("entrance").intValue = entrance;
            entry.FindPropertyRelative("count").intValue = count;
            entry.FindPropertyRelative("interval").floatValue = interval;
            entry.FindPropertyRelative("startDelay").floatValue = delay;
        }

        /// <summary>
        /// Match 씬과 같은 구성으로 판·웨이브·적·풀·재시작 키를 잇는다.
        /// 플레이어는 부활 구역 가운데(2F)에서 시작한다.
        /// </summary>
        private static void ConnectScene(MapLayout layout, Scene scene, GameObject map, GameObject emberPrefab,
            UnitDefinitionAsset emberUnit, RoundWavesAsset round)
        {
            var gate = map.GetComponentInChildren<GateLink>();
            var revivePoint = FindRequired(map.transform, MapObjectNames.RevivePoint).position;
            var entrances = new Transform[layout.Entrances.Count];
            for (var i = 0; i < entrances.Length; i++)
            {
                entrances[i] = FindRequired(map.transform, $"{MapObjectNames.Entrances}/{MapObjectNames.Entrance(layout.Entrances[i].Number)}");
            }

            var matchObject = new GameObject("Match");
            var runner = matchObject.AddComponent<MatchRunner>();
            var spawner = matchObject.AddComponent<WaveSpawner>();
            var context = matchObject.AddComponent<EnemyContext>();
            var initializer = matchObject.AddComponent<WaveEnemyInitializer>();
            var restart = matchObject.AddComponent<MatchRestartInput>();
            matchObject.AddComponent<MatchStateLog>();
            matchObject.AddComponent<MatchWaveLog>();
            var pool = new GameObject("Pool").AddComponent<PoolService>();

            var matchData = new SerializedObject(runner);
            matchData.FindProperty("baseLink").objectReferenceValue = gate;
            matchData.FindProperty("playerDefinition").objectReferenceValue = emberUnit;
            matchData.FindProperty("playerSpawnPosition").vector3Value = revivePoint;
            matchData.FindProperty("playerRevivePoint").vector3Value = revivePoint;
            matchData.ApplyModifiedPropertiesWithoutUndo();
            if (matchData.FindProperty("playerDefinition").objectReferenceValue == null)
            {
                throw new InvalidOperationException($"MatchRunner에 플레이어 정의가 들어가지 않았다. {EmberUnitPath}");
            }

            var restartData = new SerializedObject(restart);
            restartData.FindProperty("runner").objectReferenceValue = runner;
            restartData.ApplyModifiedPropertiesWithoutUndo();

            var player = (GameObject)PrefabUtility.InstantiatePrefab(emberPrefab, scene);
            player.transform.SetPositionAndRotation(revivePoint, Quaternion.Euler(0f, 90f, 0f));
            PrefabUtility.RecordPrefabInstancePropertyModifications(player.transform);
            var emberData = new SerializedObject(player.GetComponent<EmberPlayer>());
            emberData.FindProperty("runner").objectReferenceValue = runner;
            emberData.ApplyModifiedPropertiesWithoutUndo();
            // 이 씬에 놓는 플레이어는 이 PC의 플레이어다(프리팹은 누구의 것도 아니다).
            var localityData = new SerializedObject(player.GetComponent<PlayerLocality>());
            localityData.FindProperty("isLocalPlayer").boolValue = true;
            localityData.ApplyModifiedPropertiesWithoutUndo();

            var spawnerData = new SerializedObject(spawner);
            spawnerData.FindProperty("runner").objectReferenceValue = runner;
            spawnerData.FindProperty("round").objectReferenceValue = round;
            spawnerData.FindProperty("pool").objectReferenceValue = pool;
            spawnerData.FindProperty("spawnSpread").floatValue = layout.EntranceSpawnSpread;
            spawnerData.FindProperty("repeatRound").boolValue = true;
            var entranceArray = spawnerData.FindProperty("entrances");
            entranceArray.arraySize = entrances.Length;
            for (var i = 0; i < entrances.Length; i++)
            {
                entranceArray.GetArrayElementAtIndex(i).objectReferenceValue = entrances[i];
            }

            spawnerData.ApplyModifiedPropertiesWithoutUndo();

            var contextData = new SerializedObject(context);
            contextData.FindProperty("gate").objectReferenceValue = gate;
            contextData.FindProperty("gateCollider").objectReferenceValue = gate.GetComponent<BoxCollider>();
            contextData.ApplyModifiedPropertiesWithoutUndo();

            var initializerData = new SerializedObject(initializer);
            initializerData.FindProperty("spawner").objectReferenceValue = spawner;
            initializerData.FindProperty("runner").objectReferenceValue = runner;
            initializerData.FindProperty("context").objectReferenceValue = context;
            initializerData.FindProperty("pool").objectReferenceValue = pool;
            initializerData.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Transform FindRequired(Transform root, string path)
        {
            var found = root.Find(path);
            return found != null ? found : throw new InvalidOperationException($"맵 프리팹에 {path}가 없다.");
        }

        private static Transform Group(Transform parent, string name)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            return group;
        }

        /// <summary>평면도 사각형 위에 bottom~top 높이의 상자를 놓는다(콜라이더 포함).</summary>
        private static GameObject PlaceBox(MapLayout layout, Transform parent, string name, MapRect area, float bottom,
            float top, Material material)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.GetComponent<Renderer>().sharedMaterial = material;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = layout.ToUnity(area.CenterX, area.CenterY, (bottom + top) * 0.5f);
            box.transform.localScale = new Vector3(area.SizeX, top - bottom, area.SizeY);
            return box;
        }

        /// <summary>
        /// 단색 머티리얼을 만들거나 색만 덮어쓴다(guid 유지). 셰이더와 두 색이 이미 같으면(1e-4 안) 건드리지 않는다:
        /// Unity가 _Color를 저장할 때 0.24를 0.23999995로 적는 식이라, 같은 값으로 다시 써도 파일이 바뀌어 커밋에 잡음이 생기기 때문이다.
        /// </summary>
        private static Material WriteMaterial(string name, Color color)
        {
            var path = $"{MaterialFolder}/{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                throw new InvalidOperationException("URP Lit 셰이더를 찾지 못했다.");
            }

            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader == shader && SameColor(material, "_BaseColor", color) && SameColor(material, "_Color", color))
            {
                return material;
            }
            else
            {
                material.shader = shader;
            }

            material.SetColor("_BaseColor", color);
            material.SetColor("_Color", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// 저장된 색을 SerializedObject로 읽는다. Material.GetColor는 처음 읽을 때 머티리얼을 더럽혀(EditorUtility.IsDirty) 씬·프리팹을
        /// 저장할 때 같은 값이 0.29999998처럼 다시 쓰이므로 쓰지 않는다.
        /// </summary>
        private static bool SameColor(Material material, string property, Color color)
        {
            using var serialized = new SerializedObject(material);
            var colors = serialized.FindProperty("m_SavedProperties.m_Colors");
            for (var i = 0; colors != null && i < colors.arraySize; i++)
            {
                var entry = colors.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("first").stringValue != property)
                {
                    continue;
                }

                var current = entry.FindPropertyRelative("second").colorValue;
                const float tolerance = 1e-4f;
                return Mathf.Abs(current.r - color.r) <= tolerance && Mathf.Abs(current.g - color.g) <= tolerance
                    && Mathf.Abs(current.b - color.b) <= tolerance && Mathf.Abs(current.a - color.a) <= tolerance;
            }

            return false;
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{name}"))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }

        private static T LoadRequired<T>(string assetPath) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            return asset != null ? asset : throw new InvalidOperationException($"필요한 에셋을 찾지 못했다. {assetPath}");
        }

        private static T WriteAsset<T>(string assetPath, Action<SerializedObject> configure) where T : ScriptableObject
        {
            var template = ScriptableObject.CreateInstance<T>();
            template.name = Path.GetFileNameWithoutExtension(assetPath);
            try
            {
                var data = new SerializedObject(template);
                configure(data);
                data.ApplyModifiedPropertiesWithoutUndo();

                var existing = AssetDatabase.LoadAssetAtPath<T>(assetPath);
                if (existing != null)
                {
                    // 다시 빌드해도 기존 에셋을 가리키는 참조는 유지한다.
                    EditorUtility.CopySerialized(template, existing);
                    EditorUtility.SetDirty(existing);
                    return existing;
                }

                AssetDatabase.CreateAsset(template, assetPath);
                var created = template;
                template = null;
                return created;
            }
            finally
            {
                if (template != null)
                {
                    Object.DestroyImmediate(template);
                }
            }
        }
    }
}
