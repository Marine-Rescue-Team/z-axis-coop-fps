using System;
using System.Collections.Generic;
using System.IO;
using Game.Core;
using Game.Data;
using Game.Enemies;
using Game.Hud;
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
    /// 하역장(#54) 더미 맵 프리팹과 한 판을 할 수 있는 개발 씬을 만든다. 배치는 LoadingDockLayout. 여러 번 돌려도 같은 결과를 낸다.
    /// NavMesh는 굽지 않는다. 맵 프리팹의 LevelNavMeshBaker가 플레이를 시작할 때 굽는다(구운 데이터를 커밋하지 않기 위해).
    /// 다시 빌드할 때 프리팹 안의 오브젝트는 이름으로 짝지어지므로, 모든 오브젝트 이름을 프리팹 전체에서 고유하게 짓는다.
    /// </summary>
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

        private const string WoodenCratePath = PrefabFolder + "/Crates/WoodenCrate.prefab";
        private const string GiftCratePath = PrefabFolder + "/Crates/GiftCrate.prefab";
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
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            // 엠버 프리팹에 카메라와 AudioListener가 있으므로 빈 씬에서 시작한다.
            // 에셋은 새 씬을 연 뒤에 읽는다. 먼저 읽으면 씬을 바꿀 때 안 쓰는 에셋으로 내려가(ScriptableObject)
            // 참조가 null로 저장된다(라운드의 적 종류, MatchRunner의 플레이어 정의).
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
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

            var materials = new MapMaterials();
            var mapPrefab = BuildMapPrefab(materials, woodenCrate, giftCrate, gateDamaged, gateDestroyed);
            var round = BuildRound(potbelly, lanky);

            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var map = (GameObject)PrefabUtility.InstantiatePrefab(mapPrefab, scene);
            var hud = (GameObject)PrefabUtility.InstantiatePrefab(hudPrefab, scene);
            ConnectScene(scene, map, hud, emberPrefab, emberUnit, round);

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

        /// <summary>층별 단색 머티리얼. 색은 평면도 범례와 비슷하게.</summary>
        private sealed class MapMaterials
        {
            public readonly Material Floor2 = WriteMaterial("LoadingDock_Floor2F", new Color(0.24f, 0.27f, 0.45f));
            public readonly Material Floor15 = WriteMaterial("LoadingDock_Floor1_5F", new Color(0.42f, 0.46f, 0.62f));
            public readonly Material Floor1 = WriteMaterial("LoadingDock_Floor1F", new Color(0.24f, 0.24f, 0.25f));
            public readonly Material Stairs = WriteMaterial("LoadingDock_Stairs", new Color(0.8f, 0.8f, 0.8f));
            public readonly Material Railing = WriteMaterial("LoadingDock_Railing", new Color(1f, 0.55f, 0.2f));
            public readonly Material Wall = WriteMaterial("LoadingDock_Wall", new Color(0.16f, 0.16f, 0.18f));
            public readonly Material Ice = WriteMaterial("LoadingDock_IcePillar", new Color(0.31f, 0.4f, 0.88f));
            public readonly Material Entrance = WriteMaterial("LoadingDock_Entrance", new Color(1f, 0.42f, 0.6f));
            public readonly Material Gate = WriteMaterial("LoadingDock_Gate", new Color(0.91f, 0.83f, 0.45f));
            public readonly Material Conveyor = WriteMaterial("LoadingDock_Conveyor", new Color(0.42f, 0.42f, 0.42f));
            public readonly Material Gantry = WriteMaterial("LoadingDock_Gantry", new Color(0.75f, 0.47f, 0.23f));
            public readonly Material Icicle = WriteMaterial("LoadingDock_Icicle", new Color(0.55f, 0.84f, 0.93f));
            public readonly Material TreeTrunk = WriteMaterial("LoadingDock_TreeTrunk", new Color(0.52f, 0.3f, 0.18f));
            public readonly Material TreeFoliage = WriteMaterial("LoadingDock_TreeFoliage", new Color(0.19f, 0.41f, 0.3f));

            public IEnumerable<Material> All => new[]
            {
                Floor2, Floor15, Floor1, Stairs, Railing, Wall, Ice, Entrance, Gate, Conveyor, Gantry, Icicle, TreeTrunk,
                TreeFoliage,
            };
        }

        private static GameObject BuildMapPrefab(MapMaterials materials, GameObject woodenCrate, GameObject giftCrate,
            GameObject gateDamaged, GameObject gateDestroyed)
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

                var rails = Group(root.transform, "Rails");
                BuildFloors(Group(root.transform, "Floors"), materials);
                BuildStairs(Group(root.transform, "Stairs"), materials);
                BuildWalls(Group(root.transform, "Walls"), materials);
                BuildRailings(Group(root.transform, "Railings"), materials);
                BuildGantry(rails, materials);
                BuildProps(materials, woodenCrate, giftCrate, Group(root.transform, "Crates"),
                    Group(root.transform, "GiftBoxes"), Group(root.transform, "IcePillars"),
                    Group(root.transform, "Conveyors"), rails);
                BuildIcicleMarks(Group(root.transform, "Icicles"), materials);
                BuildTree(Group(root.transform, "Tree"), materials);
                BuildGate(Group(root.transform, "Gate"), materials, gateDamaged, gateDestroyed);
                BuildEntrances(Group(root.transform, "Entrances"), materials);

                var revive = new GameObject("RevivePoint").transform;
                revive.SetParent(root.transform, false);
                revive.localPosition = LoadingDockLayout.ToUnity(LoadingDockLayout.RespawnX,
                    LoadingDockLayout.RespawnY, LoadingDockLayout.Floor2);

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, MapPrefabPath);
                return prefab != null ? prefab : throw new InvalidOperationException($"프리팹을 저장하지 못했다. {MapPrefabPath}");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void BuildFloors(Transform parent, MapMaterials materials)
        {
            // 1F 지면: 맵과 입구 밖 공간까지 덮는 판 하나.
            var groundArea = new MapRect(-LoadingDockLayout.WallThickness, -LoadingDockLayout.WallThickness,
                LoadingDockLayout.Width + LoadingDockLayout.EntranceAlcoveDepth + LoadingDockLayout.WallThickness,
                LoadingDockLayout.Depth + LoadingDockLayout.WallThickness);
            PlaceBox(parent, "1F Ground", groundArea, -GroundThickness, LoadingDockLayout.Floor1, materials.Floor1);

            foreach (var floor in LoadingDockLayout.Floors)
            {
                var material = floor.Top >= LoadingDockLayout.Floor2 ? materials.Floor2 : materials.Floor15;
                PlaceBox(parent, floor.Name, floor.Area, LoadingDockLayout.Floor1, floor.Top, material);
            }

            // 입구 밖 공간의 바닥. 입구 1은 2F 높이다.
            foreach (var entrance in LoadingDockLayout.Entrances)
            {
                if (entrance.Floor <= LoadingDockLayout.Floor1)
                {
                    continue;
                }

                var area = new MapRect(LoadingDockLayout.Width, entrance.MinY,
                    LoadingDockLayout.Width + LoadingDockLayout.EntranceAlcoveDepth, entrance.MaxY);
                PlaceBox(parent, $"Entrance {entrance.Number} Alcove Floor", area, LoadingDockLayout.Floor1,
                    entrance.Floor, materials.Floor2);
            }
        }

        /// <summary>
        /// 계단마다 걷는 면은 기울인 상자 콜라이더 하나(보이지 않음), 보이는 것은 콜라이더 없는 디딤판이다.
        /// 낮은 쪽 끝이 1F보다 높으면 그 높이까지 받침을 채운다.
        /// </summary>
        private static void BuildStairs(Transform parent, MapMaterials materials)
        {
            foreach (var ramp in LoadingDockLayout.Ramps)
            {
                var group = Group(parent, ramp.Name);
                if (ramp.Low > LoadingDockLayout.Floor1)
                {
                    PlaceBox(group, $"{ramp.Name} Support", ramp.Area, LoadingDockLayout.Floor1, ramp.Low,
                        materials.Stairs);
                }

                PlaceRampCollider(group, ramp);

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
                    var step = PlaceBox(group, $"{ramp.Name} Step {i:00}", area, ramp.Low, top, materials.Stairs);
                    Object.DestroyImmediate(step.GetComponent<Collider>());
                }
            }
        }

        private static void PlaceRampCollider(Transform parent, Ramp ramp)
        {
            var angle = ramp.AngleDegrees;
            var radians = angle * Mathf.Deg2Rad;
            var length = Mathf.Sqrt(ramp.Run * ramp.Run + ramp.Rise * ramp.Rise);
            var thickness = ramp.Rise / Mathf.Cos(radians) + RampExtraThickness;

            // 걷는 면의 가운데에서 면의 법선 반대로 두께의 반만큼 내려간 곳이 상자 중심이다.
            var top = LoadingDockLayout.ToUnity(ramp.Area.CenterX, ramp.Area.CenterY, (ramp.High + ramp.Low) * 0.5f);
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

            var collider = new GameObject($"{ramp.Name} Ramp Collider");
            collider.transform.SetParent(parent, false);
            collider.transform.localPosition = top - rotation * Vector3.up * (thickness * 0.5f);
            collider.transform.localRotation = rotation;
            collider.transform.localScale = size;
            collider.AddComponent<BoxCollider>();
        }

        private static void BuildWalls(Transform parent, MapMaterials materials)
        {
            const float t = LoadingDockLayout.WallThickness;
            const float width = LoadingDockLayout.Width;
            const float depth = LoadingDockLayout.Depth;
            const float alcove = LoadingDockLayout.EntranceAlcoveDepth;
            const float height = LoadingDockLayout.WallHeight;

            PlaceBox(parent, "Wall West", new MapRect(-t, -t, 0f, depth + t), 0f, height, materials.Wall);
            PlaceBox(parent, "Wall North", new MapRect(-t, -t, width + alcove + t, 0f), 0f, height, materials.Wall);
            PlaceBox(parent, "Wall South", new MapRect(-t, depth, width + alcove + t, depth + t), 0f, height,
                materials.Wall);

            // 오른쪽 벽은 입구 세 곳만 뚫는다. 뚫린 곳 뒤는 막힌 공간(입구 밖)이다.
            var from = 0f;
            foreach (var entrance in LoadingDockLayout.Entrances)
            {
                PlaceBox(parent, $"Wall East {entrance.Number}", new MapRect(width, from, width + alcove, entrance.MinY),
                    0f, height, materials.Wall);
                from = entrance.MaxY;
            }

            PlaceBox(parent, "Wall East End", new MapRect(width, from, width + alcove, depth), 0f, height, materials.Wall);
            PlaceBox(parent, "Wall East Back", new MapRect(width + alcove, -t, width + alcove + t, depth + t), 0f,
                height, materials.Wall);
        }

        private static void BuildRailings(Transform parent, MapMaterials materials)
        {
            foreach (var railing in LoadingDockLayout.Railings)
            {
                PlaceBox(parent, railing.Name, railing.Area, railing.Bottom, railing.Top, materials.Railing);
            }
        }

        private static void BuildGantry(Transform parent, MapMaterials materials)
        {
            for (var i = 0; i < LoadingDockLayout.GantryBeams.Length; i++)
            {
                PlaceBox(parent, $"Gantry Beam {i}", LoadingDockLayout.GantryBeams[i],
                    LoadingDockLayout.GantryTop - LoadingDockLayout.GantryBeamThickness, LoadingDockLayout.GantryTop,
                    materials.Gantry);
            }
        }

        private static void BuildProps(MapMaterials materials, GameObject woodenCrate, GameObject giftCrate,
            Transform crates, Transform giftBoxes, Transform icePillars, Transform conveyors, Transform rails)
        {
            foreach (var prop in LoadingDockLayout.Props)
            {
                var floor = LoadingDockLayout.FloorAt(prop.Area.CenterX, prop.Area.CenterY);
                switch (prop.Kind)
                {
                    case PropKind.WoodenCrate:
                        PlaceCrate(crates, woodenCrate, WoodenCrateSize, prop, floor);
                        break;
                    case PropKind.GiftCrate:
                        PlaceCrate(giftBoxes, giftCrate, GiftCrateSize, prop, floor);
                        break;
                    case PropKind.IcePillar:
                        PlaceCylinder(icePillars, prop.Name, prop.Area.CenterX, prop.Area.CenterY, prop.Area.SizeX,
                            floor, floor + prop.Height, materials.Ice, true);
                        break;
                    case PropKind.GantryPillar:
                        PlaceBox(rails, prop.Name, prop.Area, floor, floor + prop.Height, materials.Gantry);
                        break;
                    case PropKind.Conveyor:
                        PlaceBox(conveyors, prop.Name, prop.Area, floor, floor + prop.Height, materials.Conveyor);
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(prop), prop.Kind, prop.Name);
                }
            }
        }

        /// <summary>고드름 기믹 자리의 더미 표시. 레일 보 아래에 매단 상자이고 콜라이더가 없다.</summary>
        private static void BuildIcicleMarks(Transform parent, MapMaterials materials)
        {
            var top = LoadingDockLayout.GantryTop - LoadingDockLayout.GantryBeamThickness;
            for (var i = 0; i < LoadingDockLayout.IcicleMarks.Length; i++)
            {
                var mark = PlaceBox(parent, $"Icicle Mark {i + 1}", LoadingDockLayout.IcicleMarks[i],
                    top - LoadingDockLayout.IcicleMarkHeight, top, materials.Icicle);
                Object.DestroyImmediate(mark.GetComponent<Collider>());
            }
        }

        /// <summary>왼쪽 위 트리 더미. 줄기만 콜라이더가 있고, 잎은 겹친 원기둥이다.</summary>
        private static void BuildTree(Transform parent, MapMaterials materials)
        {
            var area = LoadingDockLayout.TreeFoliage;
            var floor = LoadingDockLayout.FloorAt(area.CenterX, area.CenterY);
            var bottom = floor + LoadingDockLayout.TreeTrunkHeight;
            PlaceCylinder(parent, "Tree Trunk", area.CenterX, area.CenterY, LoadingDockLayout.TreeTrunkDiameter, floor,
                bottom, materials.TreeTrunk, true);
            var diameter = Mathf.Min(area.SizeX, area.SizeY);
            for (var i = 0; i < TreeTiers.Length; i++)
            {
                var (ratio, height) = TreeTiers[i];
                PlaceCylinder(parent, $"Tree Foliage {i + 1}", area.CenterX, area.CenterY, diameter * ratio, bottom,
                    bottom + height, materials.TreeFoliage, false);
                bottom += height;
            }
        }

        /// <summary>파괴 가능한 상자 프리팹을 놓고 크기를 평면도에 맞춘다. 콜라이더와 재생성 검사는 스케일을 따른다.</summary>
        private static void PlaceCrate(Transform parent, GameObject prefab, float prefabSize, Prop prop, float floor)
        {
            var crate = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            crate.name = prop.Name;
            crate.transform.SetParent(parent, false);
            crate.transform.localPosition = LoadingDockLayout.ToUnity(prop.Area.CenterX, prop.Area.CenterY,
                floor + prop.Height * 0.5f);
            crate.transform.localScale = new Vector3(prop.Area.SizeX, prop.Height, prop.Area.SizeY) / prefabSize;
        }

        /// <summary>
        /// 평면도 점 (x, y)에 bottom~top 높이의 원기둥을 세운다. 기본 원기둥은 지름 1, 높이 2다.
        /// 콜라이더를 남길 때는 캡슐 대신 볼록 메시 콜라이더(둥근 끝 없음)로 바꾼다.
        /// </summary>
        private static void PlaceCylinder(Transform parent, string name, float x, float y, float diameter, float bottom,
            float top, Material material, bool collides)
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
            cylinder.transform.localPosition = LoadingDockLayout.ToUnity(x, y, (bottom + top) * 0.5f);
            cylinder.transform.localScale = new Vector3(diameter, (top - bottom) * 0.5f, diameter);
        }

        /// <summary>
        /// 거점(창고 문). Match 씬과 같은 구성(상자 + GateLink + GateFeedback)이고, 앞면이 맵 안쪽(+X)을 본다.
        /// 콜라이더 길이 10.5m는 문의 로컬 x축.
        /// </summary>
        private static void BuildGate(Transform parent, MapMaterials materials, GameObject damaged, GameObject destroyed)
        {
            var area = LoadingDockLayout.Gate;
            var gate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            gate.name = "Base";
            gate.GetComponent<Renderer>().sharedMaterial = materials.Gate;
            gate.transform.SetParent(parent, false);
            gate.transform.localPosition = LoadingDockLayout.ToUnity(area.CenterX, area.CenterY,
                LoadingDockLayout.Floor2 + LoadingDockLayout.GateHeight * 0.5f);
            gate.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            gate.transform.localScale = new Vector3(area.SizeY, LoadingDockLayout.GateHeight, area.SizeX);
            gate.AddComponent<GateLink>();
            var feedback = new SerializedObject(gate.AddComponent<GateFeedback>());
            feedback.FindProperty("offset").vector3Value = new Vector3(0f, 0f, GateFeedbackForward);
            feedback.FindProperty("damagedPrefab").objectReferenceValue = damaged;
            feedback.FindProperty("destroyedPrefab").objectReferenceValue = destroyed;
            feedback.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>입구마다 스폰 자리 Transform(적이 맵 안쪽 -X를 보고 나온다)과 콜라이더 없는 분홍 표시.</summary>
        private static void BuildEntrances(Transform parent, MapMaterials materials)
        {
            foreach (var entrance in LoadingDockLayout.Entrances)
            {
                var point = new GameObject($"Entrance {entrance.Number}").transform;
                point.SetParent(parent, false);
                point.localPosition = LoadingDockLayout.ToUnity(LoadingDockLayout.EntranceSpawnX, entrance.CenterY,
                    entrance.Floor);
                point.localRotation = Quaternion.Euler(0f, -90f, 0f);

                var markArea = new MapRect(entrance.Area.MinX, entrance.MinY,
                    LoadingDockLayout.Width + LoadingDockLayout.EntranceAlcoveDepth, entrance.MaxY);
                var mark = PlaceBox(parent, $"Entrance {entrance.Number} Marker", markArea, entrance.Floor,
                    entrance.Floor + 0.02f, materials.Entrance);
                Object.DestroyImmediate(mark.GetComponent<Collider>());
                mark.transform.SetParent(point, true);
            }
        }

        private static RoundWavesAsset BuildRound(EnemyTypeAsset potbelly, EnemyTypeAsset lanky)
        {
            // EnemyWaveRound와 같은 구성: 세 입구 동시, 순환, 입구별. 입구 번호 0~2 = 기획서 입구 1~3.
            var round = WriteAsset<RoundWavesAsset>(RoundPath, data =>
            {
                data.FindProperty("duration").floatValue = 60f;
                data.FindProperty("entranceCount").intValue = LoadingDockLayout.Entrances.Length;
                var waves = data.FindProperty("waves");
                waves.arraySize = 3;
                var first = SetWave(waves, 0, "세 입구 동시 스폰", 3f, 2);
                SetEntry(first, 0, potbelly, WaveSpawnEntry.AllEntrances, 3, 0f, 0f);
                SetEntry(first, 1, lanky, 1, 1, 0f, 3f);
                var second = SetWave(waves, 1, "순환 스폰", 22f, 2);
                SetEntry(second, 0, potbelly, WaveSpawnEntry.AllEntrances, 6, 0.65f, 0f);
                SetEntry(second, 1, lanky, 2, 1, 0f, 1.5f);
                var third = SetWave(waves, 2, "입구별 스폰", 44f, 4);
                SetEntry(third, 0, potbelly, 0, 2, 1.5f, 0f);
                SetEntry(third, 1, potbelly, 1, 2, 1.5f, 1f);
                SetEntry(third, 2, potbelly, 2, 2, 1.5f, 2f);
                SetEntry(third, 3, lanky, 0, 1, 0f, 3f);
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
        /// Match 씬과 같은 구성으로 판·웨이브·적·풀·재시작 키를 잇는다. HUD는 EnemyWave 개발 씬처럼 직접 잇는다.
        /// 플레이어는 부활 구역 가운데(2F)에서 시작한다.
        /// </summary>
        private static void ConnectScene(Scene scene, GameObject map, GameObject hud, GameObject emberPrefab,
            UnitDefinitionAsset emberUnit, RoundWavesAsset round)
        {
            var gate = map.GetComponentInChildren<GateLink>();
            var revivePoint = FindRequired(map.transform, "RevivePoint").position;
            var entrances = new Transform[LoadingDockLayout.Entrances.Length];
            for (var i = 0; i < entrances.Length; i++)
            {
                entrances[i] = FindRequired(map.transform, $"Entrances/Entrance {LoadingDockLayout.Entrances[i].Number}");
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

            var spawnerData = new SerializedObject(spawner);
            spawnerData.FindProperty("runner").objectReferenceValue = runner;
            spawnerData.FindProperty("round").objectReferenceValue = round;
            spawnerData.FindProperty("pool").objectReferenceValue = pool;
            spawnerData.FindProperty("spawnSpread").floatValue = LoadingDockLayout.EntranceSpawnSpread;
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

            var hudData = new SerializedObject(hud.GetComponent<MatchHud>());
            hudData.FindProperty("matchRunner").objectReferenceValue = runner;
            hudData.FindProperty("waveSpawner").objectReferenceValue = spawner;
            hudData.ApplyModifiedPropertiesWithoutUndo();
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
        private static GameObject PlaceBox(Transform parent, string name, MapRect area, float bottom, float top,
            Material material)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.GetComponent<Renderer>().sharedMaterial = material;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = LoadingDockLayout.ToUnity(area.CenterX, area.CenterY, (bottom + top) * 0.5f);
            box.transform.localScale = new Vector3(area.SizeX, top - bottom, area.SizeY);
            return box;
        }

        /// <summary>단색 머티리얼을 만들거나 색만 덮어쓴다(guid 유지).</summary>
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
            else
            {
                material.shader = shader;
            }

            material.SetColor("_BaseColor", color);
            material.SetColor("_Color", color);
            EditorUtility.SetDirty(material);
            return material;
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
