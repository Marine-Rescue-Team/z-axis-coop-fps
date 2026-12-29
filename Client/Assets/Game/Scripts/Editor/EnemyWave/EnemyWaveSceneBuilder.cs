using System;
using System.IO;
using Game.Core;
using Game.Data;
using Game.Dev.EnemyWave;
using Game.Enemies;
using Game.Hud;
using Game.MatchFlow;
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

namespace Game.EnemyWave.Editor
{
    /// <summary>
    /// 배불뚝이와 키다리의 에셋·프리팹, 세 입구가 있는 개발 씬을 만든다. 여러 번 돌려도 같은 결과를 낸다.
    /// NavMesh는 굽지 않는다. 씬의 부트스트랩이 플레이를 시작할 때 굽는다(구운 데이터를 커밋하지 않기 위해).
    /// </summary>
    public static class EnemyWaveSceneBuilder
    {
        private const string GameFolder = "Assets/Game";
        private const string OutputFolder = GameFolder + "/Scenes/Dev/EnemyWave";
        private const string ScenePath = OutputFolder + "/EnemyWaveDev.unity";
        private const string RoundPath = OutputFolder + "/EnemyWaveRound.asset";

        private const string DataFolder = GameFolder + "/Data";
        private const string EnemyDataFolder = DataFolder + "/Enemies";
        private const string PrefabFolder = GameFolder + "/Prefabs";
        private const string EnemyPrefabFolder = PrefabFolder + "/Enemies";
        private const string PotbellyUnitPath = EnemyDataFolder + "/PotbellyUnit.asset";
        private const string PotbellyAttackPath = EnemyDataFolder + "/PotbellyAttack.asset";
        private const string PotbellyTypePath = EnemyDataFolder + "/PotbellyType.asset";
        private const string PotbellyPrefabPath = EnemyPrefabFolder + "/Potbelly.prefab";
        private const string LankyUnitPath = EnemyDataFolder + "/LankyUnit.asset";
        private const string LankyAttackPath = EnemyDataFolder + "/LankyAttack.asset";
        private const string LankyTypePath = EnemyDataFolder + "/LankyType.asset";
        private const string LankyPrefabPath = EnemyPrefabFolder + "/Lanky.prefab";
        private const string LankyModelPath = GameFolder + "/Art/Characters/Lanky/Model/Lanky.fbx";
        private const string LankyMaterialPath = GameFolder + "/Art/Characters/Lanky/Materials/Lanky_Body.mat";
        private const string LankyProjectilePath = EnemyPrefabFolder + "/LankyProjectile.prefab";

        // #35의 임시 더미. 더 만들지 않고, 남아 있으면 지운다.
        private static readonly string[] ObsoleteAssetPaths =
        {
            OutputFolder + "/DummyEnemy.prefab",
            OutputFolder + "/DummyEnemyType.asset",
            OutputFolder + "/DummyEnemyUnit.asset",
        };

        // 배불뚝이 몸: 가로로 넓은 캡슐. CharacterController와 보이는 모양을 같은 치수로 맞춘다.
        // 키(높이)는 기획서 캐릭터 크기 표의 값(배불뚝이 160cm, 키다리 200cm, #235). 반지름은 기획서에 판정 값이 없어(미정) 임시 값이다.
        // 머리 판정 치수 테스트(HeadHitboxTests)가 같은 값을 쓰도록 internal로 연다.
        internal const float PotbellyRadius = 0.65f;
        internal const float PotbellyHeight = 1.6f;
        internal const float LankyRadius = 0.3f;
        internal const float LankyHeight = 2.0f;

        // 머리 구(HeadSphere). 근거는 HeadSphere 주석.
        // 반경 상한, m. 굵은 배불뚝이의 머리 아랫면이 가슴까지 내려오지 않게 한다.
        private const float MaxHeadRadius = 0.25f;
        // HeadHitbox.Radius의 최소값.
        private const float MinHeadRadius = 0.01f;
        // 머리 꼭대기를 몸 캡슐 꼭대기에서 이만큼 아래에 둔다, m.
        private const float HeadTopClearance = 0.02f;
        private const float LankyProjectileDiameter = 0.35f;

