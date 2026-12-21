using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Game.Maps.Editor;
using NUnit.Framework;

namespace Game.Maps.Tests
{
    /// <summary>
    /// 맵 배치 데이터 파일(#204): 읽고 쓰기를 되풀이해도 값이 흔들리지 않고, 잘못된 파일은 알아볼 수 있는 오류를 낸다.
    /// </summary>
    public class MapLayoutDataTests
    {
        // 지금 파일(버전 2)의 version 줄.
        private const string VersionLine = "\"version\": 2,";

        [Test]
        public void File_IsWrittenInTheSameFormItIsSavedIn()
        {
            // 편집기(#205)가 읽고 그대로 저장해도 글자 하나 바뀌지 않는다.
            var text = File.ReadAllText(LoadingDockLayoutFile.AssetPath).Replace("\r\n", "\n");

            Assert.That(MapLayoutJson.ToJson(MapLayoutJson.Parse(text)), Is.EqualTo(text));
        }

        [Test]
        public void ReadWriteRead_KeepsEveryValueBitForBit()
        {
            var first = LoadingDockLayoutFile.LoadData();
            var second = MapLayoutJson.Parse(MapLayoutJson.ToJson(first));

            AssertSameValues(first, second, "data");
        }

        [Test]
        public void FloatsWithoutShortDecimal_SurviveRoundTrip()
        {
            // 짧은 소수로 쓸 수 없는 float(계산 결과)도 같은 비트로 되읽힌다.
            var values = new[] { 1f / 3f, 0.1f + 0.2f, 1e-7f, -123.456f, 24.1f + 1.9f * 0.5f, 12345.678f, 0.15f };
            foreach (var value in values)
            {
                var data = new MapLayoutData { version = MapLayoutJson.CurrentVersion, width = value };

                var read = MapLayoutJson.Parse(MapLayoutJson.ToJson(data)).width;

                Assert.That(BitConverter.SingleToInt32Bits(read), Is.EqualTo(BitConverter.SingleToInt32Bits(value)),
                    $"{value:R} → {read:R}");
            }
        }

        [Test]
        public void Parse_RejectsOtherVersion()
        {
            var text = Versioned("\"version\": 3,");

            var error = Assert.Throws<FormatException>(() => MapLayoutJson.Parse(text));
            Assert.That(error.Message, Does.Contain("버전 3"));
        }

        [Test]
        public void Parse_RejectsMissingVersion()
        {
            var text = Versioned("");

            var error = Assert.Throws<FormatException>(() => MapLayoutJson.Parse(text));
            Assert.That(error.Message, Does.Contain("version이 없다"));
        }

        [Test]
        public void Parse_RejectsTextThatIsNotJson()
        {
            Assert.Throws<FormatException>(() => MapLayoutJson.Parse("하역장"));
            Assert.Throws<FormatException>(() => MapLayoutJson.Parse(""));
        }

        [Test]
        public void Parse_RejectsVersionZeroOrNotInteger_WithTheValue()
        {
            var zero = Assert.Throws<FormatException>(() => MapLayoutJson.Parse(Versioned("\"version\": 0,")));
            Assert.That(zero.Message, Does.Contain("버전 0"));

            var text = Assert.Throws<FormatException>(() => MapLayoutJson.Parse(Versioned("\"version\": \"2\",")));
            Assert.That(text.Message, Does.Contain("version").And.Contain("\"2\"").And.Contain("정수가 아니다"));
        }

        /// <summary>버전 1 파일(회전 없음)은 모든 물체를 돌리지 않은 것으로 올려 읽고, 쓰면 지금 파일과 글자 하나 다르지 않다.</summary>
        [Test]
        public void Version1File_IsReadWithZeroRotation_AndWrittenAsCurrentVersion()
        {
            var current = FileText();
            var old = RemoveRotations(Versioned("\"version\": 1,"));
            Assert.That(old, Does.Not.Contain("rotation"));

            var data = MapLayoutJson.Parse(old);

            Assert.That(data.version, Is.EqualTo(MapLayoutJson.CurrentVersion));
            Assert.That(data.props.Select(prop => prop.rotation), Is.All.EqualTo(0f));
            Assert.That(MapLayoutJson.ToJson(data), Is.EqualTo(current));
        }

        [Test]
        public void Version1File_DoesNotUseARotationKey()
        {
            var text = Versioned("\"version\": 1,");
            var first = FirstRotation(text);
            text = text.Remove(first.Index, first.Length).Insert(first.Index, ",\n            \"rotation\": 45\n");

            Assert.That(MapLayoutJson.Parse(text).props[0].rotation, Is.EqualTo(0f));
            // 같은 글이 버전 2면 45도로 읽힌다(위 검사가 키를 못 찾아 그냥 통과한 것이 아니다).
            Assert.That(MapLayoutJson.Parse(text.Replace("\"version\": 1,", VersionLine)).props[0].rotation, Is.EqualTo(45f));
        }

