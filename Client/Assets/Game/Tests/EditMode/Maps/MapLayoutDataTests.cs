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
            var text = FileText().Replace("\"version\": 1,", "\"version\": 2,");

            var error = Assert.Throws<FormatException>(() => MapLayoutJson.Parse(text));
            Assert.That(error.Message, Does.Contain("버전 2"));
        }

        [Test]
        public void Parse_RejectsMissingVersion()
        {
            var text = FileText().Replace("\"version\": 1,", "");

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
        public void MissingValues_AreReportedByName_AndLayoutIsNotBuilt()
        {
            var text = FileText();
            text = RemoveBlock(text, "gate", '{', '}');
            text = RemoveBlock(text, "entrances", '[', ']');
            text = Regex.Replace(text, "^    \"wallHeight\": .*\n", "", RegexOptions.Multiline);
            var data = MapLayoutJson.Parse(text);

            var problems = MapLayoutValidator.Validate(data);

            AssertReported(problems, "wallHeight");
            AssertReported(problems, "gate");
            AssertReported(problems, "entrances");
            Assert.Throws<ArgumentException>(() => new MapLayout(data));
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
            var center = data.ramps[0];
            center.area = new MapRectData(center.area.minX, center.area.minY, center.area.minX + 4.2f, center.area.maxY);
            // 난간 하나를 엠버가 넘을 수 있는 1.2m로 낮춘다.
            var railing = data.railings[0];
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

        private static string FileText()
        {
            return File.ReadAllText(LoadingDockLayoutFile.AssetPath).Replace("\r\n", "\n");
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