        private const string CharacterTestFolder = GameFolder + "/Scenes/Dev/CharacterTest";
        private const string FloorMaterialPath = CharacterTestFolder + "/CharacterTest_Floor.mat";
        private const string WallMaterialPath = CharacterTestFolder + "/CharacterTest_Wall.mat";
        private const string GateMaterialPath = CharacterTestFolder + "/CharacterTest_Base.mat";
        private const string EnemyMaterialPath = PrefabFolder + "/Materials/Enemy.mat";
        private const string EmberPrefabPath = GameFolder + "/Prefabs/EmberPlayer.prefab";
        private const string EmberUnitPath = GameFolder + "/Data/Heroes/Ember.asset";
        private const string FeedbackPrefabFolder = PrefabFolder + "/Feedback";
        private const string HudPrefabPath = PrefabFolder + "/UI/MatchHud.prefab";

        // 피격·쓰러짐 표시가 뜨는 자리. 머리 위로 이만큼(m).
        private const float FeedbackHeadClearance = 0.3f;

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
            EnsureFolder(DataFolder, "Enemies");
            EnsureFolder(PrefabFolder, "Enemies");
            EnsureFolder(PrefabFolder, "UI");
            var potbellyType = BuildPotbelly(enemyMaterial);
            var lankyType = BuildLanky(enemyMaterial);
            var round = BuildRound(potbellyType, lankyType);
            DeleteObsoleteAssets();

            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            // NavMesh는 이 부모 아래의 맵 지오메트리만 굽는다. 플레이어와 적은 여기 넣지 않는다.
            var level = new GameObject("Level");
            var surface = level.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;

