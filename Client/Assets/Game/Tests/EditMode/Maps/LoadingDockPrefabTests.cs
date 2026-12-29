using System.Collections.Generic;
using System.Linq;
using Game.MatchFlow;
using Game.MatchScene;
using Game.Maps.Editor;
using Game.Runtime;
using NUnit.Framework;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace Game.Maps.Tests
{
    /// <summary>
    /// 하역장 맵 프리팹(#54, 빌더 산출물): 거점·입구·부활 지점·NavMesh 설정이 있고,
    /// NavMesh를 구우면 세 입구에서 거점까지, 부활 지점에서 각 입구까지, 1.5F를 지나는 길이 이어진다.
    /// 배불뚝이 폭으로 지나갈 수 있는지는 LoadingDockLayoutTests.Blockers_LeaveNoGapOnlyNavMeshCanPass가 본다.
    /// </summary>
    public class LoadingDockPrefabTests
    {
        // 열려 있는 씬의 NavMesh와 섞이지 않을 만큼 먼 곳에 놓고 굽는다.
        private static readonly Vector3 TestOffset = new Vector3(5000f, 0f, 5000f);

        // 기획서 경로 길이는 프로토타입에서 잰 임시 값이라 크게 벗어나지 않는지만 본다.
        private const float RouteLengthTolerance = 0.35f;

        // 적의 목적지는 거점 콜라이더의 ClosestPoint이고, EnemyNavigator가 이 반경 안의 NavMesh로 붙인다(기본값).
        private const float NavigatorSampleDistance = 2f;

        // 거점 양 끝을 볼 때 끝에서 이만큼 안쪽.
        private const float GateEndInset = 0.3f;

        // 거점 앞에서 ClosestPoint를 구할 기준점: 문 앞면에서 이만큼 앞.
        private const float GateFrontDistance = 2f;

        // 구간 길이가 직선 거리의 이 배수를 넘으면 다른 길(가운데 계단)로 돌아간 것으로 본다.
        private const float DetourRatio = 1.5f;

        // 1.5F 구간을 잴 때 계단 끝에서 이만큼 바깥의 층 위 점.
        private const float StairEdgeOffset = 0.7f;

        // 배불뚝이 몸(Potbelly.prefab의 CharacterController)과 스폰 검사.
        private const float PotbellyRadius = 0.65f;
        private const float PotbellyHeight = 1.6f;
        private const float FloorClearance = 0.05f;
        private const float SpawnNavMeshDistance = 0.3f;
        private const int SpawnSamples = 16;

        // 가장자리에서 떨어질 때 몸 가운데가 가장자리 밖으로 나가는 거리. 배불뚝이 몸이 턱에 걸리지 않는 만큼.
        private const float EdgeFallDistance = 0.8f;

        private const float SampleRadius = 1.5f;
        private const float PositionTolerance = 1e-3f;
        private const float HeightTolerance = 0.01f;
        private const float ModelTolerance = 0.03f;

        /// <summary>
        /// 기획서 표의 입구별 거점까지 경로 길이(m, 프로토타입에서 잰 임시 값). 순서는 배치 파일의 입구와 같다.
        /// 맵 배치가 아니라 기획서의 참고값이라 배치 파일이 아닌 여기 둔다.
        /// </summary>
        private static readonly float[] PlannedRouteLengths = { 58.6f, 56.6f, 66.9f };

        private MapLayout layout;
        private GameObject prefab;
        private GameObject instance;
        private NavMeshSurface surface;

        [OneTimeSetUp]
        public void BakeNavMesh()
        {
            layout = LoadingDockLayoutFile.Load();
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(LoadingDockBuilder.MapPrefabPath);
            Assert.That(prefab, Is.Not.Null, $"{LoadingDockBuilder.MapPrefabPath}가 없다. Game/Dev/Build Loading Dock Scene을 먼저 돌린다.");

            instance = Object.Instantiate(prefab, TestOffset, Quaternion.identity);

            // 숨김 표시(HideAndDontSave)는 붙이지 않는다. 붙이면 오브젝트가 씬에 속하지 않게 되어
            // NavMeshSurface가 굽지 못한다("Stage cannot be deduced from invalid scene").
            // 인스턴스는 OneTimeTearDown에서 지운다.

            Physics.SyncTransforms();
            surface = instance.GetComponent<NavMeshSurface>();
            surface.BuildNavMesh();

            // EditMode에서 OnEnable 순서에 따라 BuildNavMesh가 데이터를 올리지 않았을 수 있다. 이미 올렸으면 아무 일도 하지 않는다.
            surface.AddData();
        }

        [OneTimeTearDown]
        public void RemoveNavMesh()
        {
            if (surface != null)
            {
                var data = surface.navMeshData;
                surface.RemoveData();
                surface.navMeshData = null;
                if (data != null)
                {
                    Object.DestroyImmediate(data);
                }
            }

            if (instance != null)
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void Prefab_HasGateEntrancesRevivePointAndNavMeshSetup()
        {
            var gate = prefab.GetComponentsInChildren<GateLink>(true);
            Assert.That(gate, Has.Length.EqualTo(1));
            var gateCollider = gate[0].GetComponent<BoxCollider>();
            Assert.That(gateCollider, Is.Not.Null);

            // 문은 로컬 x축이 길이 방향이다(앞면이 +X를 보게 돌렸다).
            Assert.That(gateCollider.size.x * gateCollider.transform.lossyScale.x,
                Is.EqualTo(layout.Gate.SizeY).Within(0.01f), "거점 콜라이더 길이 10.5m");

            var prefabSurface = prefab.GetComponent<NavMeshSurface>();
            Assert.That(prefabSurface, Is.Not.Null);
            Assert.That(prefabSurface.collectObjects, Is.EqualTo(CollectObjects.Children));
            Assert.That(prefabSurface.useGeometry, Is.EqualTo(NavMeshCollectGeometry.PhysicsColliders));
            Assert.That(prefab.GetComponent<LevelNavMeshBaker>().Surface, Is.SameAs(prefabSurface));

            Assert.That(prefab.transform.Find("RevivePoint"), Is.Not.Null);
            foreach (var entrance in layout.Entrances)
            {
                Assert.That(prefab.transform.Find($"Entrances/Entrance {entrance.Number}"), Is.Not.Null,
                    $"입구 {entrance.Number}");
            }
        }

        /// <summary>
        /// 다시 빌드할 때 프리팹 안의 오브젝트는 이름으로 짝지어진다. 경로가 겹치거나 같은 이름이 여럿이면 짝이 뒤바뀔 수 있다.
        /// 상자 프리팹 인스턴스 안쪽은 그 프리팹이 짝을 정하므로 이름 검사에서 뺀다.
        /// </summary>
        [Test]
        public void Prefab_ObjectPathsAndNamesAreUnique()
        {
            var transforms = prefab.GetComponentsInChildren<Transform>(true);
            var paths = transforms.Select(t => AnimationUtility.CalculateTransformPath(t, prefab.transform)).ToArray();
            Assert.That(paths.GroupBy(path => path).Where(group => group.Count() > 1).Select(group => group.Key), Is.Empty);

            var crateRoots = prefab.GetComponentsInChildren<DestructibleLink>(true).Select(link => link.transform).ToArray();
            var ownNames = transforms
                .Where(t => !crateRoots.Any(crate => t != crate && t.IsChildOf(crate)))
                .Select(t => t.name);
            Assert.That(ownNames.GroupBy(name => name).Where(group => group.Count() > 1).Select(group => group.Key), Is.Empty);
        }

        [Test]
        public void EntrancesAndRevivePoint_MatchLayout()
        {
            foreach (var entrance in layout.Entrances)
            {
                var point = prefab.transform.Find($"Entrances/Entrance {entrance.Number}");
                var expected = layout.ToUnity(layout.EntranceSpawnX, entrance.CenterY, entrance.Floor);
                Assert.That(Vector3.Distance(point.position, expected), Is.LessThan(PositionTolerance), $"입구 {entrance.Number}");
            }

            var revive = prefab.transform.Find("RevivePoint").position;
            var expectedRevive = layout.ToUnity(layout.RespawnX, layout.RespawnY,
                layout.Floor2);
            Assert.That(Vector3.Distance(revive, expectedRevive), Is.LessThan(PositionTolerance));
        }

        [Test]
        public void Prefab_HasOneDestructibleCrate_PerBoxInTheFile()
        {
            var crates = prefab.GetComponentsInChildren<DestructibleLink>(true);
            var expected = layout.Props.Count(prop =>
                prop.Kind == PropKind.WoodenCrate || prop.Kind == PropKind.GiftCrate);

            Assert.That(crates, Has.Length.EqualTo(expected));
        }

        [Test]
        public void Icicles_CanBeHitOnlyWhenReady_AndPointAtTheFloorBelow()
        {
            var icicles = instance.transform.Find("Icicles");
            Assert.That(icicles.GetComponent<IcicleField>(), Is.Not.Null);
            var links = icicles.GetComponentsInChildren<IcicleLink>(true);
            Assert.That(links, Has.Length.EqualTo(layout.IcicleMarks.Count));
            var colliders = icicles.GetComponentsInChildren<Collider>(true);
            Assert.That(colliders, Has.Length.EqualTo(links.Length));
            Assert.That(colliders.Any(item => item.enabled), Is.False);
            for (var i = 0; i < links.Length; i++)
            {
                var area = layout.IcicleMarks[i];
                var ground = icicles.InverseTransformPoint(links[i].GroundPoint);
                Assert.That(Vector3.Distance(ground,
                    layout.ToUnity(area.CenterX, area.CenterY, layout.FloorAt(area.CenterX, area.CenterY))), Is.LessThan(0.01f));
                Assert.That(links[i].GetComponent<IcicleView>(), Is.Not.Null);

                // 낙하 표시가 벨트에 가려지지 않는다(3, 4번은 컨베이어 B 위에 걸친다).
                var warning = links[i].transform.Find(links[i].name + " Warning").position;
                foreach (var belt in instance.transform.Find("Conveyors").GetComponentsInChildren<Collider>())
                {
                    var bounds = belt.bounds;
                    Assert.That(bounds.size.y, Is.GreaterThan(0f));
                    if (warning.x > bounds.min.x && warning.x < bounds.max.x && warning.z > bounds.min.z && warning.z < bounds.max.z
                        && Mathf.Abs(warning.y - bounds.max.y) < 1f)
                    {
                        Assert.That(warning.y, Is.GreaterThan(bounds.max.y));
                    }
                }

                Assert.That(links[i].Settings, Is.Not.Null);
            }
        }

        [Test]
        public void ConveyorPanels_StandBesideTheirBelts_AndPushTowardTheEntrances()
        {
            var conveyors = instance.transform.Find("Conveyors");
            Assert.That(conveyors.GetComponent<ConveyorField>(), Is.Not.Null);
            var links = conveyors.GetComponentsInChildren<ConveyorLink>(true);
            var belts = layout.Props.Where(prop => prop.Kind == PropKind.Conveyor).ToArray();
            Assert.That(links.Select(link => link.Belt.name), Is.EquivalentTo(belts.Select(belt => belt.Name)));
            foreach (var link in links)
            {
                Assert.That(Vector3.Distance(conveyors.InverseTransformDirection(link.Direction), Vector3.right), Is.LessThan(0.01f));
                Assert.That(link.IsOnBelt(link.transform.position + Vector3.up * 0.15f), Is.False);
                Assert.That(link.IsOnBelt(link.Belt.position + Vector3.up * 0.1f), Is.True);
                Assert.That(link.GetComponent<ConveyorView>(), Is.Not.Null);

                // 벨트 밖에 서고, 다른 물체와 겹치지 않는다.
                var box = link.GetComponent<BoxCollider>();
                var bounds = box.bounds;
                Assert.That(bounds.size.y, Is.GreaterThan(1f));
                foreach (var other in instance.GetComponentsInChildren<Collider>())
                {
                    if (other != box && other.enabled && other.bounds.max.y > bounds.min.y + 0.2f)
                    {
                        Assert.That(other.bounds.Intersects(bounds), Is.False, other.name);
                    }
                }
            }
        }

        [Test]
        public void TreeModel_HasNoCollider()
        {
            var tree = prefab.transform.Find("Tree");
            var colliders = tree.GetComponentsInChildren<Collider>(true);
            Assert.That(colliders, Has.Length.EqualTo(1));
            Assert.That(colliders[0].name, Is.EqualTo("Tree Trunk"));
        }

        /// <summary>
        /// 모델(#314)이 콜라이더와 같은 자리를 채운다. 선물 상자의 리본, 보에 달린 갈고리처럼 위아래로 나온 것은 빼고
        /// 가로세로와, 상자류는 바닥을 본다.
        /// </summary>
        [TestCase("IcePillars")]
        [TestCase("Rails")]
        public void PropModels_FillTheirColliders(string group)
        {
            CheckModels(instance, group);
        }

        /// <summary>지금 맵에는 상자가 없으므로(#361) 상자의 모델은 테스트용 배치로 만든 맵에서 본다.</summary>
        [TestCase("Crates")]
        [TestCase("GiftBoxes")]
        public void CrateModels_FillTheirColliders(string group)
        {
            var map = LoadingDockBuilder.CreateMapObject(MapTestLayout.Load(),
                new LoadingDockBuilder.MapMaterials((name, color) => null), LoadingDockBuilder.MapModels.Load(), null, null);
            try
            {
                CheckModels(map, group);
            }
            finally
            {
                Object.DestroyImmediate(map);
            }
        }

        private static void CheckModels(GameObject map, string group)
        {
            Physics.SyncTransforms();
            var checkedCount = 0;
            foreach (var collider in map.transform.Find(group).GetComponentsInChildren<Collider>(true))
            {
                // 임시 모양이 모델과 함께 남아 있지 않게 하나뿐인지도 본다.
                var renderer = collider.GetComponentsInChildren<Renderer>(true).Single();
                Assert.That(renderer.GetComponent<MeshFilter>().sharedMesh.name, Is.Not.EqualTo("Cube").And.Not.EqualTo("Cylinder"),
                    collider.name);
                Assert.That(renderer.sharedMaterial.GetTexture("_BaseMap"), Is.Not.Null, collider.name);
                var model = renderer.bounds;
                var body = collider.bounds;
                Assert.That(model.min.x, Is.EqualTo(body.min.x).Within(ModelTolerance), collider.name);
                Assert.That(model.max.x, Is.EqualTo(body.max.x).Within(ModelTolerance), collider.name);
                Assert.That(model.min.z, Is.EqualTo(body.min.z).Within(ModelTolerance), collider.name);
                Assert.That(model.max.z, Is.EqualTo(body.max.z).Within(ModelTolerance), collider.name);
                Assert.That(model.max.y, Is.GreaterThan(body.max.y - ModelTolerance), collider.name);
                if (group != "Rails")
                {
                    Assert.That(model.min.y, Is.EqualTo(body.min.y).Within(ModelTolerance), collider.name);
                }

                checkedCount++;
            }

            Assert.That(checkedCount, Is.GreaterThan(0));
        }

        [Test]
        public void TreeAndCranePlatforms_AreModelsAtTheChosenSize()
        {
            var tree = instance.transform.Find("Tree/Tree Model").GetComponent<Renderer>().bounds;
            Assert.That(tree.size.x, Is.EqualTo(3.8f).Within(0.05f));
            Assert.That(tree.size.y, Is.EqualTo(5.7f).Within(0.05f));
            Assert.That(tree.min.y, Is.EqualTo(layout.Floor2).Within(ModelTolerance));

            for (var i = 0; i < layout.GantryBeams.Count; i++)
            {
                var platform = instance.transform.Find($"Rails/Crane Platform {i}");
                Assert.That(platform.GetComponentsInChildren<Collider>(true), Is.Empty);
                var bounds = platform.GetComponent<Renderer>().bounds;
                Assert.That(bounds.size.x, Is.EqualTo(4f).Within(0.05f));
                Assert.That(bounds.max.y, Is.EqualTo(layout.GantryTop - layout.GantryBeamThickness).Within(ModelTolerance));
            }
        }

        [Test]
        public void IcePillarColliders_AreConvex()
        {
            var colliders = prefab.transform.Find("IcePillars").GetComponentsInChildren<Collider>(true);

            Assert.That(colliders, Has.Length.EqualTo(layout.Props.Count(prop => prop.Kind == PropKind.IcePillar)));
            foreach (var collider in colliders)
            {
                Assert.That(collider, Is.InstanceOf<MeshCollider>(), collider.name);
                Assert.That(((MeshCollider)collider).convex, Is.True, collider.name);
            }
        }

        [Test]
        public void RampColliders_AreWithinSlopeLimit_AndMeetFloorsAtBothEnds()
        {
            foreach (var ramp in layout.Ramps)
            {
                var colliders = prefab.GetComponentsInChildren<BoxCollider>(true)
                    .Where(collider => collider.name == $"{ramp.Name} Ramp Collider").ToArray();
                Assert.That(colliders, Has.Length.EqualTo(1), ramp.Name);
                var ramped = colliders[0].transform;
                Assert.That(Vector3.Angle(ramped.up, Vector3.up),
                    Is.LessThanOrEqualTo(MapLayoutValidator.MaxRampAngle + 0.01f), ramp.Name);

                // 윗면의 높은 쪽·낮은 쪽 가장자리 가운데가 위·아래 층 가장자리와 맞는다.
                var area = ramp.Area;
                Vector3 high, low, expectedHigh, expectedLow;
                if (ramp.DescendsAlongX)
                {
                    high = ramped.TransformPoint(new Vector3(-0.5f, 0.5f, 0f));
                    low = ramped.TransformPoint(new Vector3(0.5f, 0.5f, 0f));
                    expectedHigh = layout.ToUnity(area.MinX, area.CenterY, ramp.High);
                    expectedLow = layout.ToUnity(area.MaxX, area.CenterY, ramp.Low);
                }
                else
                {
                    high = ramped.TransformPoint(new Vector3(0f, 0.5f, 0.5f));
                    low = ramped.TransformPoint(new Vector3(0f, 0.5f, -0.5f));
                    expectedHigh = layout.ToUnity(area.CenterX, area.MinY, ramp.High);
                    expectedLow = layout.ToUnity(area.CenterX, area.MaxY, ramp.Low);
                }

                Assert.That(Vector3.Distance(high, expectedHigh), Is.LessThan(HeightTolerance), $"{ramp.Name} 위쪽 끝 {high}");
                Assert.That(Vector3.Distance(low, expectedLow), Is.LessThan(HeightTolerance), $"{ramp.Name} 아래쪽 끝 {low}");
            }
        }

        [Test]
        public void Prefab_DoesNotDependOnSceneAssets()
        {
            var dependencies = AssetDatabase.GetDependencies(LoadingDockBuilder.MapPrefabPath, true);

            Assert.That(dependencies.Where(path => path.StartsWith("Assets/Game/Scenes/")), Is.Empty);
        }

        /// <summary>
        /// 스폰 흩기 원(WaveSpawner: 입구 위치 + (cos, 0, sin) × spawnSpread) 둘레에서 배불뚝이 몸이 바닥 말고 아무것과도
        /// 겹치지 않고(컨베이어 판, 벽, 입구 옆 벽), 발밑이 NavMesh 위다.
        /// </summary>
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void SpawnCircle_FitsPotbellyOnNavMesh(int index)
        {
            var entrance = layout.Entrances[index];
            var center = InstancePoint($"Entrances/Entrance {entrance.Number}");
            for (var i = 0; i < SpawnSamples; i++)
            {
                var angle = i * Mathf.PI * 2f / SpawnSamples;
                var point = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * layout.EntranceSpawnSpread;
                var bottom = point + Vector3.up * (PotbellyRadius + FloorClearance);
                var top = point + Vector3.up * (PotbellyHeight - PotbellyRadius + FloorClearance);
                Assert.That(Physics.CheckCapsule(bottom, top, PotbellyRadius, Physics.AllLayers, QueryTriggerInteraction.Ignore),
                    Is.False, $"입구 {entrance.Number} 흩기 점 {i} {point}");
                Assert.That(NavMesh.SamplePosition(point, out _, SpawnNavMeshDistance, NavMesh.AllAreas), Is.True,
                    $"입구 {entrance.Number} 흩기 점 {i} {point}");
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        public void Route_FromEntrance1And2ToGate_IsCompleteAndNearPlannedLength(int index)
        {
            var length = RouteToGateMiddle(index);
            var planned = PlannedRouteLengths[index];
            Assert.That(length, Is.InRange(planned * (1f - RouteLengthTolerance), planned * (1f + RouteLengthTolerance)));
        }

        /// <summary>
        /// 기획서의 입구 3 경로는 1.5F를 지나 66.9m지만, 최단 경로는 가운데 계단으로 2F에 오른다(약 58m, 알려진 차이).
        /// 1.5F 길이 이어져 있는지는 Stairs_Through1_5F_AreConnectedWithoutDetour가 따로 본다.
        /// </summary>
        [Test]
        public void Route_FromEntrance3ToGate_IsComplete_ShortestUsesCenterStairsNotPlanned1_5F()
        {
            var length = RouteToGateMiddle(2);
            var planned = PlannedRouteLengths[2];
            Assert.That(length, Is.InRange(planned * (1f - RouteLengthTolerance), planned * (1f + RouteLengthTolerance)));
        }

        /// <summary>
        /// 편집 창과 검사기가 배치 데이터로 어림한 길(#362, MapWalkGrid)이 구운 NavMesh의 길과 같다: 입구마다 구간의 끝에서 끝까지
        /// 이어지고 길이가 비슷하다. 경로 점은 NavMesh 위에 있어 적이 닿을 수 있다.
        /// </summary>
        [Test]
        public void PlannedRoutes_MatchTheNavMesh([Values(0, 1, 2)] int index)
        {
            var route = layout.Routes[index];
            Assert.That(route.IsComplete, Is.True);
            foreach (var leg in route.Legs)
            {
                var from = leg[0];
                var to = leg[leg.Count - 1];
                var planned = 0f;
                for (var i = 1; i < leg.Count; i++)
                {
                    planned += Vector2.Distance(leg[i - 1], leg[i]);
                }

                var length = PathLength(OnNavMesh(from), OnNavMesh(to), horizontal: true);
                Debug.Log($"입구 {route.Entrance.Number} {from} → {to}: 편집 창 {planned:0.0}m, NavMesh {length:0.0}m");
                Assert.That(planned, Is.EqualTo(length).Within(length * 0.06f + 0.5f), $"{from} → {to}");
            }

            Vector3 OnNavMesh(Vector2 plan)
            {
                var at = MapPoint(plan.x, plan.y);
                Assert.That(NavMesh.SamplePosition(at, out var hit, 0.4f, NavMesh.AllAreas), Is.True, $"{plan} 근처에 NavMesh가 없다.");
                return hit.position;
            }
        }

        /// <summary>어림한 "설 수 있는 자리"와 NavMesh가 맵 전체에서 거의 같다(가장자리 한 칸 차이만 봐준다).</summary>
        [Test]
        public void WalkGrid_AgreesWithTheNavMeshAlmostEverywhere()
        {
            var grid = new MapWalkGrid(layout);
            var total = 0;
            var different = new List<string>();
            for (var x = 0.6f; x < layout.Width - 0.6f; x += 0.5f)
            {
                for (var y = 0.6f; y < layout.Depth - 0.6f; y += 0.5f)
                {
                    total++;
                    var near = NavMesh.SamplePosition(MapPoint(x, y), out var hit, 0.35f, NavMesh.AllAreas);
                    var around = new[] { Vector2.zero, Vector2.up, Vector2.down, Vector2.left, Vector2.right }
                        .Select(step => grid.IsWalkable(new Vector2(x, y) + step * 0.3f)).ToArray();
                    // 어림이 둘레까지 확실히 설 수 있다거나 없다고 하는 자리만 견준다.
                    if ((around.All(walkable => walkable) && !near) || (!around.Any(walkable => walkable) && near && Horizontal(hit.position, x, y) < 0.05f))
                    {
                        different.Add($"({x:0.0}, {y:0.0}) NavMesh {near}");
                    }
                }
            }

            Assert.That(different.Count, Is.LessThan(total * 0.005f), string.Join("\n", different));

            float Horizontal(Vector3 at, float x, float y)
            {
                var plan = layout.ToPlan(at - TestOffset);
                return Vector2.Distance(plan, new Vector2(x, y));
            }
        }

        /// <summary>
        /// 적(GateAttackerDriver)의 목적지는 거점 콜라이더에서 자기 위치에 가장 가까운 점이다. 거점 양 끝과 가운데 앞에서 구한
        /// 그 점까지 각 입구에서 끝까지 가는 길이 있다.
        /// </summary>
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void Route_FromEachEntranceToGateEndsAndMiddle_IsComplete(int index)
        {
            var start = Sample(InstancePoint($"Entrances/Entrance {layout.Entrances[index].Number}"));
            var gate = layout.Gate;
            foreach (var y in new[] { gate.MinY + GateEndInset, gate.CenterY, gate.MaxY - GateEndInset })
            {
                var goal = GateDestination(y);
                Assert.That(PathLength(start, goal), Is.GreaterThan(0f), $"거점 y {y}");
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void Route_FromRevivePointToEachEntrance_IsComplete(int index)
        {
            var entrance = layout.Entrances[index];
            var start = Sample(InstancePoint("RevivePoint"));
            var goal = Sample(InstancePoint($"Entrances/Entrance {entrance.Number}"));

            Assert.That(PathLength(start, goal), Is.GreaterThan(0f));
        }

        /// <summary>2F(2F→1.5F 계단 위) → 1.5F 가운데 → 1F(1.5F→1F 계단 아래)가 구간마다 이어지고, 가운데 계단으로 돌아가지 않는다.</summary>
        [Test]
        public void Stairs_Through1_5F_AreConnectedWithoutDetour()
        {
            var upper = layout.Ramps.Single(ramp => ramp.Name == "Stairs 2F-1.5F").Area;
            var lower = layout.Ramps.Single(ramp => ramp.Name == "Stairs 1.5F-1F").Area;
            var level15 = layout.Floors.Single(floor => floor.Top == layout.Floor15).Area;
            var points = new[]
            {
                MapPoint(upper.CenterX, upper.MinY - StairEdgeOffset),
                MapPoint(level15.CenterX, level15.CenterY),
                MapPoint(lower.MaxX + StairEdgeOffset, lower.CenterY),
            };

            for (var i = 1; i < points.Length; i++)
            {
                var from = Sample(points[i - 1]);
                var to = Sample(points[i]);
                var length = PathLength(from, to);
                Assert.That(length, Is.LessThanOrEqualTo(Vector3.Distance(from, to) * DetourRatio), $"구간 {i}: {from} → {to}");
            }
        }

        /// <summary>
        /// 길찾기가 오를 수 있다고 보는 턱은 적의 몸이 실제로 오르는 턱보다 높지 않다. 높으면 계단 옆면 같은 곳이 길로 열려
        /// 적이 그 앞에서 멈춘다(#361: 난간이 막아 주던 가운데 계단 옆면).
        /// </summary>
        [Test]
        public void NavMeshStep_IsNotHigherThanEnemiesCanClimb()
        {
            var bodies = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Game/Prefabs/Enemies" })
                .Select(guid => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(enemy => enemy.GetComponent<CharacterController>() != null).ToList();

            Assert.That(bodies.Select(enemy => enemy.name), Does.Contain("Potbelly").And.Contain("Lanky"));
            foreach (var enemy in bodies)
            {
                var step = enemy.GetComponent<CharacterController>().stepOffset * enemy.transform.lossyScale.y;
                Assert.That(surface.GetBuildSettings().agentClimb, Is.LessThanOrEqualTo(step), enemy.name);
            }
        }

        /// <summary>
        /// 난간이 없어(#361) 2F와 1.5F의 어느 가장자리에서나 떨어질 수 있다. 가장자리 바로 바깥 어디에 떨어져도 배불뚝이가 설 자리가 있고,
        /// 거기서 거점까지 걸어갈 수 있다(맵 밖이나 갇힌 자리가 없다).
        /// </summary>
        [Test]
        public void FallingOffAnyEdge_LandsWhereTheGateCanBeReached()
        {
            var edges = 0;
            var stuck = new List<string>();
            var goal = GateDestination(layout.Gate.CenterY);
            foreach (var floor in layout.Floors)
            {
                var area = floor.Area;
                for (var x = area.MinX + 0.25f; x < area.MaxX; x += 0.5f)
                {
                    Fall(floor, x, area.MinY - EdgeFallDistance);
                    Fall(floor, x, area.MaxY + EdgeFallDistance);
                }

                for (var y = area.MinY + 0.25f; y < area.MaxY; y += 0.5f)
                {
                    Fall(floor, area.MinX - EdgeFallDistance, y);
                    Fall(floor, area.MaxX + EdgeFallDistance, y);
                }
            }

            Assert.That(edges, Is.GreaterThan(100));
            Assert.That(stuck, Is.Empty, string.Join("\n", stuck));

            void Fall(FloorBlock floor, float x, float y)
            {
                if (x <= 0f || y <= 0f || x >= layout.Width || y >= layout.Depth || layout.FloorAt(x, y) >= floor.Top)
                {
                    return;
                }

                // 가장자리 높이에서 몸 폭으로 떨어뜨려 처음 닿는 자리.
                var from = TestOffset + layout.ToUnity(x, y, floor.Top + PotbellyRadius + FloorClearance);
                if (Physics.CheckSphere(from, PotbellyRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    return;
                }

                if (!Physics.SphereCast(from, PotbellyRadius, Vector3.down, out var hit, 20f, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore))
                {
                    stuck.Add($"{floor.Name} 가장자리 ({x:0.0}, {y:0.0}): 아래에 바닥이 없다");
                    return;
                }

                // 얼음 기둥 위는 좁고 길이 없어 적이 거점 쪽으로 곧장 걸어 내려온다(NavMesh로는 볼 수 없어 빌드에서 확인했다).
                if (hit.collider.transform.IsChildOf(instance.transform.Find(MapObjectNames.IcePillars)))
                {
                    return;
                }

                edges++;
                var landed = from + Vector3.down * (hit.distance + PotbellyRadius);
                var path = new NavMeshPath();
                if (!NavMesh.SamplePosition(landed, out var start, NavigatorSampleDistance, NavMesh.AllAreas)
                    || !NavMesh.CalculatePath(start.position, goal, NavMesh.AllAreas, path)
                    || path.status != NavMeshPathStatus.PathComplete)
                {
                    stuck.Add($"{floor.Name} 가장자리 ({x:0.0}, {y:0.0}) → {landed - TestOffset}");
                }
            }
        }

        private float RouteToGateMiddle(int index)
        {
            var entrance = layout.Entrances[index];
            var start = Sample(InstancePoint($"Entrances/Entrance {entrance.Number}"));
            var length = PathLength(start, GateDestination(layout.Gate.CenterY));
            Debug.Log($"하역장 입구 {entrance.Number} → 거점 NavMesh 경로 {length:0.0}m "
                + $"(기획서 약 {PlannedRouteLengths[index]}m)");
            return length;
        }

        /// <summary>거점 앞 평면도 y 자리에서 구한 거점 콜라이더의 가장 가까운 점을, 적처럼 NavMesh에 붙인다.</summary>
        private Vector3 GateDestination(float y)
        {
            var gate = instance.GetComponentInChildren<GateLink>().GetComponent<Collider>();
            var front = MapPoint(layout.Gate.MaxX + GateFrontDistance, y);
            var closest = gate.ClosestPoint(front);
            Assert.That(NavMesh.SamplePosition(closest, out var hit, NavigatorSampleDistance, NavMesh.AllAreas), Is.True,
                $"거점 {closest} 근처에 NavMesh가 없다.");
            return hit.position;
        }

        private Vector3 MapPoint(float x, float y)
        {
            return TestOffset + layout.ToUnity(x, y, layout.FloorAt(x, y));
        }

        private Vector3 InstancePoint(string path)
        {
            var found = instance.transform.Find(path);
            Assert.That(found, Is.Not.Null, path);
            return found.position;
        }

        private static Vector3 Sample(Vector3 position)
        {
            Assert.That(NavMesh.SamplePosition(position, out var hit, SampleRadius, NavMesh.AllAreas), Is.True,
                $"{position} 근처에 NavMesh가 없다.");
            return hit.position;
        }

        private static float PathLength(Vector3 start, Vector3 goal, bool horizontal = false)
        {
            var path = new NavMeshPath();
            Assert.That(NavMesh.CalculatePath(start, goal, NavMesh.AllAreas, path), Is.True, $"{start} → {goal}");
            Assert.That(path.status, Is.EqualTo(NavMeshPathStatus.PathComplete), $"{start} → {goal}");

            IReadOnlyList<Vector3> corners = path.corners;
            var length = 0f;
            for (var i = 1; i < corners.Count; i++)
            {
                var step = corners[i] - corners[i - 1];
                step.y = horizontal ? 0f : step.y;
                length += step.magnitude;
            }

            return length;
        }
    }
}
