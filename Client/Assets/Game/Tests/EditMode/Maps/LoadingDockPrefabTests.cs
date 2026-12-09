using System.Linq;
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
    /// NavMesh를 구우면 세 입구에서 거점 앞까지, 부활 지점에서 각 입구까지 길이 이어진다.
    /// </summary>
    public class LoadingDockPrefabTests
    {
        // 열려 있는 씬의 NavMesh와 섞이지 않을 만큼 먼 곳에 놓고 굽는다.
        private static readonly Vector3 TestOffset = new Vector3(5000f, 0f, 5000f);

        // 기획서 경로 길이는 프로토타입에서 잰 임시 값이라 크게 벗어나지 않는지만 본다.
        private const float RouteLengthTolerance = 0.35f;

        // 거점 앞: 문 앞면에서 1.5m 안쪽, 문 가운데.
        private const float GateFrontDistance = 1.5f;

        private const float SampleRadius = 1.5f;
        private const float PositionTolerance = 1e-3f;

        private GameObject prefab;
        private GameObject instance;
        private NavMeshSurface surface;

        [OneTimeSetUp]
        public void BakeNavMesh()
        {
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(LoadingDockBuilder.MapPrefabPath);
            Assert.That(prefab, Is.Not.Null, $"{LoadingDockBuilder.MapPrefabPath}가 없다. Game/Dev/Build Loading Dock Scene을 먼저 돌린다.");

            instance = Object.Instantiate(prefab, TestOffset, Quaternion.identity);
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
                Is.EqualTo(LoadingDockLayout.Gate.SizeY).Within(0.01f), "거점 콜라이더 길이 10.5m");

            var prefabSurface = prefab.GetComponent<NavMeshSurface>();
            Assert.That(prefabSurface, Is.Not.Null);
            Assert.That(prefabSurface.collectObjects, Is.EqualTo(CollectObjects.Children));
            Assert.That(prefabSurface.useGeometry, Is.EqualTo(NavMeshCollectGeometry.PhysicsColliders));
            Assert.That(prefab.GetComponent<LevelNavMeshBaker>().Surface, Is.SameAs(prefabSurface));

            Assert.That(prefab.transform.Find("RevivePoint"), Is.Not.Null);
            foreach (var entrance in LoadingDockLayout.Entrances)
            {
                Assert.That(prefab.transform.Find($"Entrances/Entrance {entrance.Number}"), Is.Not.Null,
                    $"입구 {entrance.Number}");
            }
        }

        [Test]
        public void EntrancesAndRevivePoint_MatchLayout()
        {
            foreach (var entrance in LoadingDockLayout.Entrances)
            {
                var point = prefab.transform.Find($"Entrances/Entrance {entrance.Number}");
                var expected = LoadingDockLayout.ToUnity(LoadingDockLayout.EntranceSpawnX, entrance.CenterY, entrance.Floor);
                Assert.That(Vector3.Distance(point.position, expected), Is.LessThan(PositionTolerance), $"입구 {entrance.Number}");
            }

            var revive = prefab.transform.Find("RevivePoint").position;
            var expectedRevive = LoadingDockLayout.ToUnity(LoadingDockLayout.RespawnX, LoadingDockLayout.RespawnY,
                LoadingDockLayout.Floor2);
            Assert.That(Vector3.Distance(revive, expectedRevive), Is.LessThan(PositionTolerance));
        }

        [Test]
        public void Prefab_UsesDestructibleCrates_ForAllFourteenBoxes()
        {
            var crates = prefab.GetComponentsInChildren<DestructibleLink>(true);
            var expected = LoadingDockLayout.Props.Count(prop =>
                prop.Kind == PropKind.WoodenCrate || prop.Kind == PropKind.GiftCrate);

            Assert.That(crates, Has.Length.EqualTo(expected));
        }

        [Test]
        public void RampColliders_AreWithinSlopeLimit()
        {
            var ramps = prefab.GetComponentsInChildren<BoxCollider>(true)
                .Where(collider => collider.name == "Ramp Collider").ToArray();

            Assert.That(ramps, Has.Length.EqualTo(LoadingDockLayout.Ramps.Length));
            foreach (var ramp in ramps)
            {
                Assert.That(Vector3.Angle(ramp.transform.up, Vector3.up),
                    Is.LessThanOrEqualTo(LoadingDockLayout.MaxRampAngle + 0.01f), ramp.transform.parent.name);
            }
        }

        [Test]
        public void Prefab_DoesNotDependOnSceneAssets()
        {
            var dependencies = AssetDatabase.GetDependencies(LoadingDockBuilder.MapPrefabPath, true);

            Assert.That(dependencies.Where(path => path.StartsWith("Assets/Game/Scenes/")), Is.Empty);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void Route_FromEachEntranceToGate_IsCompleteAndNearPlannedLength(int index)
        {
            var entrance = LoadingDockLayout.Entrances[index];
            var start = Sample(InstancePoint($"Entrances/Entrance {entrance.Number}"));
            var gate = LoadingDockLayout.Gate;
            var goal = Sample(TestOffset + LoadingDockLayout.ToUnity(gate.MaxX + GateFrontDistance, gate.CenterY,
                LoadingDockLayout.Floor2));

            var length = PathLength(start, goal);
            var planned = LoadingDockLayout.PlannedRouteLengths[index];
            Debug.Log($"하역장 입구 {entrance.Number} → 거점 앞 NavMesh 경로 {length:0.0}m (기획서 약 {planned}m)");
            Assert.That(length, Is.InRange(planned * (1f - RouteLengthTolerance), planned * (1f + RouteLengthTolerance)));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void Route_FromRevivePointToEachEntrance_IsComplete(int index)
        {
            var entrance = LoadingDockLayout.Entrances[index];
            var start = Sample(InstancePoint("RevivePoint"));
            var goal = Sample(InstancePoint($"Entrances/Entrance {entrance.Number}"));

            Assert.That(PathLength(start, goal), Is.GreaterThan(0f));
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

        private static float PathLength(Vector3 start, Vector3 goal)
        {
            var path = new NavMeshPath();
            Assert.That(NavMesh.CalculatePath(start, goal, NavMesh.AllAreas, path), Is.True, $"{start} → {goal}");
            Assert.That(path.status, Is.EqualTo(NavMeshPathStatus.PathComplete), $"{start} → {goal}");

            var corners = path.corners;
            var length = 0f;
            for (var i = 1; i < corners.Length; i++)
            {
                length += Vector3.Distance(corners[i - 1], corners[i]);
            }

            return length;
        }
    }
}