            PlacePrimitive(PrimitiveType.Cube, "Floor", new Vector3(0f, -0.5f, 0f),
                new Vector3(46f, 1f, 36f), floorMaterial).transform.SetParent(level.transform, true);
            var gateObject = PlacePrimitive(PrimitiveType.Cube, "Base", new Vector3(-17f, 2f, 0f),
                new Vector3(1f, 4f, 6f), gateMaterial);
            gateObject.transform.SetParent(level.transform, true);
            var gate = gateObject.AddComponent<GateLink>();
            PlacePrimitive(PrimitiveType.Cube, "North Divider", new Vector3(10f, 1.5f, 5.5f),
                new Vector3(13f, 3f, 1f), wallMaterial).transform.SetParent(level.transform, true);
            PlacePrimitive(PrimitiveType.Cube, "South Divider", new Vector3(10f, 1.5f, -5.5f),
                new Vector3(13f, 3f, 1f), wallMaterial).transform.SetParent(level.transform, true);
            var entrances = BuildEntrances(enemyMaterial);
            ConnectScene(scene, emberPrefab, emberUnit, gate, gateObject.GetComponent<BoxCollider>(), surface,
                entrances, round, BuildHudPrefab());

            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                throw new InvalidOperationException($"개발 씬을 저장하지 못했다. {ScenePath}");
            }
        }

        /// <summary>배불뚝이의 유닛·공격·적 종류 에셋과 프리팹을 만들거나 덮어쓴다. 적 종류 에셋을 돌려준다.</summary>
        private static EnemyTypeAsset BuildPotbelly(Material material)
        {
            var unit = WriteAsset<UnitDefinitionAsset>(PotbellyUnitPath, data =>
            {
                data.FindProperty("maxHealth").intValue = 150;
                // 쓰러진 몸은 남아 있다가 적 종류의 남는 시간 뒤에 스포너가 제거한다(#145). 자동 부활은 기본값(꺼짐) 그대로.
                data.FindProperty("removeOnDowned").boolValue = false;
                data.FindProperty("maxSpeed").floatValue = 3.5f;
                data.FindProperty("jumpSpeed").floatValue = 0f;
            });
            var attack = WriteAsset<AttackDefinitionAsset>(PotbellyAttackPath, data =>
            {
                // 기획서: 거점 도착 약 1.5초 뒤부터 2초마다 15.
                data.FindProperty("damage").intValue = 15;
                data.FindProperty("fireInterval").floatValue = 2f;
                data.FindProperty("range").floatValue = 1.6f;
                data.FindProperty("magazineSize").intValue = 0;
                data.FindProperty("reloadTime").floatValue = 0f;
            });
            var prefab = BuildEnemyPrefab<GateAttackerDriver>(PotbellyPrefabPath, unit,
                PotbellyRadius, PotbellyHeight,
                root => AddCapsuleVisual(root, material, PotbellyRadius, PotbellyHeight));
            return WriteAsset<EnemyTypeAsset>(PotbellyTypePath, data =>
            {
                data.FindProperty("id").stringValue = "potbelly";
                data.FindProperty("displayName").stringValue = "심술궂은 배불뚝이";
                data.FindProperty("unit").objectReferenceValue = unit;
                data.FindProperty("prefab").objectReferenceValue = prefab;
                data.FindProperty("attack").objectReferenceValue = attack;
                data.FindProperty("gateArrivalDelay").floatValue = 1.5f;
                // 기획서: 쓰러진 적은 약 5초 남아 있다가 사라진다.
                data.FindProperty("corpseLingerTime").floatValue = 5f;
            });
        }

        /// <summary>
        /// 적 프리팹에 피격·쓰러짐·부활·무적 표시(UnitFeedback)를 붙인다. UnitLink가 있는 맨 위 오브젝트에 붙여야 한다.
        /// 표시 프리팹은 Prefabs/Feedback의 적용 임시 프리팹이다(Scripts/Runtime/Feedback/README_UnitFeedback.md).
        /// </summary>
        private static void AddUnitFeedback(GameObject root, float bodyHeight)
        {
            var feedback = new SerializedObject(root.AddComponent<UnitFeedback>());
            feedback.FindProperty("offset").vector3Value = new Vector3(0f, bodyHeight + FeedbackHeadClearance, 0f);
            feedback.FindProperty("damagedPrefab").objectReferenceValue = LoadFeedbackPrefab("FB_Enemy_Damaged");
            feedback.FindProperty("downedPrefab").objectReferenceValue = LoadFeedbackPrefab("FB_Enemy_Downed");
            feedback.FindProperty("revivedPrefab").objectReferenceValue = LoadFeedbackPrefab("FB_Enemy_Revived");
            feedback.FindProperty("invinciblePrefab").objectReferenceValue = LoadFeedbackPrefab("FB_Enemy_Invincible");
            feedback.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// 적 프리팹에 머리 위 표시(UnitOverheadFeedback: 체력바, 기절, 붙잡힘)를 붙인다(#156). UnitLink가 있는 맨 위 오브젝트에 붙여야 한다.
        /// 표시 프리팹은 Prefabs/Feedback의 임시 프리팹이다(Scripts/Runtime/Feedback/README_UnitOverheadFeedback.md).
        /// </summary>
        private static void AddOverheadFeedback(GameObject root, float bodyHeight)
        {
            var feedback = new SerializedObject(root.AddComponent<UnitOverheadFeedback>());
            feedback.FindProperty("offset").vector3Value = new Vector3(0f, bodyHeight + FeedbackHeadClearance, 0f);
            feedback.FindProperty("alivePrefab").objectReferenceValue = LoadFeedbackPrefab("FB_Unit_HealthBar_Enemy");
            feedback.FindProperty("stunnedPrefab").objectReferenceValue = LoadFeedbackPrefab("FB_Unit_Stunned");
            feedback.FindProperty("heldPrefab").objectReferenceValue = LoadFeedbackPrefab("FB_Unit_Held");
            feedback.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject LoadFeedbackPrefab(string name)
        {
            var path = $"{FeedbackPrefabFolder}/{name}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            return prefab != null ? prefab : throw new InvalidOperationException($"표시 프리팹이 없다. {path}");
        }

        /// <summary>키다리와 투척물의 프리팹, 유닛·공격·적 종류 에셋을 만든다.</summary>
        private static EnemyTypeAsset BuildLanky(Material material)
        {
            var unit = WriteAsset<UnitDefinitionAsset>(LankyUnitPath, data =>
            {
                data.FindProperty("maxHealth").intValue = 100;
                data.FindProperty("removeOnDowned").boolValue = false;
                data.FindProperty("maxSpeed").floatValue = 3f;
                data.FindProperty("jumpSpeed").floatValue = 0f;
            });
            var attack = WriteAsset<AttackDefinitionAsset>(LankyAttackPath, data =>
            {
                // 기획서: 투척 피해는 플레이어와 거점 모두 15.
                data.FindProperty("damage").intValue = 15;
                data.FindProperty("fireInterval").floatValue = 2.5f;
                data.FindProperty("range").floatValue = 16f;
                data.FindProperty("magazineSize").intValue = 0;
                data.FindProperty("reloadTime").floatValue = 0f;
            });
            var prefab = BuildEnemyPrefab<RangedHarasserDriver>(LankyPrefabPath, unit,
                LankyRadius, LankyHeight, AddLankyVisual);
            var projectile = BuildLankyProjectilePrefab(material);
            return WriteAsset<EnemyTypeAsset>(LankyTypePath, data =>
            {
                data.FindProperty("id").stringValue = "lanky";
                data.FindProperty("displayName").stringValue = "피폐한 키다리";
                data.FindProperty("unit").objectReferenceValue = unit;
                data.FindProperty("prefab").objectReferenceValue = prefab;
                data.FindProperty("attack").objectReferenceValue = attack;
                data.FindProperty("corpseLingerTime").floatValue = 5f;
                data.FindProperty("preferredDistance").floatValue = 12f;
                data.FindProperty("distanceTolerance").floatValue = 4f;
                data.FindProperty("stopsToAttack").boolValue = true;
                data.FindProperty("aimTime").floatValue = 0.5f;
                data.FindProperty("projectileFlightTime").floatValue = 0.8f;
                data.FindProperty("blastRadius").floatValue = 2f;
                data.FindProperty("knockbackDistance").floatValue = 1.5f;
                data.FindProperty("knockbackDuration").floatValue = 0.2f;
                data.FindProperty("projectilePrefab").objectReferenceValue = projectile;
            });
        }

        private static GameObject BuildEnemyPrefab<T>(string path, UnitDefinitionAsset unit,
            float radius, float height, Action<GameObject> addVisual) where T : MonoBehaviour
        {
            var root = new GameObject(Path.GetFileNameWithoutExtension(path));
            try
            {
                var bodyCenter = new Vector3(0f, height * 0.5f, 0f);

                // 플레이어 무기의 레이캐스트(트리거 제외)는 CharacterController도 맞히므로 피격 판정은 이것 하나로 한다.
                var controller = root.AddComponent<CharacterController>();
                controller.center = bodyCenter;
                controller.height = height;
                controller.radius = radius;
                var motor = new SerializedObject(root.AddComponent<UnitMotorDriver>());
                motor.FindProperty("definition").objectReferenceValue = unit;
                motor.ApplyModifiedPropertiesWithoutUndo();
                root.AddComponent<UnitLink>();
                AddUnitFeedback(root, height);
                AddOverheadFeedback(root, height);
                root.AddComponent<EnemyNavigator>();
                root.AddComponent<EnemyBody>();
                root.AddComponent<BlockAvoidance>();
                root.AddComponent<T>();

                // 머리 판정(#144). 콜라이더 없는 구라 이동·돌진 같은 물리에는 영향이 없다(Scripts/Runtime/README_HeadHitbox.md).
                // 프리팹은 매번 새 root에서 만들어 덮어쓰므로 Head가 겹쳐 생기지 않는다.
                HeadSphere(radius, height, out var headHeight, out var headRadius);
                var head = new GameObject("Head");
                head.transform.SetParent(root.transform, false);
                head.transform.localPosition = new Vector3(0f, headHeight, 0f);
                head.AddComponent<HeadHitbox>().Radius = headRadius;

                addVisual(root);
                AddAttackFeedback(root);
                AddBoostBody(root, radius, height);

                return SavePrefab(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 강화(#354)를 받는 몸과 그 표시를 붙인다. 이동 속도는 발밑 하늘색 원판, 공격력은 몸통을 감싼 붉은 캡슐이고 꺼 둔 채로 시작한다.
        /// 이미 붙어 있으면 그대로 둔다(모양을 바꾸려면 자식을 지우고 다시 만든다). 임시 모양이다.
        /// </summary>
        internal static void AddBoostBody(GameObject root, float radius, float height)
        {
            if (!root.TryGetComponent<EnemyBoostBody>(out var body))
            {
                body = root.AddComponent<EnemyBoostBody>();
            }

            var data = new SerializedObject(body);
            data.FindProperty("speedAura").objectReferenceValue = AddAura(root, PrimitiveType.Cylinder, "Speed Aura",
                new Vector3(0f, 0.05f, 0f), new Vector3(radius * 3.2f, 0.03f, radius * 3.2f), "FB_SkyBlue_Transparent");
            data.FindProperty("attackAura").objectReferenceValue = AddAura(root, PrimitiveType.Capsule, "Attack Aura",
                new Vector3(0f, height * 0.5f, 0f), new Vector3(radius * 2.5f, height * 0.54f, radius * 2.5f),
                "FB_Red_Transparent");
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject AddAura(GameObject root, PrimitiveType type, string name, Vector3 position, Vector3 scale,
            string materialName)
        {
            var previous = root.transform.Find(name);
            if (previous != null)
            {
                return previous.gameObject;
            }

            var aura = PlacePrimitive(type, name, position, scale,
                LoadRequired<Material>($"{FeedbackPrefabFolder}/Materials/{materialName}.mat"));
            Object.DestroyImmediate(aura.GetComponent<Collider>());
            aura.transform.SetParent(root.transform, false);
            aura.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            aura.SetActive(false);
            return aura;
        }

        /// <summary>적의 공격 표시(#199). 보이는 몸(Visual)을 붙인 뒤에 부른다. 보스 빌더도 쓴다.</summary>
        internal static void AddAttackFeedback(GameObject root)
        {
            var feedback = new SerializedObject(root.AddComponent<EnemyAttackFeedback>());
            feedback.FindProperty("visual").objectReferenceValue = root.transform.Find("Visual");
            feedback.FindProperty("hitPrefab").objectReferenceValue = LoadFeedbackPrefab("FB_Impact");
            feedback.FindProperty("muzzleFlashPrefab").objectReferenceValue = LoadFeedbackPrefab("FB_MuzzleFlash");
            feedback.FindProperty("tracerPrefab").objectReferenceValue = LoadFeedbackPrefab("FB_Tracer");
            feedback.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>투척물이 떨어진 자리에 띄울 표시를 넣는다(#199).</summary>
        internal static void SetBlastPrefab(EnemyProjectile projectile, string feedbackName)
        {
            var data = new SerializedObject(projectile);
            data.FindProperty("blastPrefab").objectReferenceValue = LoadFeedbackPrefab(feedbackName);
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>모델이 없는 적의 임시 겉모습. 기본 캡슐(반지름 0.5, 높이 2)을 CharacterController와 같은 치수로 늘린다.</summary>
        private static void AddCapsuleVisual(GameObject root, Material material, float radius, float height)
        {
            var visual = PlacePrimitive(PrimitiveType.Capsule, "Visual", new Vector3(0f, height * 0.5f, 0f),
                new Vector3(radius * 2f, height * 0.5f, radius * 2f), material);
            Object.DestroyImmediate(visual.GetComponent<Collider>());
            visual.transform.SetParent(root.transform, false);
        }

        /// <summary>
        /// 키다리 모델(#272). 키 200cm와 발 위치(원점)는 모델 가져오기 설정(Scale Factor 2)에서 맞춘다. 판정은 바꾸지 않는다.
        /// </summary>
        private static void AddLankyVisual(GameObject root)
        {
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(LoadRequired<GameObject>(LankyModelPath));
            visual.name = "Visual";
            visual.transform.SetParent(root.transform, false);
            visual.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial = LoadRequired<Material>(LankyMaterialPath);
        }

        /// <summary>
        /// 몸 캡슐(발이 원점, 중심 높이 bodyHeight / 2, 반지름 bodyRadius, 높이 bodyHeight)에 맞춘 머리 구.
        /// centerHeight는 Head 오브젝트의 높이(발 기준), headRadius는 HeadHitbox의 Radius다.
        /// 머리는 몸에 맞은 레이만 본다(HeadHitbox). 사격의 몸 판정은 CharacterController에 선언된 캡슐 그대로다
        /// (PlayerWeapon.FindHit, BodyHitShape, #237). 보이는 몸(Visual)은 기본 캡슐 메시(반지름 0.5, 높이 2)를
        /// 가로 2 × 반지름, 세로 높이 / 2로 늘린 것이라, 위쪽 끝은 반구가 아니라 세로 반축 높이 / 4, 가로 반축 반지름인 타원이다.
        /// 머리 구는 보이는 몸 안과 선언된 캡슐 안에 함께 넣는다. 선언된 캡슐 안이라 머리를 지나는 레이는 늘 몸에 먼저 맞는다.
        /// - 높이: 머리 꼭대기를 몸 꼭대기(보이는 머리)에서 HeadTopClearance만큼 아래에 둔다.
        /// - 반경: min(MaxHeadRadius, a, b² / a) (a = 높이 / 4, b = 반지름). 꼭대기에 안쪽으로 닿는 원이 타원
        ///   (세로 반축 a, 가로 반축 b) 안에 드는 가장 큰 반경이다. 거기서 아래로 내려도 타원(그 아래는 원기둥) 안에 남는다.
        ///   이 값은 늘 b 이하라, 축 위의 구는 선언된 캡슐(위 반구 반지름 b)에도 든다.
        /// 결과: 배불뚝이(0.65, 1.6) 반경 0.25, 중심 1.33(1.08~1.58). 키다리(0.3, 2.0) 반경 0.18, 중심 1.80(1.62~1.98).
        /// 보스(0.8; 3.0, 3.2, 3.4) 반경 0.25, 중심 2.73, 2.93, 3.13.
        /// 반경이 MinHeadRadius보다 작아지거나 머리 아랫면이 몸 중심 아래로 내려가면(몸이 작으면) 거부한다.
        /// </summary>
        internal static void HeadSphere(float bodyRadius, float bodyHeight, out float centerHeight, out float headRadius)
        {
            var capHalfHeight = bodyHeight * 0.25f;
            var fit = Mathf.Min(capHalfHeight, bodyRadius * bodyRadius / capHalfHeight);
            headRadius = Mathf.Min(MaxHeadRadius, fit);
            var bodyCenterHeight = bodyHeight * 0.5f;
            centerHeight = bodyHeight - HeadTopClearance - headRadius;
            if (headRadius < MinHeadRadius || centerHeight - headRadius < bodyCenterHeight)
            {
                throw new ArgumentOutOfRangeException(nameof(bodyRadius),
                    $"몸(반지름 {bodyRadius}, 높이 {bodyHeight})이 작아 머리 구가 보이는 몸에 들어가지 않는다.");
            }
        }

        private static GameObject BuildLankyProjectilePrefab(Material material)
        {
            var root = PlacePrimitive(PrimitiveType.Sphere, Path.GetFileNameWithoutExtension(LankyProjectilePath),
                Vector3.zero, Vector3.one * LankyProjectileDiameter, material);
            try
            {
                Object.DestroyImmediate(root.GetComponent<Collider>());
                SetBlastPrefab(root.AddComponent<EnemyProjectile>(), "FB_Enemy_Blast");
                return SavePrefab(root, LankyProjectilePath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// 최소 HUD(#36), 스킬 칸(#212), 승리·패배 화면(#202) 프리팹. 이을 참조가 없다(HUD는 MatchViews에서 읽으므로 어느 씬에 놓아도 된다, #192).
        /// </summary>
        private static GameObject BuildHudPrefab()
        {
            var root = new GameObject(Path.GetFileNameWithoutExtension(HudPrefabPath));
            try
            {
                root.AddComponent<MatchHud>();
                root.AddComponent<AbilityHud>();
                root.AddComponent<MatchResultScreen>();
                return SavePrefab(root, HudPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject SavePrefab(GameObject root, string path)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            return prefab != null ? prefab : throw new InvalidOperationException($"프리팹을 저장하지 못했다. {path}");
        }

        private static void DeleteObsoleteAssets()
        {
            foreach (var path in ObsoleteAssetPaths)
            {
                if (AssetDatabase.LoadMainAssetAtPath(path) != null && !AssetDatabase.DeleteAsset(path))
                {
                    throw new InvalidOperationException($"지난 임시 에셋을 지우지 못했다. {path}");
                }
            }
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{name}"))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }

        private static RoundWavesAsset BuildRound(EnemyTypeAsset potbelly, EnemyTypeAsset lanky)
        {
            return WriteAsset<RoundWavesAsset>(RoundPath, data =>
            {
                data.FindProperty("duration").floatValue = 60f;
                data.FindProperty("entranceCount").intValue = 3;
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
            GateLink gate, BoxCollider gateCollider, NavMeshSurface surface, Transform[] entrances,
            RoundWavesAsset round, GameObject hudPrefab)
        {
            var matchObject = new GameObject("Match");
            var runner = matchObject.AddComponent<MatchRunner>();
            var spawner = matchObject.AddComponent<WaveSpawner>();
            var context = matchObject.AddComponent<EnemyContext>();
            var initializer = matchObject.AddComponent<WaveEnemyInitializer>();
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
            // 이 씬에 놓는 플레이어는 이 PC의 플레이어다(프리팹은 누구의 것도 아니다).
            var localityData = new SerializedObject(player.GetComponent<PlayerLocality>());
            localityData.FindProperty("isLocalPlayer").boolValue = true;
            localityData.ApplyModifiedPropertiesWithoutUndo();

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

            var contextData = new SerializedObject(context);
            contextData.FindProperty("gate").objectReferenceValue = gate;
            contextData.FindProperty("gateCollider").objectReferenceValue = gateCollider;
            contextData.ApplyModifiedPropertiesWithoutUndo();

            var initializerData = new SerializedObject(initializer);
            initializerData.FindProperty("spawner").objectReferenceValue = spawner;
            initializerData.FindProperty("runner").objectReferenceValue = runner;
            initializerData.FindProperty("context").objectReferenceValue = context;
            initializerData.FindProperty("pool").objectReferenceValue = pool;
            initializerData.ApplyModifiedPropertiesWithoutUndo();

            var bootData = new SerializedObject(bootstrap);
            bootData.FindProperty("runner").objectReferenceValue = runner;
            bootData.FindProperty("spawner").objectReferenceValue = spawner;
            bootData.FindProperty("pool").objectReferenceValue = pool;
            bootData.FindProperty("navMeshSurface").objectReferenceValue = surface;
            bootData.ApplyModifiedPropertiesWithoutUndo();

            // HUD는 MatchViews에서 읽으므로 이을 참조가 없다(#192).
            PrefabUtility.InstantiatePrefab(hudPrefab, scene);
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
