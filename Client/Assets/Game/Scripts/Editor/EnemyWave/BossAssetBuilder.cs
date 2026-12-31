using System;
using System.IO;
using Game.Data;
using Game.Enemies;
using Game.Runtime;
using Game.Runtime.Feedback;
using Game.Waves;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.EnemyWave.Editor
{
    /// <summary>
    /// 임시 보스 셋(장난감 병정, 트리 맨, 가짜 산타, #198)의 유닛·공격·적 종류 에셋과 프리팹을 만들거나 덮어쓴다.
    /// 여러 번 돌려도 같은 결과를 내고, 기존 에셋을 가리키는 참조(판 계획 등)는 유지한다.
    /// 수치는 기획서 "보스 수치 (초안)"의 3명 기준이다(인원 보정은 #197).
    /// 장난감 병정의 스킬과 궁극기(#354)에 쓰는 북, 모자 쓴 배불뚝이, 기술 수치도 만든다. 트리 맨의 그랩과 별(#355)에 쓰는 줄, 별, 기술 수치, 가짜 산타의 썰매와 루돌프 터렛(#356)도 만든다. 장난감 병정은 모델(#313)이고, 나머지 둘은 임시 캡슐이라 큰 몸집과 색으로 구분한다.
    /// </summary>
    public static class BossAssetBuilder
    {
        private const string GameFolder = "Assets/Game";
        private const string EnemyDataFolder = GameFolder + "/Data/Enemies";
        private const string EnemyPrefabFolder = GameFolder + "/Prefabs/Enemies";
        private const string PotbellyPrefabPath = EnemyPrefabFolder + "/Potbelly.prefab";
        private const string EnemyMaterialPath = GameFolder + "/Prefabs/Materials/Enemy.mat";
        private const string BossMaterialPath = GameFolder + "/Prefabs/Materials/Boss.mat";
        // 장난감 병정 모델(#313). 임포트 설정에서 키를 ToySoldierHeight로 맞춰 두었다.
        private const string ToySoldierModelPath = GameFolder + "/Art/Characters/ToySoldier/Model/ToySoldier.fbx";
        private const string ToySoldierMaterialPath = GameFolder + "/Art/Characters/ToySoldier/Materials/ToySoldier_Body.mat";
        private const string FeedbackPrefabFolder = GameFolder + "/Prefabs/Feedback";

        internal const string ToySoldierTypePath = EnemyDataFolder + "/ToySoldierType.asset";
        internal const string TreeManTypePath = EnemyDataFolder + "/TreeManType.asset";
        internal const string FakeSantaTypePath = EnemyDataFolder + "/FakeSantaType.asset";

        // 보스 몸: 일반 적(배불뚝이 반지름 0.65·높이 1.6, 키다리 0.3·2.0)보다 크게 해 구분한다(기획서: 큰 몸집으로 일반 적과 구분).
        // 반지름은 계단과 입구 길(폭 5.6m)을 지나도록 배불뚝이보다 조금만 크게 둔다.
        internal const float BossRadius = 0.8f;
        internal const float ToySoldierHeight = 3.0f;
        internal const float TreeManHeight = 3.4f;
        internal const float FakeSantaHeight = 3.2f;
        private const float TreeManBulbDiameter = 0.5f;
        private const float StarRadius = 0.6f;

        // 보스 색. 일반 적(붉은색)과 구분되는 금색.
        private static readonly Color BossColor = new Color(0.95f, 0.75f, 0.15f, 1f);

        // 피격·쓰러짐 표시가 뜨는 자리. 머리 위로 이만큼(m). 일반 적과 같다.
        private const float FeedbackHeadClearance = 0.3f;

        [MenuItem("Game/Dev/Build Boss Assets")]
        public static void Build()
        {
            var material = BuildMaterial();
            BuildToySoldier();
            BuildTreeMan(material);
            BuildFakeSanta(material);
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// 장난감 병정: 플레이어에게 다가와 6m에서 멈추고 나팔 모양 샷건을 쏜다(즉시 명중).
        /// 피해는 5m 안 45, 15m에서 15까지 곧게 줄고(배율 1/3), 15m 밖은 사거리 밖이라 없다. 1.2초 간격, 6발 / 2.5초.
        /// </summary>
        private static void BuildToySoldier()
        {
            var unit = WriteUnit("ToySoldierUnit", 6000, 3.5f);
            var attack = WriteAsset<AttackDefinitionAsset>(EnemyDataFolder + "/ToySoldierAttack.asset", data =>
            {
                SetAttack(data, 45, 1.2f, 15f, 6, 2.5f);
                data.FindProperty("useDistanceFalloff").boolValue = true;
                data.FindProperty("falloffStartDistance").floatValue = 5f;
                data.FindProperty("falloffEndDistance").floatValue = 15f;
                // 15m에서 15 = 45 × 1/3. 공격은 배율을 소수 넷째 자리로 반올림하므로 45 × 0.3333 = 14.9985 → 15.
                data.FindProperty("falloffMinMultiplier").floatValue = 15f / 45f;
            });
            var prefab = BuildPrefab(EnemyPrefabFolder + "/ToySoldier.prefab", unit, ToySoldierHeight,
                root =>
                {
                    AddToySoldierVisual(root);
                    root.AddComponent<ToySoldierSkillDriver>();
                });
            WriteType(ToySoldierTypePath, "toy-soldier", "장난감 병정", unit, prefab, attack, 6f, true, null,
                12f, 18f, 15, skills: BuildToySoldierSkills());
        }

        /// <summary>
        /// 장난감 병정의 기술(#354). 대기시간은 북 소환 25초, 병정 집결 45초. 북은 이동 속도 +30%(10초), 공격력 +20%(8초)를
        /// 10초마다 다시 건다. 병정은 10마리이고 동시 상한 30마리에 든다.
        /// </summary>
        private static ToySoldierSkillsAsset BuildToySoldierSkills()
        {
            // 강화를 받는 적은 배불뚝이와 키다리다. 이미 있는 프리팹에 붙인다.
            AddBoostBody(PotbellyPrefabPath, EnemyWaveSceneBuilder.PotbellyRadius, EnemyWaveSceneBuilder.PotbellyHeight);
            AddBoostBody(EnemyPrefabFolder + "/Lanky.prefab", EnemyWaveSceneBuilder.LankyRadius,
                EnemyWaveSceneBuilder.LankyHeight);
            var drum = BuildDrum();
            var soldier = BuildSoldier();
            return WriteAsset<ToySoldierSkillsAsset>(EnemyDataFolder + "/ToySoldierSkills.asset", data =>
            {
                data.FindProperty("firstSkillDelay").floatValue = 5f;
                data.FindProperty("skillCooldown").floatValue = 25f;
                data.FindProperty("ultimateCooldown").floatValue = 45f;
                data.FindProperty("drum").objectReferenceValue = drum;
                data.FindProperty("speedMultiplier").floatValue = 1.3f;
                data.FindProperty("speedDuration").floatValue = 10f;
                data.FindProperty("damageMultiplier").floatValue = 1.2f;
                data.FindProperty("damageDuration").floatValue = 8f;
                data.FindProperty("boostInterval").floatValue = 10f;
                data.FindProperty("soldier").objectReferenceValue = soldier;
                data.FindProperty("soldierCount").intValue = 10;
                data.FindProperty("maxAliveEnemies").intValue = 30;
            });
        }

        private static void AddBoostBody(string prefabPath, float radius, float height)
        {
            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                EnemyWaveSceneBuilder.AddBoostBody(root, radius, height);
                SavePrefab(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // 북: 체력 600(싱글 300은 스포너가 줄인다). 두뇌가 없어 움직이지 않고, 몸은 적과 같은 CharacterController라 모두와 부딪히고 총알에 맞는다.
        private static EnemyTypeAsset BuildDrum()
        {
            const float radius = 0.7f;
            const float height = 1.4f;
            var unit = WriteUnit("BoostDrumUnit", 600, 1f);
            var root = new GameObject("BoostDrum");
            try
            {
                var controller = root.AddComponent<CharacterController>();
                controller.center = new Vector3(0f, height * 0.5f, 0f);
                controller.height = height;
                controller.radius = radius;
                var motor = new SerializedObject(root.AddComponent<UnitMotorDriver>());
                motor.FindProperty("definition").objectReferenceValue = unit;
                motor.ApplyModifiedPropertiesWithoutUndo();
                root.AddComponent<UnitLink>();
                AddFeedback(root, height);
                root.AddComponent<EnemyBody>();
                root.AddComponent<BoostDrum>();

                var visual = new GameObject("Visual");
                visual.transform.SetParent(root.transform, false);
                AddPart(visual, PrimitiveType.Cylinder, "Shell", new Vector3(0f, height * 0.5f, 0f),
                    new Vector3(radius * 2f, height * 0.5f, radius * 2f), "FB_Red");
                AddPart(visual, PrimitiveType.Cylinder, "Top Rim", new Vector3(0f, height - 0.08f, 0f),
                    new Vector3(radius * 2.1f, 0.08f, radius * 2.1f), "FB_Yellow");
                AddPart(visual, PrimitiveType.Cylinder, "Bottom Rim", new Vector3(0f, 0.08f, 0f),
                    new Vector3(radius * 2.1f, 0.08f, radius * 2.1f), "FB_Yellow");
                AddPart(visual, PrimitiveType.Cylinder, "Skin", new Vector3(0f, height, 0f),
                    new Vector3(radius * 1.9f, 0.02f, radius * 1.9f), "FB_White");
                var prefab = SavePrefab(root, EnemyPrefabFolder + "/BoostDrum.prefab");
                return WriteAsset<EnemyTypeAsset>(EnemyDataFolder + "/BoostDrumType.asset", data =>
                {
                    data.FindProperty("id").stringValue = "boost-drum";
                    data.FindProperty("displayName").stringValue = "장난감 병정의 북";
                    data.FindProperty("unit").objectReferenceValue = unit;
                    data.FindProperty("prefab").objectReferenceValue = prefab;
                    // 부서진 북은 몸을 남기지 않는다.
                    data.FindProperty("corpseLingerTime").floatValue = 0f;
                });
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // 병정 모자를 쓴 배불뚝이: 배불뚝이 프리팹의 변형이라 배불뚝이를 고치면 따라온다. 수치도 배불뚝이와 같다.
        private static EnemyTypeAsset BuildSoldier()
        {
            const float hatHeight = 0.5f;
            var potbelly = LoadRequired<EnemyTypeAsset>(EnemyDataFolder + "/PotbellyType.asset");
            var root = (GameObject)PrefabUtility.InstantiatePrefab(LoadRequired<GameObject>(PotbellyPrefabPath));
            try
            {
                root.name = "SoldierPotbelly";
                var hat = new GameObject("Hat");
                hat.transform.SetParent(root.transform, false);
                hat.transform.localPosition = new Vector3(0f, EnemyWaveSceneBuilder.PotbellyHeight - 0.1f, 0f);
                AddPart(hat, PrimitiveType.Cylinder, "Crown", new Vector3(0f, hatHeight * 0.5f, 0f),
                    new Vector3(0.6f, hatHeight * 0.5f, 0.6f), "FB_Red");
                AddPart(hat, PrimitiveType.Cylinder, "Band", new Vector3(0f, 0.08f, 0f),
                    new Vector3(0.66f, 0.06f, 0.66f), "FB_Yellow");
                foreach (var component in new Component[]
                         { root.GetComponent<UnitFeedback>(), root.GetComponent<UnitOverheadFeedback>() })
                {
                    // 표시가 모자에 가리지 않게 올린다.
                    var feedback = new SerializedObject(component);
                    feedback.FindProperty("offset").vector3Value += Vector3.up * (hatHeight - 0.1f);
                    feedback.ApplyModifiedPropertiesWithoutUndo();
                }

                var prefab = SavePrefab(root, EnemyPrefabFolder + "/SoldierPotbelly.prefab");
                return WriteAsset<EnemyTypeAsset>(EnemyDataFolder + "/SoldierPotbellyType.asset", data =>
                {
                    data.FindProperty("id").stringValue = "soldier-potbelly";
                    data.FindProperty("displayName").stringValue = "병정 배불뚝이";
                    data.FindProperty("unit").objectReferenceValue = potbelly.Unit;
                    data.FindProperty("prefab").objectReferenceValue = prefab;
                    data.FindProperty("attack").objectReferenceValue = potbelly.Attack;
                    data.FindProperty("gateArrivalDelay").floatValue = potbelly.GateArrivalDelay;
                    data.FindProperty("corpseLingerTime").floatValue = potbelly.CorpseLingerTime;
                });
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void AddPart(GameObject parent, PrimitiveType type, string name, Vector3 position, Vector3 scale,
            string materialName)
        {
            PlacePrimitive(type, name, position, scale,
                    LoadRequired<Material>($"{FeedbackPrefabFolder}/Materials/{materialName}.mat"))
                .transform.SetParent(parent.transform, false);
        }

        /// <summary>
        /// 트리 맨: 키다리처럼 14m까지 다가와 전구를 던진다. 단일 투사체이고 범위 피해가 없으므로 하나만 맞히고(singleTarget),
        /// 폭발 반경은 떨어진 곳에서 맞는 판정의 여유(1m)로만 쓴다. 넉백은 0. 피해 30, 1.5초 간격, 장전 없음, 사거리 25m.
        /// </summary>
        private static void BuildTreeMan(Material material)
        {
            var unit = WriteUnit("TreeManUnit", 7000, 3f);
            var attack = WriteAsset<AttackDefinitionAsset>(EnemyDataFolder + "/TreeManAttack.asset",
                data => SetAttack(data, 30, 1.5f, 25f, 0, 0f));
            var prefab = BuildPrefab(EnemyPrefabFolder + "/TreeMan.prefab", unit, TreeManHeight,
                root =>
                {
                    AddCapsuleVisual(root, material, TreeManHeight);
                    AddBulbGrab(root, material);
                    root.AddComponent<TreeManSkillDriver>();
                });
            var bulb = BuildBulbPrefab(material);
            WriteType(TreeManTypePath, "tree-man", "트리 맨", unit, prefab, attack, 14f, false, bulb,
                16f, 22f, 15, skills: BuildTreeManSkills());
        }

        /// <summary>트리 맨의 기술(#355). 그랩은 14초, 별 장식은 40초마다. 별은 체력 900(싱글 450은 스포너가 줄인다).</summary>
        private static TreeManSkillsAsset BuildTreeManSkills()
        {
            var star = BuildStar();
            return WriteAsset<TreeManSkillsAsset>(EnemyDataFolder + "/TreeManSkills.asset", data =>
            {
                data.FindProperty("firstSkillDelay").floatValue = 5f;
                data.FindProperty("skillCooldown").floatValue = 14f;
                data.FindProperty("ultimateCooldown").floatValue = 40f;
                data.FindProperty("aimTime").floatValue = 0.8f;
                data.FindProperty("range").floatValue = 20f;
                data.FindProperty("speed").floatValue = 25f;
                data.FindProperty("damage").intValue = 30;
                data.FindProperty("pullStopDistance").floatValue = 2f;
                data.FindProperty("star").objectReferenceValue = star;
                data.FindProperty("starDuration").floatValue = 10f;
                data.FindProperty("disguiseDuration").floatValue = 10f;
            });
        }

        private static void AddBulbGrab(GameObject root, Material bulbMaterial)
        {
            root.AddComponent<BulbGrab>();
            var bulb = PlacePrimitive(PrimitiveType.Sphere, "Grab Bulb", Vector3.zero, Vector3.one * 0.7f, bulbMaterial);
            Object.DestroyImmediate(bulb.GetComponent<Collider>());
            bulb.transform.SetParent(root.transform, false);
            bulb.AddComponent<DisguiseExempt>();
            bulb.SetActive(false);
            var view = new SerializedObject(root.AddComponent<BulbGrabView>());
            view.FindProperty("aimLine").objectReferenceValue = AddLine(root, "Grab Aim", 0.06f, "FB_Red");
            view.FindProperty("cord").objectReferenceValue = AddLine(root, "Grab Cord", 0.12f, "FB_Green");
            view.FindProperty("bulb").objectReferenceValue = bulb.transform;
            view.ApplyModifiedPropertiesWithoutUndo();
        }

        private static LineRenderer AddLine(GameObject root, string name, float width, string materialName)
        {
            var part = new GameObject(name);
            part.transform.SetParent(root.transform, false);
            part.AddComponent<DisguiseExempt>();
            var line = part.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.widthMultiplier = width;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.sharedMaterial = LoadRequired<Material>($"{FeedbackPrefabFolder}/Materials/{materialName}.mat");
            part.SetActive(false);
            return line;
        }

        // 별: 보스 머리 위에서 총에 맞는 유닛. 움직임과 두뇌가 없고 구 콜라이더만 있다. 모두를 별로 보일 때 씌우는 모양도 같은 메시다.
        private static EnemyTypeAsset BuildStar()
        {
            var unit = WriteUnit("TreeStarUnit", 900, 1f);
            var mesh = BuildStarMesh();
            var shape = BuildStarShape("StarDisguise", mesh, 1.1f);
            GameObject disguise;
            try
            {
                disguise = SavePrefab(shape, EnemyPrefabFolder + "/StarDisguise.prefab");
            }
            finally
            {
                Object.DestroyImmediate(shape);
            }

            var root = new GameObject("TreeStar");
            try
            {
                root.AddComponent<SphereCollider>().radius = StarRadius;
                root.AddComponent<UnitLink>();
                AddFeedback(root, StarRadius);
                BuildStarShape("Visual", mesh, StarRadius * 1.25f).transform.SetParent(root.transform, false);
                var star = new SerializedObject(root.AddComponent<StarOrnament>());
                star.FindProperty("disguisePrefab").objectReferenceValue = disguise;
                star.FindProperty("radius").floatValue = StarRadius;
                star.ApplyModifiedPropertiesWithoutUndo();
                var prefab = SavePrefab(root, EnemyPrefabFolder + "/TreeStar.prefab");
                return WriteAsset<EnemyTypeAsset>(EnemyDataFolder + "/TreeStarType.asset", data =>
                {
                    data.FindProperty("id").stringValue = "tree-star";
                    data.FindProperty("displayName").stringValue = "별 장식";
                    data.FindProperty("unit").objectReferenceValue = unit;
                    data.FindProperty("prefab").objectReferenceValue = prefab;
                    data.FindProperty("corpseLingerTime").floatValue = 0f;
                });
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildStarShape(string name, Mesh mesh, float radius)
        {
            var shape = new GameObject(name);
            shape.transform.localScale = Vector3.one * radius;
            shape.AddComponent<MeshFilter>().sharedMesh = mesh;
            shape.AddComponent<MeshRenderer>().sharedMaterial =
                LoadRequired<Material>(FeedbackPrefabFolder + "/Materials/FB_Yellow.mat");
            shape.AddComponent<FeedbackSpin>();
            return shape;
        }

        // 반지름 1의 오각별. 앞뒤 가운데가 볼록하고, 면마다 꼭짓점을 따로 두어 각이 져 보인다.
        private static Mesh BuildStarMesh()
        {
            const string path = EnemyPrefabFolder + "/TreeStar.mesh";
            var vertices = new Vector3[60];
            var triangles = new int[60];
            for (var index = 0; index < 10; index++)
            {
                var from = StarCorner(index);
                var to = StarCorner(index + 1);
                for (var side = 0; side < 2; side++)
                {
                    var start = index * 6 + side * 3;
                    vertices[start] = new Vector3(0f, 0f, side == 0 ? -0.35f : 0.35f);
                    vertices[start + 1] = side == 0 ? from : to;
                    vertices[start + 2] = side == 0 ? to : from;
                }
            }

            for (var index = 0; index < triangles.Length; index++)
            {
                triangles[index] = index;
            }

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            var isNew = mesh == null;
            mesh = isNew ? new Mesh() : mesh;
            mesh.Clear();
            mesh.name = "TreeStar";
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (isNew)
            {
                AssetDatabase.CreateAsset(mesh, path);
            }

            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private static Vector3 StarCorner(int index)
        {
            var angle = index * Mathf.PI / 5f;
            var distance = index % 2 == 0 ? 1f : 0.45f;
            return new Vector3(Mathf.Sin(angle) * distance, Mathf.Cos(angle) * distance, 0f);
        }

        /// <summary>
        /// 가짜 산타(최종): 키다리처럼 18m까지 다가오고 매우 느리다(초당 2m). 전구가 감긴 돌격 소총(즉시 명중).
        /// 한 발 10, 초당 5발(간격 0.2초), 25발 / 3초, 사거리 40m. 최종전에서 처치하면 바로 승리한다(#296).
        /// </summary>
        private static void BuildFakeSanta(Material material)
        {
            var unit = WriteUnit("FakeSantaUnit", 12000, 2f);
            var attack = WriteAsset<AttackDefinitionAsset>(EnemyDataFolder + "/FakeSantaAttack.asset",
                data => SetAttack(data, 10, 0.2f, 40f, 25, 3f));
            var prefab = BuildPrefab(EnemyPrefabFolder + "/FakeSanta.prefab", unit, FakeSantaHeight,
                root =>
                {
                    AddCapsuleVisual(root, material, FakeSantaHeight);
                    AddSled(root);
                    root.AddComponent<FakeSantaSkillDriver>();
                });
            WriteType(FakeSantaTypePath, "fake-santa", "가짜 산타", unit, prefab, attack, 18f, true, null,
                20f, 28f, 3, winsMatchOnDefeat: true, skills: BuildFakeSantaSkills());
        }

        /// <summary>가짜 산타의 기술(#356). 썰매는 16초, 루돌프 머신건은 45초마다. 터렛 체력 500(싱글 250은 스포너가 줄인다).</summary>
        private static FakeSantaSkillsAsset BuildFakeSantaSkills()
        {
            var turret = BuildTurret();
            return WriteAsset<FakeSantaSkillsAsset>(EnemyDataFolder + "/FakeSantaSkills.asset", data =>
            {
                data.FindProperty("firstSkillDelay").floatValue = 5f;
                data.FindProperty("skillCooldown").floatValue = 16f;
                data.FindProperty("ultimateCooldown").floatValue = 45f;
                data.FindProperty("warningTime").floatValue = 1f;
                data.FindProperty("distance").floatValue = 24f;
                data.FindProperty("speed").floatValue = 16f;
                data.FindProperty("damage").intValue = 30;
                data.FindProperty("crashDamage").intValue = 70;
                data.FindProperty("crashStun").floatValue = 2f;
                data.FindProperty("turret").objectReferenceValue = turret;
                data.FindProperty("turretDuration").floatValue = 8f;
            });
        }

        // 바닥의 경로(너비는 닿는 판정과 같은 1.6m)와 썰매 모양. 둘 다 꺼 둔다.
        private static void AddSled(GameObject root)
        {
            root.AddComponent<SantaSled>();
            var marker = AddLine(root, "Sled Path", 1.6f, "FB_Red");
            marker.alignment = LineAlignment.TransformZ;
            marker.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var sled = new GameObject("Sled");
            sled.transform.SetParent(root.transform, false);
            AddPart(sled, PrimitiveType.Cube, "Seat", new Vector3(0f, 0.55f, 0f), new Vector3(1.2f, 0.35f, 1.8f), "FB_Red");
            AddPart(sled, PrimitiveType.Cube, "Back", new Vector3(0f, 1f, -0.8f), new Vector3(1.2f, 0.7f, 0.15f), "FB_Red");
            AddPart(sled, PrimitiveType.Cube, "Left Runner", new Vector3(-0.5f, 0.1f, 0.1f), new Vector3(0.1f, 0.12f, 2.2f), "FB_Yellow");
            AddPart(sled, PrimitiveType.Cube, "Right Runner", new Vector3(0.5f, 0.1f, 0.1f), new Vector3(0.1f, 0.12f, 2.2f), "FB_Yellow");
            sled.AddComponent<DisguiseExempt>();
            sled.SetActive(false);
            var view = new SerializedObject(root.AddComponent<SantaSledView>());
            view.FindProperty("marker").objectReferenceValue = marker;
            view.FindProperty("sled").objectReferenceValue = sled.transform;
            view.ApplyModifiedPropertiesWithoutUndo();
        }

        // 루돌프 터렛: 움직이지 않는(최고 속도 0) 즉시 명중 원거리 적. 거점을 보지 않으므로 보이는 플레이어만 쏜다.
        private static EnemyTypeAsset BuildTurret()
        {
            const float radius = 0.6f;
            const float height = 1.6f;
            var unit = WriteUnit("RudolphTurretUnit", 500, 0f);
            var attack = WriteAsset<AttackDefinitionAsset>(EnemyDataFolder + "/RudolphTurretAttack.asset",
                data => SetAttack(data, 6, 0.125f, 30f, 0, 0f));
            var prefab = BuildPrefab(EnemyPrefabFolder + "/RudolphTurret.prefab", unit, height, root =>
            {
                root.AddComponent<UnitLifetime>();
                var visual = new GameObject("Visual");
                visual.transform.SetParent(root.transform, false);
                AddPart(visual, PrimitiveType.Cylinder, "Stand", new Vector3(0f, 0.4f, 0f), new Vector3(1f, 0.4f, 1f), "FB_White");
                AddPart(visual, PrimitiveType.Cube, "Head", new Vector3(0f, 1.15f, 0f), new Vector3(0.7f, 0.6f, 0.8f), "FB_Yellow");
                AddPart(visual, PrimitiveType.Sphere, "Nose", new Vector3(0f, 1.15f, 0.5f), Vector3.one * 0.3f, "FB_Red");
                AddPart(visual, PrimitiveType.Cube, "Left Antler", new Vector3(-0.3f, 1.65f, 0f), new Vector3(0.1f, 0.5f, 0.1f), "FB_White");
                AddPart(visual, PrimitiveType.Cube, "Right Antler", new Vector3(0.3f, 1.65f, 0f), new Vector3(0.1f, 0.5f, 0.1f), "FB_White");
            }, radius);
            return WriteAsset<EnemyTypeAsset>(EnemyDataFolder + "/RudolphTurretType.asset", data =>
            {
                data.FindProperty("id").stringValue = "rudolph-turret";
                data.FindProperty("displayName").stringValue = "루돌프 머신건";
                data.FindProperty("unit").objectReferenceValue = unit;
                data.FindProperty("prefab").objectReferenceValue = prefab;
                data.FindProperty("attack").objectReferenceValue = attack;
                data.FindProperty("corpseLingerTime").floatValue = 0f;
                data.FindProperty("preferredDistance").floatValue = 30f;
                data.FindProperty("distanceTolerance").floatValue = 0f;
                data.FindProperty("stopsToAttack").boolValue = false;
                data.FindProperty("hitscan").boolValue = true;
                data.FindProperty("gateFocus").boolValue = false;
            });
        }

        // 보스 공통: 쓰러진 몸이 남고(스포너가 남는 시간 뒤 제거), 점프하지 않고, 기절과 밀림에 면역.
        private static UnitDefinitionAsset WriteUnit(string name, int maxHealth, float maxSpeed)
        {
            return WriteAsset<UnitDefinitionAsset>($"{EnemyDataFolder}/{name}.asset", data =>
            {
                data.FindProperty("maxHealth").intValue = maxHealth;
                data.FindProperty("removeOnDowned").boolValue = false;
                data.FindProperty("maxSpeed").floatValue = maxSpeed;
                data.FindProperty("jumpSpeed").floatValue = 0f;
                data.FindProperty("immuneToStun").boolValue = true;
                data.FindProperty("immuneToPush").boolValue = true;
            });
        }

        private static void SetAttack(SerializedObject data, int damage, float fireInterval, float range,
            int magazineSize, float reloadTime)
        {
            data.FindProperty("damage").intValue = damage;
            data.FindProperty("fireInterval").floatValue = fireInterval;
            data.FindProperty("range").floatValue = range;
            data.FindProperty("magazineSize").intValue = magazineSize;
            data.FindProperty("reloadTime").floatValue = reloadTime;
            // 보스의 공격은 플레이어의 머리를 가리지 않는다(몸으로 맞힌다).
            data.FindProperty("headshotMultiplier").floatValue = 1f;
        }

        /// <summary>
        /// 보스 적 종류. 셋 모두 원거리 연결부(RangedHarasserDriver)를 쓰고 멈추는 거리에서 선다. 다가가면서도 쏜다.
        /// bulb가 없으면 즉시 명중(총)이다. 거점을 주 목표로 삼고, chaseStart 안의 보이는 플레이어를 쫓다가
        /// chaseGiveUp보다 멀어지면 거점으로 돌아간다(#353). 쫓는 거리와 거점 피해는 기획(#345)이 정하기 전의 임시 값이다.
        /// 거점 피해는 보스 혼자 약 초당 10(거점 2500을 약 250초)이 되게 잡았다.
        /// </summary>
        private static void WriteType(string path, string id, string displayName, UnitDefinitionAsset unit,
            GameObject prefab, AttackDefinitionAsset attack, float stopDistance, bool hitscan, GameObject bulb,
            float chaseStart, float chaseGiveUp, int gateDamage, bool winsMatchOnDefeat = false,
            BossSkillsAsset skills = null)
        {
            WriteAsset<EnemyTypeAsset>(path, data =>
            {
                data.FindProperty("id").stringValue = id;
                data.FindProperty("displayName").stringValue = displayName;
                data.FindProperty("winsMatchOnDefeat").boolValue = winsMatchOnDefeat;
                data.FindProperty("unit").objectReferenceValue = unit;
                data.FindProperty("prefab").objectReferenceValue = prefab;
                data.FindProperty("attack").objectReferenceValue = attack;
                data.FindProperty("corpseLingerTime").floatValue = 5f;
                data.FindProperty("preferredDistance").floatValue = stopDistance;
                data.FindProperty("distanceTolerance").floatValue = 0f;
                data.FindProperty("stopsToAttack").boolValue = false;
                data.FindProperty("hitscan").boolValue = hitscan;
                data.FindProperty("projectileFlightTime").floatValue = 0.8f;
                data.FindProperty("blastRadius").floatValue = 1f;
                // 전구는 하나만 맞힌다(기획서: 단일 투사체, 범위 피해 없음). 총(즉시 명중)은 투척물이 없어 이 값을 쓰지 않는다.
                data.FindProperty("singleTarget").boolValue = bulb != null;
                data.FindProperty("knockbackDistance").floatValue = 0f;
                data.FindProperty("knockbackDuration").floatValue = 0f;
                data.FindProperty("projectilePrefab").objectReferenceValue = bulb;
                data.FindProperty("gateFocus").boolValue = true;
                data.FindProperty("chaseStartDistance").floatValue = chaseStart;
                data.FindProperty("chaseGiveUpDistance").floatValue = chaseGiveUp;
                data.FindProperty("chaseHiddenGiveUpTime").floatValue = 5f;
                data.FindProperty("gateDamage").intValue = gateDamage;
                data.FindProperty("skills").objectReferenceValue = skills;
            });
        }

        private static Material BuildMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(BossMaterialPath);
            if (material == null)
            {
                var enemy = AssetDatabase.LoadAssetAtPath<Material>(EnemyMaterialPath);
                if (enemy == null)
                {
                    throw new InvalidOperationException($"필요한 에셋을 찾지 못했다. {EnemyMaterialPath}");
                }

                material = new Material(enemy) { name = Path.GetFileNameWithoutExtension(BossMaterialPath) };
                AssetDatabase.CreateAsset(material, BossMaterialPath);
            }

            material.SetColor("_BaseColor", BossColor);
            material.SetColor("_Color", BossColor);
            EditorUtility.SetDirty(material);
            return material;
        }

        // 일반 적 프리팹(EnemyWaveSceneBuilder)과 같은 구성에 원거리 연결부를 붙인다. 머리 판정 치수도 같은 규칙(HeadSphere)이다.
        // addVisual은 보이는 몸(Visual)을 붙인다. 판정에는 영향을 주지 않는다.
        private static GameObject BuildPrefab(string path, UnitDefinitionAsset unit, float height,
            Action<GameObject> addVisual, float radius = BossRadius)
        {
            var root = new GameObject(Path.GetFileNameWithoutExtension(path));
            try
            {
                var bodyCenter = new Vector3(0f, height * 0.5f, 0f);
                var controller = root.AddComponent<CharacterController>();
                controller.center = bodyCenter;
                controller.height = height;
                controller.radius = radius;
                var motor = new SerializedObject(root.AddComponent<UnitMotorDriver>());
                motor.FindProperty("definition").objectReferenceValue = unit;
                motor.ApplyModifiedPropertiesWithoutUndo();
                root.AddComponent<UnitLink>();
                AddFeedback(root, height);
                root.AddComponent<EnemyNavigator>();
                root.AddComponent<EnemyBody>();
                root.AddComponent<BlockAvoidance>();
                root.AddComponent<RangedHarasserDriver>();

                EnemyWaveSceneBuilder.HeadSphere(radius, height, out var headHeight, out var headRadius);
                var head = new GameObject("Head");
                head.transform.SetParent(root.transform, false);
                head.transform.localPosition = new Vector3(0f, headHeight, 0f);
                head.AddComponent<HeadHitbox>().Radius = headRadius;

                addVisual(root);
                EnemyWaveSceneBuilder.AddAttackFeedback(root);
                return SavePrefab(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void AddCapsuleVisual(GameObject root, Material material, float height)
        {
            var visual = PlacePrimitive(PrimitiveType.Capsule, "Visual", new Vector3(0f, height * 0.5f, 0f),
                new Vector3(BossRadius * 2f, height * 0.5f, BossRadius * 2f), material);
            visual.transform.SetParent(root.transform, false);
        }

        // 모델은 발이 원점이고 앞(+Z)을 본다. 애니메이션은 아직 없어 T자 자세다.
        private static void AddToySoldierVisual(GameObject root)
        {
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(LoadRequired<GameObject>(ToySoldierModelPath));
            visual.name = "Visual";
            visual.transform.SetParent(root.transform, false);
            visual.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial =
                LoadRequired<Material>(ToySoldierMaterialPath);
        }

        private static T LoadRequired<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            return asset != null ? asset : throw new InvalidOperationException($"필요한 에셋을 찾지 못했다. {path}");
        }

        private static void AddFeedback(GameObject root, float bodyHeight)
        {
            var offset = new Vector3(0f, bodyHeight + FeedbackHeadClearance, 0f);
            var feedback = new SerializedObject(root.AddComponent<UnitFeedback>());
            feedback.FindProperty("offset").vector3Value = offset;
            feedback.FindProperty("damagedPrefab").objectReferenceValue = LoadFeedbackPrefab("FB_Enemy_Damaged");
            feedback.FindProperty("downedPrefab").objectReferenceValue = LoadFeedbackPrefab("FB_Enemy_Downed");
            feedback.FindProperty("revivedPrefab").objectReferenceValue = LoadFeedbackPrefab("FB_Enemy_Revived");
            feedback.FindProperty("invinciblePrefab").objectReferenceValue = LoadFeedbackPrefab("FB_Enemy_Invincible");
            feedback.ApplyModifiedPropertiesWithoutUndo();

            // 머리 위 체력바는 보스용 변형(눈금 1000마다). 일반 적 체력바(25마다)는 보스 체력에서 눈금이 바 전체를 덮는다.
            var overhead = new SerializedObject(root.AddComponent<UnitOverheadFeedback>());
            overhead.FindProperty("offset").vector3Value = offset;
            overhead.FindProperty("alivePrefab").objectReferenceValue = LoadFeedbackPrefab("FB_Unit_HealthBar_Boss");
            overhead.FindProperty("stunnedPrefab").objectReferenceValue = LoadFeedbackPrefab("FB_Unit_Stunned");
            overhead.FindProperty("heldPrefab").objectReferenceValue = LoadFeedbackPrefab("FB_Unit_Held");
            overhead.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject BuildBulbPrefab(Material material)
        {
            const string path = EnemyPrefabFolder + "/TreeManBulb.prefab";
            var root = PlacePrimitive(PrimitiveType.Sphere, Path.GetFileNameWithoutExtension(path), Vector3.zero,
                Vector3.one * TreeManBulbDiameter, material);
            try
            {
                // 전구는 하나만 맞히므로 폭발 범위 대신 맞은 자국만 보인다.
                EnemyWaveSceneBuilder.SetBlastPrefab(root.AddComponent<EnemyProjectile>(), "FB_Impact");
                return SavePrefab(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject LoadFeedbackPrefab(string name)
        {
            var path = $"{FeedbackPrefabFolder}/{name}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            return prefab != null ? prefab : throw new InvalidOperationException($"표시 프리팹이 없다. {path}");
        }

        // 콜라이더 없는 보이는 모양. 기본 캡슐은 반지름 0.5, 높이 2다.
        private static GameObject PlacePrimitive(PrimitiveType type, string name, Vector3 position, Vector3 scale,
            Material material)
        {
            var primitive = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(primitive.GetComponent<Collider>());
            primitive.name = name;
            primitive.transform.localPosition = position;
            primitive.transform.localScale = scale;
            primitive.GetComponent<Renderer>().sharedMaterial = material;
            return primitive;
        }

        private static GameObject SavePrefab(GameObject root, string path)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            return prefab != null ? prefab : throw new InvalidOperationException($"프리팹을 저장하지 못했다. {path}");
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
