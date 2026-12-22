using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace Game.Maps
{
    /// <summary>배치 파일 필드가 생긴 파일 형식 버전. 그보다 앞 버전 파일에는 키가 없어도 되고, 읽으면 기본값이 된다.</summary>
    [AttributeUsage(AttributeTargets.Field)]
    internal sealed class MapLayoutSinceVersionAttribute : Attribute
    {
        public MapLayoutSinceVersionAttribute(int version)
        {
            Version = version;
        }

        public int Version { get; }
    }

    /// <summary>
    /// JSON 원문의 모양 검사. JsonUtility는 빠진 키를 0이나 빈 값으로 채우고 형이 틀려도 알려 주지 않으므로,
    /// 읽기 전에 원문을 직접 훑어 DTO의 필드마다 키가 있고 형(수, 정수, 참거짓, 문자열, 객체, 배열)이 맞는지 본다.
    /// 배치 파일의 필드는 모두 필수다(0이 정당한 값도 있어 값만으로는 빠졌는지 알 수 없다).
    /// </summary>
    internal static class MapLayoutJsonShape
    {
        private enum ScalarKind
        {
            String,
            Number,
            Bool,
            Null,
        }

        private sealed class Scalar
        {
            public readonly ScalarKind Kind;
            public readonly string Text;

            public Scalar(ScalarKind kind, string text)
            {
                Kind = kind;
                Text = text;
            }
        }

        /// <summary>원문을 나무(객체 = Dictionary, 배열 = List, 나머지 = Scalar)로 읽는다. 문법이 틀리면 FormatException.</summary>
        public static object Read(string json)
        {
            var reader = new Reader(json);
            reader.SkipSpace();
            var root = reader.ReadValue();
            reader.SkipSpace();
            if (!reader.AtEnd)
            {
                throw reader.Error("JSON 값 뒤에 다른 글자가 있다");
            }

            return root;
        }

        /// <summary>
        /// 최상위 version을 읽는다. 없거나 정수가 아니면 FormatException(값을 알려 준다).
        /// </summary>
        public static int ReadVersion(object root)
        {
            if (!(root is Dictionary<string, object> top))
            {
                throw new FormatException("맵 배치 파일의 최상위가 JSON 객체({ ... })가 아니다.");
            }

            if (!top.TryGetValue("version", out var node))
            {
                throw new FormatException("맵 배치 파일에 version이 없다.");
            }

            if (!(node is Scalar scalar) || scalar.Kind != ScalarKind.Number
                || !int.TryParse(scalar.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var version))
            {
                throw new FormatException($"맵 배치 파일의 version 값 {Describe(node)}이 정수가 아니다.");
            }

            return version;
        }

        /// <summary>
        /// type의 공개 필드마다 키가 있고 형이 맞는지 본다. 문제마다 경로(예: floors[2].area.maxY)를 담는다.
        /// version은 파일의 버전이다. 그보다 뒤 버전에 생긴 필드(MapLayoutSinceVersion)는 없어도 된다(기본값으로 읽는다).
        /// </summary>
        public static List<string> Check(object root, Type type, int version)
        {
            var problems = new List<string>();
            Check(root, type, "", version, problems);
            return problems;
        }

        private static void Check(object node, Type type, string path, int version, List<string> problems)
        {
            var label = path.Length == 0 ? "최상위" : path;
            if (type == typeof(float) || type == typeof(int))
            {
                var isNumber = node is Scalar number && number.Kind == ScalarKind.Number;
                if (!isNumber)
                {
                    problems.Add($"{label}: 수여야 하는데 {Describe(node)}이다.");
                }
                else if (type == typeof(int) && !int.TryParse(((Scalar)node).Text, NumberStyles.AllowLeadingSign,
                             CultureInfo.InvariantCulture, out _))
                {
                    problems.Add($"{label}: 정수여야 하는데 {Describe(node)}이다.");
                }

                return;
            }

            if (type == typeof(bool))
            {
                if (!(node is Scalar flag && flag.Kind == ScalarKind.Bool))
                {
                    problems.Add($"{label}: true나 false여야 하는데 {Describe(node)}이다.");
                }

                return;
            }

            if (type == typeof(string))
            {
                if (!(node is Scalar text && text.Kind == ScalarKind.String))
                {
                    problems.Add($"{label}: 문자열이어야 하는데 {Describe(node)}이다.");
                }

                return;
            }

            if (type.IsArray)
            {
                if (!(node is List<object> items))
                {
                    problems.Add($"{label}: 배열([ ... ])이어야 하는데 {Describe(node)}이다.");
                    return;
                }

                for (var i = 0; i < items.Count; i++)
                {
                    Check(items[i], type.GetElementType(), $"{path}[{i}]", version, problems);
                }

                return;
            }

            if (!(node is Dictionary<string, object> fields))
            {
                problems.Add($"{label}: 객체({{ ... }})여야 하는데 {Describe(node)}이다.");
                return;
            }

            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var since = field.GetCustomAttribute<MapLayoutSinceVersionAttribute>();
                if (since != null && since.Version > version)
                {
                    // 이 버전의 파일에는 아직 없던 필드라 키가 없어도 된다. 값을 어떻게 올려 읽을지는 MapLayoutJson.Parse가 정한다.
                    continue;
                }

                var child = path.Length == 0 ? field.Name : $"{path}.{field.Name}";
                if (!fields.TryGetValue(field.Name, out var value))
                {
                    problems.Add($"{child}가 없다.");
                    continue;
                }

                Check(value, field.FieldType, child, version, problems);
            }
        }

        private static string Describe(object node)
        {
            switch (node)
            {
                case Dictionary<string, object> _:
                    return "객체";
                case List<object> _:
                    return "배열";
                case Scalar scalar when scalar.Kind == ScalarKind.String:
                    return $"문자열 \"{scalar.Text}\"";
                case Scalar scalar:
                    return scalar.Text;
                default:
                    return "알 수 없는 값";
            }
        }

        /// <summary>JSON 문법만 따르는 작은 읽개(RFC 8259). 값은 해석하지 않고 원문 그대로 둔다.</summary>
        private sealed class Reader
        {
            private readonly string text;
            private int position;

            public Reader(string text)
            {
                this.text = text;
            }

            public bool AtEnd => position >= text.Length;

            public FormatException Error(string message)
            {
                var line = 1;
                for (var i = 0; i < position && i < text.Length; i++)
                {
                    if (text[i] == '\n')
                    {
                        line++;
                    }
                }

                return new FormatException($"맵 배치 파일을 JSON으로 읽지 못했다. {line}번째 줄: {message}.");
            }

            public void SkipSpace()
            {
                while (!AtEnd && (text[position] == ' ' || text[position] == '\t' || text[position] == '\n'
                    || text[position] == '\r'))
                {
                    position++;
                }
            }

            public object ReadValue()
            {
                if (AtEnd)
                {
                    throw Error("값이 와야 하는데 글이 끝났다");
                }

                var c = text[position];
                switch (c)
                {
                    case '{':
                        return ReadObject();
                    case '[':
                        return ReadArray();
                    case '"':
                        return new Scalar(ScalarKind.String, ReadString());
                    case 't':
                        Expect("true");
                        return new Scalar(ScalarKind.Bool, "true");
                    case 'f':
                        Expect("false");
                        return new Scalar(ScalarKind.Bool, "false");
                    case 'n':
                        Expect("null");
                        return new Scalar(ScalarKind.Null, "null");
                }

                if (c == '-' || (c >= '0' && c <= '9'))
                {
                    return new Scalar(ScalarKind.Number, ReadNumber());
                }

                throw Error($"알 수 없는 글자 '{c}'");
            }

            private Dictionary<string, object> ReadObject()
            {
                var result = new Dictionary<string, object>();
                position++;
                SkipSpace();
                if (!AtEnd && text[position] == '}')
                {
                    position++;
                    return result;
                }

                while (true)
                {
                    SkipSpace();
                    if (AtEnd || text[position] != '"')
                    {
                        throw Error("키(\"이름\")가 와야 한다");
                    }

                    var key = ReadString();
                    SkipSpace();
                    Take(':');
                    SkipSpace();
                    result[key] = ReadValue();
                    SkipSpace();
                    if (!AtEnd && text[position] == ',')
                    {
                        position++;
                        continue;
                    }

                    Take('}');
                    return result;
                }
            }

            private List<object> ReadArray()
            {
                var result = new List<object>();
                position++;
                SkipSpace();
                if (!AtEnd && text[position] == ']')
                {
                    position++;
                    return result;
                }

                while (true)
                {
                    SkipSpace();
                    result.Add(ReadValue());
                    SkipSpace();
                    if (!AtEnd && text[position] == ',')
                    {
                        position++;
                        continue;
                    }

                    Take(']');
                    return result;
                }
            }

            private string ReadString()
            {
                position++;
                var builder = new StringBuilder();
                while (true)
                {
                    if (AtEnd)
                    {
                        throw Error("문자열이 닫히지 않았다");
                    }

                    var c = text[position++];
                    if (c == '"')
                    {
                        return builder.ToString();
                    }

                    if (c != '\\')
                    {
                        builder.Append(c);
                        continue;
                    }

                    if (AtEnd)
                    {
                        throw Error("문자열이 닫히지 않았다");
                    }

                    var escape = text[position++];
                    switch (escape)
                    {
                        case '"':
                        case '\\':
                        case '/':
                            builder.Append(escape);
                            break;
                        case 'b':
                            builder.Append('\b');
                            break;
                        case 'f':
                            builder.Append('\f');
                            break;
                        case 'n':
                            builder.Append('\n');
                            break;
                        case 'r':
                            builder.Append('\r');
                            break;
                        case 't':
                            builder.Append('\t');
                            break;
                        case 'u':
                            if (position + 4 > text.Length || !int.TryParse(text.Substring(position, 4),
                                    NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                            {
                                throw Error("\\u 뒤에 16진수 네 자리가 와야 한다");
                            }

                            builder.Append((char)code);
                            position += 4;
                            break;
                        default:
                            throw Error($"알 수 없는 이스케이프 \\{escape}");
                    }
                }
            }

            private string ReadNumber()
            {
                var start = position;
                if (text[position] == '-')
                {
                    position++;
                }

                if (!Digits())
                {
                    throw Error("수에 숫자가 없다");
                }

                if (!AtEnd && text[position] == '.')
                {
                    position++;
                    if (!Digits())
                    {
                        throw Error("소수점 뒤에 숫자가 없다");
                    }
                }

                if (!AtEnd && (text[position] == 'e' || text[position] == 'E'))
                {
                    position++;
                    if (!AtEnd && (text[position] == '+' || text[position] == '-'))
                    {
                        position++;
                    }

                    if (!Digits())
                    {
                        throw Error("지수에 숫자가 없다");
                    }
                }

                return text.Substring(start, position - start);
            }

            private bool Digits()
            {
                var start = position;
                while (!AtEnd && text[position] >= '0' && text[position] <= '9')
                {
                    position++;
                }

                return position > start;
            }

            private void Expect(string word)
            {
                if (string.CompareOrdinal(text, position, word, 0, word.Length) != 0)
                {
                    throw Error($"'{word}'가 와야 한다");
                }

                position += word.Length;
            }

            private void Take(char c)
            {
                if (AtEnd || text[position] != c)
                {
                    throw Error($"'{c}'가 와야 한다");
                }

                position++;
            }
        }
    }
}
