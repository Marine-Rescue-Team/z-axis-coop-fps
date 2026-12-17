using System.Linq;
using Game.Maps.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Maps.Tests
{
    /// <summary>
    /// 빌더가 배치 데이터 파일(#204)의 값으로 맵을 만든다. 에셋은 덮어쓰지 않는다:
    /// 파일 내용의 사본을 고쳐 빌더의 맵 생성 함수(저장하지 않음)를 돌리고, 머티리얼은 만들지 않는다.
    /// </summary>
    public class LoadingDockBuilderTests
    {
        private const float PositionTolerance = 1e-4f;
        private const string MovedCrate = "Wooden Crate 2";
        private const float Shift = 1.5f;

        private GameObject original;
        private GameObject moved;

        [TearDown]
        public void DestroyMaps()
        {
            foreach (var map in new[] { original, moved })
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
            var data = LoadingDockLayoutFile.LoadData();
            original = Create(new MapLayout(data));
            var crate = data.props.Single(prop => prop.name == MovedCrate);
            crate.area.minX += Shift;
            crate.area.maxX += Shift;
            moved = Create(new MapLayout(data));

            var before = Crate(original, MovedCrate).localPosition;
            var after = Crate(moved, MovedCrate).localPosition;
            Assert.That(after.x - before.x, Is.EqualTo(Shift).Within(PositionTolerance));
            Assert.That(after.y, Is.EqualTo(before.y));
            Assert.That(after.z, Is.EqualTo(before.z));

            // 다른 상자는 그대로다.
            var others = original.transform.Find("Crates").Cast<Transform>().Where(t => t.name != MovedCrate);
            foreach (var other in others)
            {
                Assert.That(Crate(moved, other.name).localPosition, Is.EqualTo(other.localPosition), other.name);
            }
        }

        /// <summary>커밋된 맵 프리팹이 지금 파일로 만든 것이다: 물체마다 위치와 크기가 파일 값과 같다.</summary>
        [Test]
        public void MapPrefab_PlacesEveryPropWhereTheFileSays()
        {
            var layout = LoadingDockLayoutFile.Load();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(LoadingDockBuilder.MapPrefabPath);
            Assert.That(prefab, Is.Not.Null, LoadingDockBuilder.MapPrefabPath);
            var objects = prefab.GetComponentsInChildren<Transform>(true);

            foreach (var prop in layout.Props)
            {
                var found = objects.Where(t => t.name == prop.Name).ToArray();
                Assert.That(found, Has.Length.EqualTo(1), prop.Name);
                var floor = layout.FloorAt(prop.Area.CenterX, prop.Area.CenterY);
                var expected = layout.ToUnity(prop.Area.CenterX, prop.Area.CenterY, floor + prop.Height * 0.5f);
                Assert.That(Vector3.Distance(found[0].localPosition, expected), Is.LessThan(PositionTolerance),
                    $"{prop.Name}: 프리팹 {found[0].localPosition}, 파일 {expected}. 빌더(Game/Dev/Build Loading Dock Scene)를 다시 돌린다.");
            }
        }

        private static GameObject Create(MapLayout layout)
        {
            var materials = new LoadingDockBuilder.MapMaterials((name, color) => null);
            var woodenCrate = AssetDatabase.LoadAssetAtPath<GameObject>(LoadingDockBuilder.WoodenCratePath);
            var giftCrate = AssetDatabase.LoadAssetAtPath<GameObject>(LoadingDockBuilder.GiftCratePath);
            Assert.That(woodenCrate, Is.Not.Null);
            Assert.That(giftCrate, Is.Not.Null);
            return LoadingDockBuilder.CreateMapObject(layout, materials, woodenCrate, giftCrate, null, null);
        }

        private static Transform Crate(GameObject map, string name)
        {
            var crate = map.transform.Find($"Crates/{name}");
            Assert.That(crate, Is.Not.Null, name);
            return crate;
        }
    }
}
