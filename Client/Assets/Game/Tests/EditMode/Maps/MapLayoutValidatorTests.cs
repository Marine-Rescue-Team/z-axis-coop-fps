using System;
using System.Collections.Generic;
using System.Linq;
using Game.Maps.Editor;
using NUnit.Framework;

namespace Game.Maps.Tests
{
    /// <summary>
    /// 검사 규칙마다 실패 사례(#204): 배치 파일 사본을 하나만 고쳐 그 규칙이 문제를 알아보는지 본다.
    /// 규칙이 고장 나 늘 빈 목록을 돌려주면 이 테스트들이 실패한다. 지금 파일이 규칙을 지키는지는 LoadingDockLayoutTests가 본다.
    /// </summary>
    public class MapLayoutValidatorTests
    {
        [Test]
        public void InsideMap_ReportsPropPastSouthWall()
        {
            var layout = Changed(data => Prop(data, "Gift Box 7").area.maxY = 36f);

            AssertReported(MapLayoutValidator.CheckInsideMap(layout), "Gift Box 7", "밖");
        }

        [Test]
        public void RespawnZone_ReportsGate_Prop_Trunk_AndRamp()
        {
            AssertReported(MapLayoutValidator.CheckGateAndRespawnZone(Changed(data => data.respawnZone.minX = 1f)),
                "부활 구역", "거점");

            var crate = Changed(data => Prop(data, "Wooden Crate 3").area = new MapRectData(3f, 9f, 5f, 11f));
            AssertReported(MapLayoutValidator.CheckGateAndRespawnZone(crate), "Wooden Crate 3", "부활 구역");

            // 잎 영역은 그대로 두고 줄기만 굵게: 실제 콜라이더(줄기)로도 본다.
            var trunk = Changed(data => data.treeTrunkDiameter = 20f);
            AssertReported(MapLayoutValidator.CheckGateAndRespawnZone(trunk), "트리 줄기", "부활 구역");

            var onRamp = Changed(data => data.respawnZone = new MapRectData(22f, 14f, 26f, 18f));
            AssertReported(MapLayoutValidator.CheckGateAndRespawnZone(onRamp), "부활 구역", "계단 위");
        }

        [Test]
        public void PropOverlaps_ReportRailing_Ramp_Gate_AndTree()
        {
            var railing = Changed(data => Prop(data, "Gift Box 1").area.maxY = 12f);
            AssertReported(MapLayoutValidator.CheckPropOverlaps(railing), "Gift Box 1", "Railing y12.1", "겹친다");

            var ramp = Changed(data => Prop(data, "Wooden Crate 3").area = new MapRectData(20f, 13.4f, 22.4f, 15.8f));
            AssertReported(MapLayoutValidator.CheckPropOverlaps(ramp), "Wooden Crate 3", "Center Stairs 2F-1F", "위에 있다");

            var gate = Changed(data => Prop(data, "Wooden Crate 1 (Large)").area = new MapRectData(1f, 6.5f, 1.5f, 7f));
            AssertReported(MapLayoutValidator.CheckPropOverlaps(gate), "Wooden Crate 1 (Large)", "거점");

            var tree = Changed(data => Prop(data, "Wooden Crate 1 (Large)").area = new MapRectData(3f, 1f, 5f, 3f));
            AssertReported(MapLayoutValidator.CheckPropOverlaps(tree), "Wooden Crate 1 (Large)", "트리", "겹친다");
            AssertReported(MapLayoutValidator.CheckPropOverlaps(tree), "Wooden Crate 1 (Large)", "트리 줄기");
        }

        [Test]
        public void RailingInsideStairs_IsReported()
        {
            var layout = Changed(data => Railing(data, "Railing y21.8").area.minY = 21.6f);

            AssertReported(MapLayoutValidator.CheckRailingsOutsideRamps(layout), "Railing y21.8", "Center Stairs 2F-1F",
                "폭을 줄인다");
        }

        [Test]
        public void EntranceSpawnCircle_ReportsConveyorAndEntranceWalls()
        {
            var layout = Changed(data => data.entranceSpawnSpread = 3f);
            var problems = MapLayoutValidator.CheckEntranceSpawnCircle(layout);

            AssertReported(problems, "컨베이어");
            AssertReported(problems, "입구 1", "양옆 벽");
        }

