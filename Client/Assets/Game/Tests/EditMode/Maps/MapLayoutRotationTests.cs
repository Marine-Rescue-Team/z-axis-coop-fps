using System;
using System.Collections.Generic;
using System.Linq;
using Game.Maps.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Game.Maps.Tests
{
    /// <summary>
    /// 물체 회전(#205, 파일 버전 2): 발자국(MapFootprint)이 Unity의 Y축 회전과 같은 방향으로 돌고,
    /// 검사 규칙마다 돌린 발자국으로 판단한다. 규칙마다 "돌리지 않으면 괜찮고 돌리면 문제"인 사례로,
    /// 검사가 회전을 무시하면(늘 Area로 보면) 실패하게 한다.
    /// 시험 물체는 하역장 1F의 빈 곳(x 36~42, y 18~24 근처)에 더한다.
    /// </summary>
    public class MapLayoutRotationTests
    {
        private const float Tolerance = 1e-4f;
        private const string Test = "Test Crate";
        private const string Other = "Other Crate";

        [Test]
        public void Footprint_TurnsLikeUnityYRotation()
        {
            var footprint = new MapFootprint(new MapRect(10f, 20f, 14f, 22f), 30f);
            var rotation = Quaternion.Euler(0f, 30f, 0f);
            foreach (var (a, b) in new[] { (2f, 1f), (-2f, 1f), (2f, -1f), (0.5f, 0f) })
            {
                // 평면도 로컬 (a, b)는 Unity 로컬 (a, 0, −b)다(평면도 y = Unity −Z).
                var unity = rotation * new Vector3(a, 0f, -b);
                var plan = footprint.ToPlan(a, b);

                Assert.That(plan.x - footprint.CenterX, Is.EqualTo(unity.x).Within(Tolerance), $"({a}, {b}) x");
                Assert.That(plan.y - footprint.CenterY, Is.EqualTo(-unity.z).Within(Tolerance), $"({a}, {b}) y");
            }
        }

        [Test]
        public void Footprint_WithoutTurn_IsExactlyTheArea_AndQuarterTurnSwapsSizes()
        {
            var area = new MapRect(20.3f, 3.7f, 23f, 6.3f);
            foreach (var rotation in new[] { 0f, 180f, 360f, -180f })
            {
                var footprint = new MapFootprint(area, rotation);
                Assert.That(footprint.IsAxisAligned, Is.True, $"{rotation}");
                Assert.That(footprint.Bounds, Is.EqualTo(area), $"{rotation}");
            }

            var quarter = new MapFootprint(area, 90f).Bounds;
            Assert.That(quarter.SizeX, Is.EqualTo(area.SizeY).Within(Tolerance));
            Assert.That(quarter.SizeY, Is.EqualTo(area.SizeX).Within(Tolerance));
            Assert.That(quarter.CenterX, Is.EqualTo(area.CenterX).Within(Tolerance));
            Assert.That(quarter.CenterY, Is.EqualTo(area.CenterY).Within(Tolerance));
        }

        [Test]
        public void Footprint_Contains_UsesTheTurnedSquare()
        {
            // 2 × 2를 45도 돌리면 가운데에서 꼭짓점까지 √2인 마름모다.
            var diamond = new MapFootprint(MapRect.Around(37f, 22f, 2f), 45f);

            Assert.That(diamond.Contains(37f, 22f), Is.True);
            Assert.That(diamond.Contains(38.4f, 22f), Is.True);
            // 돌리지 않은 사각형의 꼭짓점 근처: 감싸는 사각형 안이지만 마름모 밖이다.
            Assert.That(diamond.Contains(37.9f, 21.1f), Is.False);
            Assert.That(diamond.Bounds.Contains(37.9f, 21.1f), Is.True);
        }

        [Test]
        public void PropOverlaps_SeeTheTurnedCorner()
        {
            // 0.2m 떨어진 두 상자. 하나를 45도 돌리면 꼭짓점이 0.41m 나와 겹친다.
            Action<MapLayoutData> place = data =>
            {
                AddCrate(data, Test, 36f, 21f, 38f, 23f);
                AddCrate(data, Other, 38.2f, 21f, 40.2f, 23f);
            };

            Assert.That(Pair(MapLayoutValidator.CheckPropOverlaps(Changed(place)), Test, Other), Is.Empty);
            AssertReported(MapLayoutValidator.CheckPropOverlaps(Changed(place, Turn(Test, 45f))), Test, Other, "겹친다");
        }

        [Test]
        public void PropOverlaps_AreJudgedByTheTurnedShape_NotItsBounds()
        {
            // 45도 돌린 상자의 감싸는 사각형 모퉁이에 놓인 작은 상자: 감싸는 사각형끼리는 겹치지만 마름모와는 0.41m 떨어져 있다.
            var layout = Changed(data =>
            {
                AddCrate(data, Test, 36f, 21f, 38f, 23f);
                AddCrate(data, Other, 38f, 20.6f, 38.4f, 21f);
            }, Turn(Test, 45f));

            Assert.That(Prop(layout, Test).Footprint.Bounds.Overlaps(Prop(layout, Other).Area), Is.True);
            Assert.That(Pair(MapLayoutValidator.CheckPropOverlaps(layout), Test, Other), Is.Empty);
        }

        [Test]
        public void PropOverlaps_TurnedIntoRailing_IsReported()
        {
            // 2F, 난간 y12.1(y 11.9~12.1)에서 0.3m 떨어진 상자. 45도 돌리면 아래 꼭짓점이 y 12.01까지 내려온다.
            Action<MapLayoutData> place = data => AddCrate(data, Test, 40f, 9.6f, 42f, 11.6f);

            Assert.That(Named(MapLayoutValidator.CheckPropOverlaps(Changed(place)), Test), Is.Empty);
            AssertReported(MapLayoutValidator.CheckPropOverlaps(Changed(place, Turn(Test, 45f))), Test, "Railing y12.1", "겹친다");
        }

        [Test]
        public void RespawnZone_TurnedPropIntoIt_IsReported()
        {
            // 부활 구역(x ~5.7)에서 0.3m 떨어진 상자.
            Action<MapLayoutData> place = data => AddCrate(data, Test, 6f, 10f, 8f, 12f);

            Assert.That(Named(MapLayoutValidator.CheckGateAndRespawnZone(Changed(place)), Test), Is.Empty);
            AssertReported(MapLayoutValidator.CheckGateAndRespawnZone(Changed(place, Turn(Test, 45f))), Test, "부활 구역");
        }

        [Test]
        public void InsideMap_UsesTurnedCorners()
        {
            // 남쪽 벽(y 35)에 붙은 상자. 45도 돌리면 꼭짓점이 y 35.41로 나간다.
            Action<MapLayoutData> place = data => AddCrate(data, Test, 44f, 33f, 46f, 35f);

            Assert.That(Named(MapLayoutValidator.CheckInsideMap(Changed(place)), Test), Is.Empty);
            AssertReported(MapLayoutValidator.CheckInsideMap(Changed(place, Turn(Test, 45f))), Test, "밖");
        }

        [Test]
        public void SingleFloor_SamplesTurnedCorners()
        {
            // 2F 끝(x 21, 가운데 계단 시작)에 붙은 상자. 45도 돌리면 꼭짓점이 계단 위(x 21.4)로 나간다.
            Action<MapLayoutData> place = data => AddCrate(data, Test, 19f, 17f, 21f, 19f);

            Assert.That(Named(MapLayoutValidator.CheckPropsOnSingleFloor(Changed(place)), Test), Is.Empty);
            AssertReported(MapLayoutValidator.CheckPropsOnSingleFloor(Changed(place, Turn(Test, 45f))), Test, "계단 위");
        }

        [Test]
        public void BlockerGap_TurnedPropNarrowsTheGap()
        {
            // 1.9m 떨어진 두 상자(배불뚝이가 지나간다). 하나를 45도 돌리면 틈이 1.49m로 좁아진다.
            Action<MapLayoutData> place = data =>
            {
                AddCrate(data, Test, 36f, 21f, 38f, 23f);
                AddCrate(data, Other, 39.9f, 21f, 41.9f, 23f);
            };

            Assert.That(Pair(MapLayoutValidator.CheckBlockerGaps(Changed(place)), Test, Other), Is.Empty);
            AssertReported(MapLayoutValidator.CheckBlockerGaps(Changed(place, Turn(Test, 45f))), Test, Other, "틈 1.49m");
        }

        /// <summary>
        /// 돌린 물체의 틈은 감싸는 사각형이 아니라 돌린 사각형으로 잰다. 감싸는 사각형으로 재면 0.12m(붙어 있음)라 통과하지만
        /// 실제 틈은 1.12m(NavMesh는 열리고 배불뚝이는 못 지나감)다.
        /// </summary>
        [Test]
        public void BlockerGap_IsMeasuredFromTheTurnedShape_NotItsBounds()
        {
            var layout = Changed(data =>
            {
                AddCrate(data, Test, 36f, 21f, 38f, 23f);
                AddCrate(data, Other, 38.5f, 18.5f, 40.5f, 20.5f);
            }, Turn(Test, 45f));

            AssertReported(MapLayoutValidator.CheckBlockerGaps(layout), Test, Other, "틈 1.12m");
        }

        [Test]
        public void BlockerGap_BetweenIcePillarAndTurnedProp_IsMeasuredFromTheTurnedShape()
        {
            // 얼음 기둥 4(가운데 (31.4, 27), 반지름 0.95)의 대각선 방향에 45도 돌린 상자. 마름모의 변까지 재면 틈 1.73m,
            // 감싸는 사각형으로 재면 0.73m다.
            var layout = Changed(data => AddCrate(data, Test, 33f, 23.4f, 35f, 25.4f), Turn(Test, 45f));

            AssertReported(MapLayoutValidator.CheckBlockerGaps(layout), Test, "Ice Pillar 4", "틈 1.73m");
        }

        [Test]
        public void EntranceSpawnCircle_UsesTheTurnedConveyorEnd()
        {
            // 컨베이어 끝을 x 56.5(적이 나오는 원의 끝 56.65 바로 앞)에 두고 30도 돌리면 꼭짓점이 x 57.04로 나간다.
            Action<MapLayoutData> shorten = data => Prop(data, "Conveyor A").area = new MapRectData(50f, 2.3f, 56.5f, 6.2f);

            Assert.That(MapLayoutValidator.CheckEntranceSpawnCircle(Changed(shorten)), Is.Empty);
            AssertReported(MapLayoutValidator.CheckEntranceSpawnCircle(Changed(shorten, Turn("Conveyor A", 30f))), "컨베이어");
        }

        [Test]
        public void IcePillarsAndGantryPillars_CannotBeTurned_CratesAndConveyorsCan()
        {
            var layout = Changed(data =>
            {
                Prop(data, "Ice Pillar 1").rotation = 30f;
                Prop(data, "Gantry Pillar A North").rotation = 90f;
                Prop(data, "Ice Pillar 2").rotation = 360f;
                Prop(data, "Wooden Crate 2").rotation = 30f;
                Prop(data, "Gift Box 2").rotation = 15f;
                Prop(data, "Conveyor B").rotation = 2f;
            });

            var problems = MapLayoutValidator.CheckPropRotations(layout);

            AssertReported(problems, "Ice Pillar 1", "회전");
            AssertReported(problems, "Gantry Pillar A North", "회전");
            Assert.That(problems, Has.Count.EqualTo(2), string.Join("\n", problems));
            Assert.That(MapLayoutValidator.CanRotate(PropKind.WoodenCrate), Is.True);
            Assert.That(MapLayoutValidator.CanRotate(PropKind.IcePillar), Is.False);
        }

        [Test]
        public void NonFiniteRotation_IsAStructureProblem()
        {
            var data = LoadingDockLayoutFile.LoadData();
            Prop(data, "Wooden Crate 2").rotation = float.NaN;

            AssertReported(MapLayoutValidator.CheckStructure(data), "Wooden Crate 2", "rotation");
        }

        /// <summary>한 바퀴나 반 바퀴 돌린 것은 돌리지 않은 것과 발자국이 같아 검사 결과도 같다(지금 파일은 문제가 없다).</summary>
        [Test]
        public void WholeFile_WithFullAndHalfTurns_StillPassesEveryRule()
        {
            var data = LoadingDockLayoutFile.LoadData();
            foreach (var prop in data.props)
            {
                var kind = (PropKind)Enum.Parse(typeof(PropKind), prop.kind);
                prop.rotation = MapLayoutValidator.CanRotate(kind) ? 180f : 360f;
            }

            Assert.That(MapLayoutValidator.Validate(data), Is.Empty);
        }

        private static void AddCrate(MapLayoutData data, string name, float minX, float minY, float maxX, float maxY)
        {
            var crate = new MapPropData
            {
                name = name, kind = nameof(PropKind.WoodenCrate), area = new MapRectData(minX, minY, maxX, maxY),
                height = 2f,
            };
            data.props = data.props.Append(crate).ToArray();
        }

        private static Action<MapLayoutData> Turn(string name, float rotation) => data => Prop(data, name).rotation = rotation;

        private static MapLayout Changed(params Action<MapLayoutData>[] changes)
        {
            var data = LoadingDockLayoutFile.LoadData();
            foreach (var change in changes)
            {
                change(data);
            }

            return new MapLayout(data);
        }

        private static MapPropData Prop(MapLayoutData data, string name) => data.props.Single(prop => prop.name == name);

        private static Prop Prop(MapLayout layout, string name) => layout.Props.Single(prop => prop.Name == name);

        private static IEnumerable<string> Named(List<string> problems, string name) =>
            problems.Where(problem => problem.Contains(name));

        private static IEnumerable<string> Pair(List<string> problems, string a, string b) =>
            problems.Where(problem => problem.Contains(a) && problem.Contains(b));

        private static void AssertReported(List<string> problems, params string[] parts)
        {
            Assert.That(problems.Any(problem => parts.All(problem.Contains)), Is.True,
                $"[{string.Join(", ", parts)}]를 담은 문제가 없다. 받은 문제:\n{string.Join("\n", problems)}");
        }
    }
}
