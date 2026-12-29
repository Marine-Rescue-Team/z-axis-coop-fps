using System;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Game.Maps
{
    /// <summary>
    /// 맵 배치 데이터 파일(JSON) 읽기와 쓰기. 쓰기는 들여쓴 JSON이고, 읽고 다시 써도 같은 글자가 나온다(값이 흔들리지 않는다).
    /// 값이 맞는지(빈 영역, 겹침 등)는 MapLayoutValidator가 본다.
    /// </summary>
    public static class MapLayoutJson
    {
        /// <summary>
        /// 이 코드가 쓰는 파일 형식 버전. 버전 2에서 물체 회전(MapPropData.rotation),
        /// 버전 3에서 입구의 진입 경로(MapEntranceData.path)가 생겼다.
        /// </summary>
        public const int CurrentVersion = 3;

        /// <summary>읽을 수 있는 가장 오래된 버전. 그 사이 버전은 읽을 때 CurrentVersion으로 올린다.</summary>
        public const int OldestReadableVersion = 1;

        // 줄 끝의 float 값(소수점이나 지수가 있는 수). 정수 값(version, 입구 번호)과 문자열은 건드리지 않는다.
        private static readonly Regex FloatValue = new Regex(
            @"(?<=: )-?\d+(?:\.\d+(?:[eE][+-]?\d+)?|[eE][+-]?\d+)(?=,?$)", RegexOptions.Multiline);

        /// <summary>
        /// JSON을 읽는다. 다음이면 FormatException을 던지고 메시지에 무엇이 틀렸는지 적는다:
        /// JSON 문법이 틀림, version이 없거나 정수가 아니거나 OldestReadableVersion~CurrentVersion이 아님,
        /// 그 버전에 있어야 하는 필드의 키가 빠짐(모든 필드가 필수다), 값의 형이 틀림(예: 수 자리에 문자열).
        /// 옛 버전 파일은 지금 버전으로 올려 돌려준다(version 1: 물체 rotation이 모두 0, version 2까지: 진입 경로가 빔). 돌려받은 version은 항상 CurrentVersion이다.
        /// 값이 맞는지(빈 영역, 겹침 등)는 MapLayoutValidator가 본다.
        /// </summary>
        public static MapLayoutData Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new FormatException("맵 배치 파일이 비어 있다.");
            }

            var root = MapLayoutJsonShape.Read(json);
            var version = MapLayoutJsonShape.ReadVersion(root);
            if (version < OldestReadableVersion || version > CurrentVersion)
            {
                throw new FormatException($"맵 배치 파일 버전 {version}은 읽을 수 없다. "
                    + $"이 코드가 읽는 버전은 {OldestReadableVersion}~{CurrentVersion}이다.");
            }

            var problems = MapLayoutJsonShape.Check(root, typeof(MapLayoutData), version);
            if (problems.Count > 0)
            {
                throw new FormatException($"맵 배치 파일에 빠지거나 형이 틀린 값이 {problems.Count}개 있다.\n"
                    + string.Join("\n", problems));
            }

            MapLayoutData data;
            try
            {
                data = JsonUtility.FromJson<MapLayoutData>(json)
                    ?? throw new FormatException("맵 배치 파일을 JSON으로 읽지 못했다.");
            }
            catch (ArgumentException exception)
            {
                throw new FormatException($"맵 배치 파일을 JSON으로 읽지 못했다. {exception.Message}", exception);
            }

            Upgrade(data, version);
            return data;
        }

        /// <summary>
        /// 읽은 데이터를 지금 버전으로 올린다(Parse와 편집 세션이 같은 규칙을 쓴다). 버전 1에는 회전이 없었으므로
        /// 키가 잘못 들어 있어도 쓰지 않고 0으로 둔다(버전 2까지의 진입 경로도 같은 뜻으로 비운다). 회전은 0 이상 360 미만으로 접는다(구조 검사의 범위를 넘는 값은 그대로 두어
        /// MapLayoutValidator.CheckStructure가 알린다).
        /// </summary>
        internal static void Upgrade(MapLayoutData data, int version)
        {
            foreach (var entrance in data.entrances ?? Array.Empty<MapEntranceData>())
            {
                if (entrance != null && version < 3)
                {
                    entrance.path = Array.Empty<MapPointData>();
                }
            }

            foreach (var prop in data.props ?? Array.Empty<MapPropData>())
            {
                if (prop == null)
                {
                    continue;
                }

                if (version < 2)
                {
                    prop.rotation = 0f;
                }
                else if (Mathf.Abs(prop.rotation) <= MapLayoutValidator.MaxRotation)
                {
                    prop.rotation = MapFootprint.NormalizeRotation(prop.rotation);
                }
            }

            data.version = CurrentVersion;
        }

        /// <summary>
        /// 사람이 읽기 좋게 들여쓴 JSON. 줄바꿈은 LF이고 끝에 줄바꿈 하나를 붙인다. version은 data와 상관없이 CurrentVersion으로 쓴다
        /// (필드는 모두 지금 형식으로 쓰이므로 옛 버전 번호를 달면 틀린 파일이 된다).
        /// JsonUtility는 float를 double로 펼쳐 쓰므로(6.3 → 6.300000190734863), 같은 float로 되읽히는 가장 짧은 표기로 바꿔 쓴다.
        /// </summary>
        public static string ToJson(MapLayoutData data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            if (data.version != CurrentVersion)
            {
                // 넘겨받은 데이터는 바꾸지 않는다.
                data = JsonUtility.FromJson<MapLayoutData>(JsonUtility.ToJson(data));
                data.version = CurrentVersion;
            }

            var json = JsonUtility.ToJson(data, true).Replace("\r\n", "\n");
            return FloatValue.Replace(json, match =>
            {
                var value = (float)double.Parse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture);
                return value.ToString("R", CultureInfo.InvariantCulture);
            }) + "\n";
        }
    }
}