        [Test]
        public void IcicleMarkAwayFromBeams_IsReported()
        {
            var layout = Changed(data => data.icicleMarks[0] = new MapRectData(44f, 15.6f, 46f, 20.4f));

            AssertReported(MapLayoutValidator.CheckIcicleMarks(layout), "Icicle Mark 1", "0개");
        }

        [Test]
        public void PropAcrossFloorEdge_IsReported_ButThinPropAtEdgeIsNot()
        {
            var straddle = Changed(data => Prop(data, "Gift Box 5").area = new MapRectData(27f, 22.75f, 30.4f, 24.65f));
            AssertReported(MapLayoutValidator.CheckPropsOnSingleFloor(straddle), "Gift Box 5", "층 경계");

            // 2F 끝(x 21, 계단 시작)에 붙은 가장 얇은 물체(MinPropSize): 계단과 맞닿기만 해서 걸친 것이 아니다.
            var thin = Changed(data => Prop(data, "Wooden Crate 3").area =
                new MapRectData(21f - MapLayoutValidator.MinPropSize, 13.4f, 21f, 15.8f));
            Assert.That(MapLayoutValidator.CheckPropsOnSingleFloor(thin).Where(problem => problem.Contains("Wooden Crate 3")),
                Is.Empty);
        }

        [Test]
        public void IcePillarThatIsNotSquare_IsReported()
        {
            var layout = Changed(data => Prop(data, "Ice Pillar 1").area.maxX += 0.5f);

            AssertReported(MapLayoutValidator.CheckIcePillarsAreRound(layout), "Ice Pillar 1", "정사각형");
        }

        [Test]
        public void RampThatDoesNotMeetItsLowerFloor_IsReported()
        {
            var layout = Changed(data => Ramp(data, "Stairs 1.5F-1F").low = 0.5f);

            AssertReported(MapLayoutValidator.CheckRamps(layout), "Stairs 1.5F-1F", "낮은 쪽 끝");
        }

        [Test]
        public void GantryPillarShortOfBeam_IsReported()
        {
            var layout = Changed(data => Prop(data, "Gantry Pillar A North").height = 15f);

            AssertReported(MapLayoutValidator.CheckGantryPillars(layout), "Gantry Pillar A North", "갠트리 상단");
        }

        [Test]
        public void RailingNotStandingOnFloor_IsReported()
        {
            var floating = Changed(data => Railing(data, "Railing y25").bottom = 6f);
            AssertReported(MapLayoutValidator.CheckRailingsStandOnFloor(floating), "Railing y25", "bottom");

            // 2F 덩어리 끝(x 28.5)을 넘어 1F까지 뻗은 난간.
            var straddle = Changed(data => Railing(data, "Railing y21.8").area.maxX = 30f);
            AssertReported(MapLayoutValidator.CheckRailingsStandOnFloor(straddle), "Railing y21.8", "층 경계");
        }

        [Test]
        public void NullOptionalLists_AreEmpty_AndNullRequiredLists_AreReported()
        {
            var data = MapTestLayout.LoadData();
            data.ramps = null;
            data.railings = null;
            data.gantryBeams = null;
            data.icicleMarks = null;
            data.props = null;

            Assert.DoesNotThrow(() => MapLayoutValidator.Validate(data));
            Assert.DoesNotThrow(() => new MapLayout(data));

            data.floors = null;
            data.entrances = null;
            List<string> problems = null;
            Assert.DoesNotThrow(() => problems = MapLayoutValidator.Validate(data));
            AssertReported(problems, "floors");
            AssertReported(problems, "entrances");
            Assert.Throws<ArgumentException>(() => new MapLayout(data));
        }

