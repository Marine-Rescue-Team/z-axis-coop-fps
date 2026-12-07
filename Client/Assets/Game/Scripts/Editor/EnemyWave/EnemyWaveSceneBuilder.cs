using System;
using System.IO;
using Game.Core;
using Game.Data;
using Game.Dev.EnemyWave;
using Game.MatchFlow;
using Game.Pooling;
using Game.Runtime;
using Game.Waves;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Game.EnemyWave.Editor
{
    /// <summary>#35 검증용 더미 적과 세 입구가 있는 개발 씬을 만든다.</summary>
    public static class EnemyWaveSceneBuilder
    {
        private const string GameFolder = "Assets/Game";
        private const string OutputFolder = GameFolder + "/Scenes/Dev/EnemyWave";
        private const string ScenePath = OutputFolder + "/EnemyWaveDev.unity";
        private const string DummyPrefabPath = OutputFolder + "/DummyEnemy.prefab";
        private const string DummyUnitPath = OutputFolder + "/DummyEnemyUnit.asset";
        private const string EnemyTypePath = OutputFolder + "/DummyEnemyType.asset";
        private const string RoundPath = OutputFolder + "/EnemyWaveRound.asset";

        private const string EmberMatchFolder = GameFolder + "/Scenes/Dev/EmberMatch";
        private const string FloorMaterialPath = EmberMatchFolder + "/EmberMatch_Floor.mat";
        private const string WallMaterialPath = EmberMatchFolder + "/EmberMatch_Wall.mat";
        private const string GateMaterialPath = EmberMatchFolder + "/EmberMatch_Base.mat";
        private const string EnemyMaterialPath = EmberMatchFolder + "/EmberMatch_Target.mat";
        private const string EmberPrefabPath = GameFolder + "/Prefabs/EmberPlayer.prefab";
        private const string EmberUnitPath = GameFolder + "/Data/Heroes/Ember.asset";

        [MenuItem("Game/Dev/Build Enemy Wave Scene")]
        public static void Build()
        {
            var emberPrefab = LoadRequired<GameObject>(EmberPrefabPath);
            var emberUnit = LoadRequired<UnitDefinitionAsset>(EmberUnitPath);
            var floorMaterial = LoadRequired<Material>(FloorMaterialPath);
            var wallMaterial = LoadRequired<Material>(WallMaterialPath);
            var gateMaterial = LoadRequired<Material>(GateMaterialPath);
            var enemyMaterial = LoadRequired<Material>(EnemyMaterialPath);
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            // 엠버 프리팹에 카메라와 AudioListener가 있으므로 빈 씬에서 시작한다.
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var dummyUnit = WriteAsset<UnitDefinitionAsset>(DummyUnitPath, data =>
            {
                data.FindProperty("maxHealth").intValue = 100;
                data.FindProperty("removeOnDowned").boolValue = true;
                data.FindProperty("maxSpeed").floatValue = 0f;
                data.FindProperty("jumpSpeed").floatValue = 0f;
            });
            var dummyPrefab = BuildDummyPrefab(dummyUnit, enemyMaterial);
            var enemyType = WriteAsset<EnemyTypeAsset>(EnemyTypePath, data =>
            {
                data.FindProperty("id").stringValue = "dummy-enemy";
                data.FindProperty("displayName").stringValue = "더미 적";
                data.FindProperty("unit").objectReferenceValue = dummyUnit;
                data.FindProperty("prefab").objectReferenceValue = dummyPrefab;
            });
            var round = BuildRound(enemyType);

            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            PlacePrimitive(PrimitiveType.Cube, "Floor", new Vector3(0f, -0.5f, 0f),
                new Vector3(46f, 1f, 36f), floorMaterial);
            var gate = PlacePrimitive(PrimitiveType.Cube, "Base", new Vector3(-17f, 2f, 0f),
                new Vector3(1f, 4f, 6f), gateMaterial).AddComponent<GateLink>();
            PlacePrimitive(PrimitiveType.Cube, "North Divider", new Vector3(10f, 1.5f, 5.5f),
                new Vector3(13f, 3f, 1f), wallMaterial);
            PlacePrimitive(PrimitiveType.Cube, "South Divider", new Vector3(10f, 1.5f, -5.5f),
                new Vector3(13f, 3f, 1f), wallMaterial);
            var entrances = BuildEntrances(enemyMaterial);
            ConnectScene(scene, emberPrefab, emberUnit, gate, entrances, round);

            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                throw new InvalidOperationException($"개발 씬을 저장하지 못했다. {ScenePath}");
            }
        }

        private static GameObject BuildDummyPrefab(UnitDefinitionAsset unit, Material material)
        {
            var dummy = new GameObject("DummyEnemy");
            try
            {
                var bodyCenter = Vector3.up;
                var controller = dummy.AddComponent<CharacterController>();
                controller.center = bodyCenter;
                controller.height = 2f;
                controller.radius = 0.4f;
                var motor = new SerializedObject(dummy.AddComponent<UnitMotorDriver>());
                motor.FindProperty("definition").objectReferenceValue = unit;
                motor.ApplyModifiedPropertiesWithoutUndo();
                dummy.AddComponent<UnitLink>();

                var visual = PlacePrimitive(PrimitiveType.Capsule, "Visual", bodyCenter,
                    new Vector3(0.8f, 1f, 0.8f), material);
                Object.DestroyImmediate(visual.GetComponent<Collider>());
                visual.transform.SetParent(dummy.transform, false);

                var prefab = PrefabUtility.SaveAsPrefabAsset(dummy, DummyPrefabPath);
                return prefab != null ? prefab : throw new InvalidOperationException($"프리팹을 저장하지 못했다. {DummyPrefabPath}");
            }
            finally
            {
                Object.DestroyImmediate(dummy);
            }
        }

        private static RoundWavesAsset BuildRound(EnemyTypeAsset enemy)
        {
            return WriteAsset<RoundWavesAsset>(RoundPath, data =>
            {
                data.FindProperty("duration").floatValue = 60f;
                data.FindProperty("entranceCount").intValue = 3;
                var waves = data.FindProperty("waves");
                waves.arraySize = 3;
                var first = SetWave(waves, 0, "세 입구 동시 스폰", 3f, 1);
                SetEntry(first, 0, enemy, WaveSpawnEntry.AllEntrances, 3, 0f, 0f);
                var second = SetWave(waves, 1, "순환 스폰", 22f, 1);
                SetEntry(second, 0, enemy, WaveSpawnEntry.AllEntrances, 6, 0.65f, 0f);
                var third = SetWave(waves, 2, "입구별 스폰", 44f, 3);
                SetEntry(third, 0, enemy, 0, 2, 1.5f, 0f);
                SetEntry(third, 1, enemy, 1, 2, 1.5f, 1f);
                SetEntry(third, 2, enemy, 2, 2, 1.5f, 2f);
            });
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

        private static Transform[] BuildEntrances(Material material)
        {
            var root = new GameObject("Entrances").transform;
            var entrances = new Transform[3];
            for (var i = 0; i < entrances.Length; i++)
            {
                var entrance = new GameObject($"Entrance {i}").transform;
                entrance.SetParent(root, false);
                entrance.SetPositionAndRotation(new Vector3(18f, 0f, (i - 1) * 11f), Quaternion.Euler(0f, -90f, 0f));
                var marker = PlacePrimitive(PrimitiveType.Cylinder, "Marker", Vector3.up * 0.025f,
                    new Vector3(3f, 0.035f, 3f), material);
                Object.DestroyImmediate(marker.GetComponent<Collider>());
                marker.transform.SetParent(entrance, false);
                entrances[i] = entrance;
            }

            return entrances;
        }

        private static void ConnectScene(Scene scene, GameObject emberPrefab, UnitDefinitionAsset emberUnit,
            GateLink gate, Transform[] entrances, RoundWavesAsset round)
        {
            var matchObject = new GameObject("Match");
            var runner = matchObject.AddComponent<MatchRunner>();
            var spawner = matchObject.AddComponent<WaveSpawner>();
            var bootstrap = matchObject.AddComponent<EnemyWaveBootstrap>();
            var pool = new GameObject("Pool").AddComponent<PoolService>();

            var playerPosition = new Vector3(-8f, 0f, 0f);
            var matchData = new SerializedObject(runner);
            matchData.FindProperty("baseLink").objectReferenceValue = gate;
            matchData.FindProperty("playerDefinition").objectReferenceValue = emberUnit;
            matchData.FindProperty("playerSpawnPosition").vector3Value = playerPosition;
            matchData.FindProperty("playerRevivePoint").vector3Value = new Vector3(-14f, 0f, 0f);
            matchData.ApplyModifiedPropertiesWithoutUndo();

            var player = (GameObject)PrefabUtility.InstantiatePrefab(emberPrefab, scene);
            player.transform.SetPositionAndRotation(playerPosition, Quaternion.Euler(0f, 90f, 0f));
            PrefabUtility.RecordPrefabInstancePropertyModifications(player.transform);
            var emberData = new SerializedObject(player.GetComponent<EmberPlayer>());
            emberData.FindProperty("runner").objectReferenceValue = runner;
            emberData.ApplyModifiedPropertiesWithoutUndo();

            var spawnerData = new SerializedObject(spawner);
            spawnerData.FindProperty("runner").objectReferenceValue = runner;
            spawnerData.FindProperty("round").objectReferenceValue = round;
            spawnerData.FindProperty("pool").objectReferenceValue = pool;
            spawnerData.FindProperty("spawnSpread").floatValue = 2.8f;
            var entranceArray = spawnerData.FindProperty("entrances");
            entranceArray.arraySize = entrances.Length;
            for (var i = 0; i < entrances.Length; i++)
            {
                entranceArray.GetArrayElementAtIndex(i).objectReferenceValue = entrances[i];
            }

            spawnerData.ApplyModifiedPropertiesWithoutUndo();

            var bootData = new SerializedObject(bootstrap);
            bootData.FindProperty("runner").objectReferenceValue = runner;
            bootData.FindProperty("spawner").objectReferenceValue = spawner;
            bootData.FindProperty("pool").objectReferenceValue = pool;
            bootData.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject PlacePrimitive(PrimitiveType type, string name, Vector3 position, Vector3 scale,
            Material material)
        {
            var primitive = GameObject.CreatePrimitive(type);
            primitive.name = name;
            primitive.transform.position = position;
            primitive.transform.localScale = scale;
            primitive.GetComponent<Renderer>().sharedMaterial = material;
            return primitive;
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