        [Test]
        public void Version2File_RequiresRotation()
        {
            var text = FileText();
            var first = FirstRotation(text);
            text = text.Remove(first.Index, first.Length).Insert(first.Index, "\n");

            var error = Assert.Throws<FormatException>(() => MapLayoutJson.Parse(text));
            Assert.That(error.Message, Does.Contain("props[0].rotation가 없다"));
        }

        [Test]
        public void ToJson_AlwaysWritesCurrentVersion_WithoutChangingTheData()
        {
            var data = LoadingDockLayoutFile.LoadData();
            data.version = 1;

            var json = MapLayoutJson.ToJson(data);

            Assert.That(json, Does.Contain(VersionLine));
            Assert.That(data.version, Is.EqualTo(1));
        }

        [Test]
        public void Rotation_SurvivesRoundTrip()
        {
            var data = LoadingDockLayoutFile.LoadData();
            Prop(data, "Wooden Crate 2").rotation = 33.3f;
            Prop(data, "Conveyor A").rotation = 1f / 3f;

            var read = MapLayoutJson.Parse(MapLayoutJson.ToJson(data));

            AssertSameValues(data, read, "data");
            Assert.That(Prop(read, "Wooden Crate 2").rotation, Is.EqualTo(33.3f));
        }

        /// <summary>0이 정당한 값이라도 키가 빠지면 0으로 읽지 않고 빠진 키를 경로로 알려 준다.</summary>
        [Test]
        public void Parse_ReportsEveryMissingKeyByPath()
        {
            var text = FileText();
            text = RemoveBlock(text, "gate", '{', '}');
            text = RemoveBlock(text, "entrances", '[', ']');
            text = RemoveLine(text, "    \"wallHeight\": ");
            text = RemoveLine(text, "    \"entranceSpawnSpread\": ");
            // 배열 원소와 그 안 객체의 키: 첫 층 덩어리의 name, 첫 물체 영역의 minY.
            text = RemoveLine(text, "            \"name\": \"2F Upper Band\",");
            var firstMinY = Regex.Match(text, "\"props\": \\[.*?(                \"minY\": [^\n]*\n)", RegexOptions.Singleline);
            Assert.That(firstMinY.Success, Is.True);
            text = text.Remove(firstMinY.Groups[1].Index, firstMinY.Groups[1].Length);

            var error = Assert.Throws<FormatException>(() => MapLayoutJson.Parse(text));

            foreach (var path in new[]
                     {
                         "gate가 없다", "entrances가 없다", "wallHeight가 없다", "entranceSpawnSpread가 없다",
                         "floors[0].name가 없다", "props[0].area.minY가 없다",
                     })
            {
                Assert.That(error.Message, Does.Contain(path));
            }
        }

        /// <summary>형이 틀린 값은 JsonUtility의 ArgumentException이 아니라 FormatException으로, 파일 경로를 붙여 알려 준다.</summary>
        [Test]
        public void Parse_ReportsWrongTypes_AsFormatException_WithFilePathFromLoader()
        {
            var text = FileText().Replace("\"width\": 60,", "\"width\": \"abc\",")
                .Replace("\"floors\": [", "\"floors\": {\"x\": [");
            text = Regex.Replace(text, "(\"floors\": \\{\"x\": \\[.*?\n    \\])", "$1}", RegexOptions.Singleline);

            var error = Assert.Throws<FormatException>(() => MapLayoutJson.Parse(text));
            Assert.That(error.Message, Does.Contain("width").And.Contain("abc"));
            Assert.That(error.Message, Does.Contain("floors").And.Contain("배열"));

            var loaded = Assert.Throws<InvalidOperationException>(() => LoadingDockLayoutFile.ParseText(text));
            Assert.That(loaded.Message, Does.StartWith(LoadingDockLayoutFile.AssetPath));
            Assert.That(loaded.InnerException, Is.InstanceOf<FormatException>());
        }

        [Test]
        public void Parse_ReportsBrokenJsonWithLine()
        {
            var error = Assert.Throws<FormatException>(() => MapLayoutJson.Parse(FileText().Replace("\"depth\": 35,", "\"depth\" 35,")));
            Assert.That(error.Message, Does.Contain("4번째 줄"));
        }

        [Test]
        public void OverlappingProps_AreReportedWithBothNames()
        {
            var data = LoadingDockLayoutFile.LoadData();
            var moved = Prop(data, "Gift Box 2");
            var target = Prop(data, "Gift Box 6");
            moved.area = new MapRectData(target.area.minX + 0.5f, target.area.minY + 0.5f, target.area.maxX + 0.5f,
                target.area.maxY + 0.5f);

            var problems = MapLayoutValidator.Validate(data);

            AssertReported(problems, "Gift Box 2", "Gift Box 6", "겹친다");
        }