        [Test]
        public void NamesThatClashWithBuilderObjects_OrContainSlash_AreReported()
        {
            var data = MapTestLayout.LoadData();
            Prop(data, "Wooden Crate 2").name = MapObjectNames.RevivePoint;
            Prop(data, "Wooden Crate 3").name = "Center Stairs 2F-1F Step 03";
            Prop(data, "Wooden Crate 4").name = "Crate/4";
            Railing(data, "Railing y25").name = "Wall East 2";
            Railing(data, "Railing x5.3").name = "Stairs 2F-1.5F Ramp Collider";

            var problems = MapLayoutValidator.CheckStructure(data);

            AssertReported(problems, "'RevivePoint'", "빌더");
            AssertReported(problems, "Center Stairs 2F-1F Step 03", "계단");
            AssertReported(problems, "Crate/4", "'/'");
            AssertReported(problems, "'Wall East 2'", "빌더");
            AssertReported(problems, "Stairs 2F-1.5F Ramp Collider", "계단");
        }

        [Test]
        public void BuilderNames_ComeFromTheSharedList()
        {
            // 검증기가 막는 이름이 빌더가 실제로 짓는 이름과 같은 원천(MapObjectNames)인지 본다.
            var ramps = new[] { "A" };
            foreach (var name in new[]
                     {
                         MapObjectNames.Ground, MapObjectNames.GateBase, MapObjectNames.Crates, MapObjectNames.TreeTrunk,
                         MapObjectNames.Entrance(1), MapObjectNames.EntranceMarker(2), MapObjectNames.EntranceAlcoveFloor(1),
                         MapObjectNames.WallEast(3), MapObjectNames.GantryBeam(0), MapObjectNames.IcicleMark(4),
                         MapObjectNames.TreeModel, MapObjectNames.CranePlatform(0), MapObjectNames.RampSupport("A"), MapObjectNames.RampStep("A", 12),
                         MapObjectNames.RampCollider("A"), MapObjectNames.ConveyorPanel("Belt"), MapObjectNames.ConveyorPanel("Belt") + " Bar",
                     })
            {
                Assert.That(MapObjectNames.FindClash(name, ramps), Is.Not.Null, name);
            }

            Assert.That(MapObjectNames.FindClash("Wooden Crate 1", ramps), Is.Null);
        }

        [Test]
        public void ConveyorPanel_BuriedInACrate_IsReportedForTheConveyor()
        {
            var plain = Changed(data => { });
            var conveyor = plain.Props.First(prop => prop.Kind == PropKind.Conveyor);
            var panel = plain.ConveyorPanel(conveyor);
            var layout = Changed(data => data.props = data.props.Append(new MapPropData
            {
                name = "Test Crate", kind = nameof(PropKind.WoodenCrate), height = 1f,
                area = new MapRectData(panel.CenterX - 0.05f, panel.CenterY - 0.05f, panel.CenterX + 0.05f, panel.CenterY + 0.05f),
            }).ToArray());

            Assert.That(MapLayoutValidator.CheckPropOverlaps(plain), Is.Empty);
            Assert.That(MapLayoutValidator.CheckPropOverlaps(layout),
                Has.Some.Contains(MapObjectNames.ConveyorPanel(conveyor.Name)));
        }

        [TestCase(0f, false)]
        [TestCase(180f, false)]
        [TestCase(45f, false)]
        [TestCase(90f, true)]
        public void Conveyor_ThatPushesSideways_IsReported(float rotation, bool reported)
        {
            var layout = Changed(data => data.props.First(prop => prop.kind == nameof(PropKind.Conveyor)).rotation = rotation);

            Assert.That(MapLayoutValidator.CheckPropRotations(layout), reported ? Is.Not.Empty : Is.Empty);
        }

        private static MapLayout Changed(Action<MapLayoutData> change)
        {
            var data = MapTestLayout.LoadData();
            change(data);
            return new MapLayout(data);
        }

        private static MapPropData Prop(MapLayoutData data, string name) => data.props.Single(prop => prop.name == name);

        private static MapRailingData Railing(MapLayoutData data, string name) =>
            data.railings.Single(railing => railing.name == name);

        private static MapRampData Ramp(MapLayoutData data, string name) => data.ramps.Single(ramp => ramp.name == name);

        private static void AssertReported(List<string> problems, params string[] parts)
        {
            Assert.That(problems.Any(problem => parts.All(problem.Contains)), Is.True,
                $"[{string.Join(", ", parts)}]를 담은 문제가 없다. 받은 문제:\n{string.Join("\n", problems)}");
        }
    }
}
