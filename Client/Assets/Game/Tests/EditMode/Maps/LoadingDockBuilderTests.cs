using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Game.Core;
using Game.Maps.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Game.Maps.Tests
{
    /// <summary>
    /// 빌더가 배치 데이터 파일(#204)의 값으로 맵을 만든다. 에셋은 덮어쓰지 않는다:
    /// 파일 내용의 사본을 고쳐 빌더의 맵 생성 함수(저장하지 않음)를 돌리고, 머티리얼은 만들지 않는다.
    /// </summary>
    public class LoadingDockBuilderTests
    {
        private const float Tolerance = 1e-4f;

        private GameObject original;
        private GameObject changed;

        [TearDown]
        public void DestroyMaps()
        {
            foreach (var map in new[] { original, changed })
            {
                if (map != null)
                {
                    Object.DestroyImmediate(map);
                }
            }
        }

        [Test]
        public void MovingABoxInTheFile_MovesOnlyThatBoxInTheMap()
        {
            const string name = "Wooden Crate 2";
            const float shift = 1.5f;
            Build(data =>
            {
                var crate = Prop(data, name);
                crate.area.minX += shift;
                crate.area.maxX += shift;
            });

            var before = Find(original, $"{MapObjectNames.Crates}/{name}");
            var after = Find(changed, $"{MapObjectNames.Crates}/{name}");
            Assert.That(after.localPosition.x - before.localPosition.x, Is.EqualTo(shift).Within(Tolerance));
            Assert.That(after.localPosition.y, Is.EqualTo(before.localPosition.y));
            Assert.That(after.localPosition.z, Is.EqualTo(before.localPosition.z));
            Assert.That(after.localScale, Is.EqualTo(before.localScale));

            // 다른 상자는 그대로다.
            foreach (Transform other in original.transform.Find(MapObjectNames.Crates))
            {
                if (other.name != name)
                {
                    Assert.That(Find(changed, $"{MapObjectNames.Crates}/{other.name}").localPosition,
                        Is.EqualTo(other.localPosition), other.name);
                }
            }
        }

        [Test]
        public void ResizingABoxInTheFile_ResizesItInTheMap()
        {
            const string name = "Gift Box 4";
            const float grow = 1f;
            Build(data =>
            {
                var box = Prop(data, name);
                box.area.minX -= grow * 0.5f;
                box.area.maxX += grow * 0.5f;
                box.height += grow;
            });

            var before = Find(original, $"{MapObjectNames.GiftBoxes}/{name}");
            var after = Find(changed, $"{MapObjectNames.GiftBoxes}/{name}");
            // 선물 상자 프리팹의 한 변은 0.8m라 스케일은 크기 / 0.8이다.
            Assert.That((after.localScale.x - before.localScale.x) * 0.8f, Is.EqualTo(grow).Within(Tolerance));
            Assert.That((after.localScale.y - before.localScale.y) * 0.8f, Is.EqualTo(grow).Within(Tolerance));
            Assert.That(after.localScale.z, Is.EqualTo(before.localScale.z));
            Assert.That(after.localPosition.x, Is.EqualTo(before.localPosition.x).Within(Tolerance));
            Assert.That(after.localPosition.y - before.localPosition.y, Is.EqualTo(grow * 0.5f).Within(Tolerance));
        }

        [Test]
        public void ChangingAFloorBlockAndARailing_ChangesThemInTheMap()
        {
            Build(data =>
            {
                data.floors.Single(floor => floor.name == "1.5F").area.maxY -= 0.5f;
                data.railings.Single(railing => railing.name == "Railing y25").top += 0.4f;
            });

            var floorBefore = Find(original, $"{MapObjectNames.Floors}/1.5F");
            var floorAfter = Find(changed, $"{MapObjectNames.Floors}/1.5F");
            Assert.That(floorBefore.localScale.z - floorAfter.localScale.z, Is.EqualTo(0.5f).Within(Tolerance));
            Assert.That(floorAfter.localPosition.z - floorBefore.localPosition.z, Is.EqualTo(0.25f).Within(Tolerance));

            var railingBefore = Find(original, $"{MapObjectNames.Railings}/Railing y25");
            var railingAfter = Find(changed, $"{MapObjectNames.Railings}/Railing y25");
            Assert.That(railingAfter.localScale.y - railingBefore.localScale.y, Is.EqualTo(0.4f).Within(Tolerance));
        }

        /// <summary>
        /// #205 완료 조건(로직 수준): 편집 세션으로 상자 하나를 옮기고 크기와 높이를 바꿔 저장한 글을 다시 읽어 맵을 만들면
        /// 그 상자의 위치와 크기가 바뀌어 있다. 빌드할 수 있는 배치(검사 문제 없음)로 고친다.
        /// </summary>
        [Test]
        public void EditSession_MovedAndResizedBox_IsInTheRebuiltMap()
        {
            const string name = "Wooden Crate 2";
            var session = new MapLayoutEditSession(LoadingDockLayoutFile.LoadData());
            // 원래 x 20.3~23, y 3.7~6.3, 높이 2.5(2F 바닥 6.3 위). 왼쪽으로 0.5m 옮기고, 왼쪽 변과 아래쪽 변을 두고 3.2 × 3으로, 높이 3으로.
            Assert.That(session.MoveProp(name, 21.15f, 5f), Is.True);
            Assert.That(session.ResizeProp(name, 3.2f, 3f, MapResizeAnchor.Min, MapResizeAnchor.Max), Is.True);
            Assert.That(session.SetPropHeight(name, 3f), Is.True);
            Assert.That(session.Problems, Is.Empty, string.Join("\n", session.Problems));

            var text = session.CreateSaveText();
            Assert.That(text.Problems, Is.Empty);
            session.MarkSaved(text.Json);
            Assert.That(session.IsDirty, Is.False);

            var layout = new MapLayout(MapLayoutJson.Parse(text.Json));
            Assert.That(LoadingDockBuilder.CheckBuildable(layout), Is.Empty);
            original = Create(LoadingDockLayoutFile.Load());
            changed = Create(layout);

            // 새 영역 x 19.8~23, y 3.3~6.3: 가운데 (21.4, 4.8), Unity Z = 35 − 4.8. 나무상자 프리팹 한 변은 1m다.
            var before = Find(original, $"{MapObjectNames.Crates}/{name}");
            var after = Find(changed, $"{MapObjectNames.Crates}/{name}");
            Assert.That(Vector3.Distance(after.localPosition, new Vector3(21.4f, 6.3f + 1.5f, 30.2f)), Is.LessThan(Tolerance),
                $"{after.localPosition}");
            Assert.That(Vector3.Distance(after.localScale, new Vector3(3.2f, 3f, 3f)), Is.LessThan(Tolerance), $"{after.localScale}");
            Assert.That(after.localPosition, Is.Not.EqualTo(before.localPosition));
            Assert.That(Quaternion.Angle(after.localRotation, before.localRotation), Is.LessThan(0.01f));
        }

        /// <summary>세션에서 돌린 상자는 다시 만든 맵에서 같은 각도로 서고, 상자의 꼭짓점이 검증기가 보는 발자국 꼭짓점과 같다.</summary>
        [Test]
        public void EditSession_RotatedBox_IsBuiltOnTheSameFootprintTheValidatorSees()
        {
            const string name = "Wooden Crate 2";
            var session = new MapLayoutEditSession(LoadingDockLayoutFile.LoadData());
            Assert.That(session.RotateProp(name, 30f), Is.True);

            var layout = new MapLayout(MapLayoutJson.Parse(session.CreateSaveText().Json));
            changed = Create(layout);

            var crate = Find(changed, $"{MapObjectNames.Crates}/{name}");
            Assert.That(Quaternion.Angle(crate.localRotation, Quaternion.Euler(0f, 30f, 0f)), Is.LessThan(0.01f));
            var footprint = layout.Props.Single(prop => prop.Name == name).Footprint;
            // 프리팹 로컬 (±0.5, 0, ∓0.5)는 평면도 로컬 (±반 가로, ±반 세로)다(평면도 y = Unity −Z).
            foreach (var (sx, sy) in new[] { (1f, 1f), (-1f, 1f), (1f, -1f), (-1f, -1f) })
            {
                var world = changed.transform.InverseTransformPoint(crate.TransformPoint(new Vector3(sx * 0.5f, 0f, -sy * 0.5f)));
                var plan = footprint.ToPlan(sx * footprint.HalfX, sy * footprint.HalfY);
                Assert.That(world.x, Is.EqualTo(plan.x).Within(Tolerance), $"({sx}, {sy}) x");
                Assert.That(world.z, Is.EqualTo(layout.Depth - plan.y).Within(Tolerance), $"({sx}, {sy}) z");
            }
        }

        /// <summary>
        /// 돌리지 않은 물체(0도, 360도는 읽을 때 0으로 접힌다)는 회전을 건드리지 않는다: localRotation이 정확히 단위 회전이고,
        /// 상자 프리팹 인스턴스에는 단위 회전이 아닌 회전 오버라이드가 생기지 않는다.
        /// 세로로 긴 선물 상자(1, 7)만 모델을 긴 변에 맞추느라 90도 돌아 있다(#314). 차지하는 자리는 LongGiftBoxes_KeepTheirFootprint가 본다.
        /// </summary>
        [Test]
        public void UnturnedProps_GetNoRotationOverride()
        {
            var data = LoadingDockLayoutFile.LoadData();
            Prop(data, "Wooden Crate 3").rotation = 360f;
            Prop(data, "Gift Box 3").rotation = -720f;
            var layout = new MapLayout(data);
            changed = Create(layout);

            var names = layout.Props.Select(prop => prop.Name).ToList();
            var built = changed.GetComponentsInChildren<Transform>(true).Where(t => names.Contains(t.name)).ToList();
            Assert.That(built.Select(t => t.name), Is.EquivalentTo(names));
            foreach (var prop in built)
            {
                if (prop.name == "Gift Box 1" || prop.name == "Gift Box 7")
                {
                    Assert.That(Quaternion.Angle(prop.localRotation, Quaternion.Euler(0f, 90f, 0f)), Is.LessThan(0.01f), prop.name);
                    continue;
                }

                var rotation = prop.localRotation;
                Assert.That((rotation.x, rotation.y, rotation.z, rotation.w), Is.EqualTo((0f, 0f, 0f, 1f)), prop.name);
                foreach (var modification in PrefabUtility.GetPropertyModifications(prop.gameObject)
                             ?? Array.Empty<PropertyModification>())
                {
                    if (modification.propertyPath.StartsWith("m_LocalRotation", StringComparison.Ordinal)
                        || modification.propertyPath.StartsWith("m_LocalEulerAnglesHint", StringComparison.Ordinal))
                    {
                        var expected = modification.propertyPath == "m_LocalRotation.w" ? "1" : "0";
                        Assert.That(modification.value, Is.EqualTo(expected), $"{prop.name} {modification.propertyPath}");
                    }
                }
            }
        }

        /// <summary>
        /// 커밋된 맵 프리팹이 지금 파일로 만든 것이다: 파일로 맵을 새로 만들어(저장하지 않음) 모든 오브젝트의 경로, 위치, 회전, 크기를 비교한다.
        /// 실패하면 빌더(Game/Dev/Build Loading Dock Scene)를 다시 돌린다.
        /// </summary>
        [Test]
        public void MapPrefab_IsWhatTheFileBuilds()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(LoadingDockBuilder.MapPrefabPath);
            Assert.That(prefab, Is.Not.Null, LoadingDockBuilder.MapPrefabPath);
            original = Create(LoadingDockLayoutFile.Load());

            var expected = original.GetComponentsInChildren<Transform>(true)
                .ToDictionary(t => AnimationUtility.CalculateTransformPath(t, original.transform));
            var actual = prefab.GetComponentsInChildren<Transform>(true)
                .ToDictionary(t => AnimationUtility.CalculateTransformPath(t, prefab.transform));
            Assert.That(actual.Keys, Is.EquivalentTo(expected.Keys));
            foreach (var pair in expected)
            {
                var built = pair.Value;
                var saved = actual[pair.Key];
                Assert.That(Vector3.Distance(saved.localPosition, built.localPosition), Is.LessThan(Tolerance),
                    $"{pair.Key} 위치: 프리팹 {saved.localPosition}, 파일 {built.localPosition}");
                Assert.That(Quaternion.Angle(saved.localRotation, built.localRotation), Is.LessThan(0.01f), $"{pair.Key} 회전");
                Assert.That(Vector3.Distance(saved.localScale, built.localScale), Is.LessThan(Tolerance),
                    $"{pair.Key} 크기: 프리팹 {saved.localScale}, 파일 {built.localScale}");
            }
        }

        [Test]
        public void DevRound_FollowsEntranceCount_AndMatches54ForThreeEntrances()
        {
            var three = LoadingDockBuilder.DevRoundPlan(3);
            Assert.That(three.Select(wave => wave.Name), Is.EqualTo(new[] { "세 입구 동시 스폰", "순환 스폰", "입구별 스폰" }));
            Assert.That(three.Select(wave => wave.Start), Is.EqualTo(new[] { 3f, 22f, 44f }));
            Assert.That(three[0].Spawns.Select(spawn => spawn.Entrance), Is.EqualTo(new[] { WaveSpawnEntry.AllEntrances, 1 }));
            Assert.That(three[1].Spawns.Select(spawn => spawn.Entrance), Is.EqualTo(new[] { WaveSpawnEntry.AllEntrances, 2 }));
            Assert.That(three[2].Spawns.Select(spawn => spawn.Entrance), Is.EqualTo(new[] { 0, 1, 2, 0 }));
            Assert.That(three[2].Spawns.Select(spawn => spawn.Delay), Is.EqualTo(new[] { 0f, 1f, 2f, 3f }));

            foreach (var count in new[] { 1, 2, 4 })
            {
                var used = LoadingDockBuilder.DevRoundPlan(count).SelectMany(wave => wave.Spawns)
                    .Select(spawn => spawn.Entrance).Where(entrance => entrance != WaveSpawnEntry.AllEntrances).Distinct();
                Assert.That(used, Is.EquivalentTo(Enumerable.Range(0, count)), $"입구 {count}곳");
            }
        }

        [Test]
        public void TwoEntrances_AreBuildable()
        {
            var data = LoadingDockLayoutFile.LoadData();
            data.entrances = data.entrances.Take(2).ToArray();

            Assert.That(LoadingDockBuilder.CheckBuildable(new MapLayout(data)), Is.Empty);
        }

        [Test]
        public void PropNamedLikeMapRoot_IsNotBuildable()
        {
            var data = LoadingDockLayoutFile.LoadData();
            Prop(data, "Wooden Crate 2").name = Path.GetFileNameWithoutExtension(LoadingDockBuilder.MapPrefabPath);

            Assert.That(LoadingDockBuilder.CheckBuildable(new MapLayout(data)), Has.Some.Contains("루트 이름"));
        }

        /// <summary>검사에서 문제가 나오면 Build는 에셋(프리팹, 머티리얼, 라운드, 씬)을 쓰기 전에 멈춘다.</summary>
        [Test]
        public void InvalidLayout_StopsBuildBeforeAnyAssetIsWritten()
        {
            var data = LoadingDockLayoutFile.LoadData();
            Prop(data, "Gift Box 2").area = Prop(data, "Gift Box 6").area;
            var layout = new MapLayout(data);
            var watched = new[]
            {
                LoadingDockBuilder.MapPrefabPath, LoadingDockBuilder.RoundPath, LoadingDockBuilder.ScenePath,
                "Assets/Game/Prefabs/Maps/Materials/LoadingDock_Wall.mat",
            };
            var before = watched.Select(File.ReadAllBytes).ToArray();

            // 빌더는 문제마다 오류 로그를 남긴다. 로그 대신 예외 메시지로 확인한다.
            LogAssert.ignoreFailingMessages = true;
            var error = Assert.Throws<InvalidOperationException>(() => LoadingDockBuilder.BuildFrom(layout));

            Assert.That(error.Message, Does.Contain("빌드를 멈춘다"));
            Assert.That(Regex.IsMatch(error.Message, "Gift Box 2.*Gift Box 6.*겹친다"), Is.True, error.Message);
            for (var i = 0; i < watched.Length; i++)
            {
                Assert.That(File.ReadAllBytes(watched[i]), Is.EqualTo(before[i]), watched[i]);
            }
        }

        /// <summary>긴 선물 상자는 배치를 돌려도 콜라이더의 네 모서리가 평면도 자리와 같다. 모델 때문에 돌린 90도가 판정을 바꾸지 않는다.</summary>
        [TestCase("Gift Box 1", 0f)]
        [TestCase("Gift Box 1", 30f)]
        [TestCase("Gift Box 5", 0f)]
        [TestCase("Gift Box 7", 0f)]
        public void LongGiftBoxes_KeepTheirFootprint(string name, float rotation)
        {
            var data = LoadingDockLayoutFile.LoadData();
            Prop(data, name).rotation = rotation;
            var layout = new MapLayout(data);
            changed = Create(layout);

            var area = layout.Props.Single(prop => prop.Name == name).Area;
            var box = Find(changed, $"{MapObjectNames.GiftBoxes}/{name}");
            var half = box.GetComponent<BoxCollider>().size * 0.5f;
            var center = box.localPosition;
            foreach (var x in new[] { -1f, 1f })
            {
                foreach (var z in new[] { -1f, 1f })
                {
                    var expected = center + Quaternion.Euler(0f, rotation, 0f)
                        * new Vector3(area.SizeX * 0.5f * x, 0f, area.SizeY * 0.5f * z);
                    var nearest = new[] { -1f, 1f }.SelectMany(a => new[] { -1f, 1f }.Select(b =>
                        Vector3.Distance(expected, box.TransformPoint(new Vector3(half.x * a, 0f, half.z * b))))).Min();
                    Assert.That(nearest, Is.LessThan(1e-3f), $"{name} ({x}, {z})");
                }
            }
        }

        private void Build(Action<MapLayoutData> change)
        {
            var data = LoadingDockLayoutFile.LoadData();
            original = Create(new MapLayout(data));
            change(data);
            changed = Create(new MapLayout(data));
        }

        private static GameObject Create(MapLayout layout)
        {
            var materials = new LoadingDockBuilder.MapMaterials((name, color) => null);
            return LoadingDockBuilder.CreateMapObject(layout, materials, LoadingDockBuilder.MapModels.Load(), null, null);
        }

        private static MapPropData Prop(MapLayoutData data, string name) => data.props.Single(prop => prop.name == name);

        private static Transform Find(GameObject map, string path)
        {
            var found = map.transform.Find(path);
            Assert.That(found, Is.Not.Null, path);
            return found;
        }
    }
}