        [Test]
        public void SteepRamp_LowRailing_NarrowGap_AreReported()
        {
            var data = LoadingDockLayoutFile.LoadData();
            // 가운데 계단의 진행을 4.2m(평면도 원래 값, 약 56도)로 되돌린다.
            var center = data.ramps.Single(ramp => ramp.name == "Center Stairs 2F-1F");
            center.area = new MapRectData(center.area.minX, center.area.minY, center.area.minX + 4.2f, center.area.maxY);
            // 난간 하나를 엠버가 넘을 수 있는 1.2m로 낮춘다.
            var railing = data.railings.Single(item => item.name == "Railing y12.1");
            railing.top = railing.bottom + 1.2f;
            // 나무상자 5를 나무상자 4에서 1.6m 띄운다(#54에서 고치기 전 값).
            var crate4 = Prop(data, "Wooden Crate 4");
            var crate5 = Prop(data, "Wooden Crate 5");
            var width = crate5.area.maxX - crate5.area.minX;
            crate5.area.minX = crate4.area.maxX + 1.6f;
            crate5.area.maxX = crate5.area.minX + width;

            var problems = MapLayoutValidator.Validate(data);

            AssertReported(problems, center.name, "경사");
            AssertReported(problems, railing.name, "높이");
            AssertReported(problems, "Wooden Crate 4", "Wooden Crate 5", "틈");
        }

        [Test]
        public void UnknownKind_DuplicateName_AndEntranceNumbering_AreReported()
        {
            var data = LoadingDockLayoutFile.LoadData();
            data.props[0].kind = "Barrel";
            data.props[1].name = data.props[2].name;
            var problems = MapLayoutValidator.CheckStructure(data);

            AssertReported(problems, "Barrel");
            AssertReported(problems, data.props[2].name, "겹친다");

            data = LoadingDockLayoutFile.LoadData();
            data.entrances[1].number = 5;
            AssertReported(MapLayoutValidator.Validate(data), "입구 번호");
        }

        /// <summary>한 메시지 안에 parts가 모두 들어 있는 문제가 있다.</summary>
        private static void AssertReported(List<string> problems, params string[] parts)
        {
            Assert.That(problems.Any(problem => parts.All(problem.Contains)), Is.True,
                $"[{string.Join(", ", parts)}]를 담은 문제가 없다. 받은 문제:\n{string.Join("\n", problems)}");
        }

        /// <summary>target으로 시작하는 줄을 지운다.</summary>
        private static string RemoveLine(string text, string target)
        {
            var removed = Regex.Replace(text, "^" + Regex.Escape(target) + ".*\n", "", RegexOptions.Multiline);
            Assert.That(removed, Is.Not.EqualTo(text), target);
            return removed;
        }

        private static string FileText()
        {
            return File.ReadAllText(LoadingDockLayoutFile.AssetPath).Replace("\r\n", "\n");
        }

        /// <summary>파일의 version 줄을 line으로 바꾼 글. 파일에 version 줄이 없으면 실패한다.</summary>
        private static string Versioned(string line)
        {
            var text = FileText();
            Assert.That(text, Does.Contain(VersionLine));
            return text.Replace(VersionLine, line);
        }

        /// <summary>물체의 rotation 줄(앞 줄 끝의 쉼표 포함)을 모두 지운다.</summary>
        private static string RemoveRotations(string text)
        {
            return Regex.Replace(text, ",\n            \"rotation\": [^\n]*\n", "\n");
        }

        private static Match FirstRotation(string text)
        {
            var match = Regex.Match(text, ",\n            \"rotation\": [^\n]*\n");
            Assert.That(match.Success, Is.True);
            return match;
        }

        private static MapPropData Prop(MapLayoutData data, string name)
        {
            return data.props.Single(prop => prop.name == name);
        }

        /// <summary>최상위 키 하나("key": { ... } 또는 [ ... ])를 통째로 지운다. 최상위 값은 들여쓰기 4칸이다.</summary>
        private static string RemoveBlock(string text, string key, char open, char close)
        {
            var pattern = $"^    \"{key}\": \\{open}.*?^    \\{close},?\n";
            var removed = Regex.Replace(text, pattern, "", RegexOptions.Multiline | RegexOptions.Singleline);
            Assert.That(removed, Is.Not.EqualTo(text), key);
            return removed;
        }

        /// <summary>두 데이터의 모든 공개 필드(중첩 객체와 배열 포함)가 같다. float는 비트 단위로 비교한다.</summary>
        private static void AssertSameValues(object expected, object actual, string path)
        {
            if (expected == null || actual == null)
            {
                Assert.That(actual, Is.EqualTo(expected), path);
                return;
            }

            switch (expected)
            {
                case float value:
                    Assert.That(BitConverter.SingleToInt32Bits((float)actual), Is.EqualTo(BitConverter.SingleToInt32Bits(value)),
                        path);
                    return;
                case string _:
                case int _:
                case bool _:
                    Assert.That(actual, Is.EqualTo(expected), path);
                    return;
                case IList list:
                    var other = (IList)actual;
                    Assert.That(other.Count, Is.EqualTo(list.Count), path);
                    for (var i = 0; i < list.Count; i++)
                    {
                        AssertSameValues(list[i], other[i], $"{path}[{i}]");
                    }

                    return;
            }

            foreach (var field in expected.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                AssertSameValues(field.GetValue(expected), field.GetValue(actual), $"{path}.{field.Name}");
            }
        }
    }
}
