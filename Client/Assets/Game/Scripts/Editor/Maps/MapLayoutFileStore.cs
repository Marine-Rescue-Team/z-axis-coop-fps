using System;
using System.IO;
using System.Text;
using UnityEditor;

namespace Game.Maps.Editor
{
    /// <summary>
    /// 맵 편집 창의 배치 파일 읽기·쓰기. 파일이 정본이고, 창은 세션(MapLayoutEditSession)의 글을 이 파일에 쓴다.
    /// 마지막으로 읽거나 쓴 글을 기억해, 파일이 밖에서(git pull, 다른 편집기) 바뀌었는지 알아본다.
    /// 줄 끝(CRLF/LF)만 다른 것은 바뀐 것으로 보지 않는다(git의 줄 끝 변환이나 편집기가 줄 끝만 바꾸는 일이 흔하다).
    /// 경로가 Assets 아래면 쓴 뒤 에셋을 다시 가져온다. 테스트는 Assets 밖 임시 경로를 쓴다.
    /// </summary>
    internal sealed class MapLayoutFileStore
    {
        // BOM 없는 UTF-8. 파일의 줄바꿈과 끝 줄바꿈은 MapLayoutJson.ToJson이 정한다.
        private static readonly Encoding FileEncoding = new UTF8Encoding(false);

        // 지워진 파일을 나타내는 표시(파일 내용과 겹치지 않게 글자가 아닌 값으로 시작한다).
        private const string MissingMarker = "\0missing";

        // 쓰는 중인 임시 파일의 꼬리. "~"로 끝나는 파일은 Unity가 가져오지 않는다.
        private const string SavingSuffix = ".saving~";

        private string acknowledged;

        public MapLayoutFileStore(string path)
        {
            Path = path ?? throw new ArgumentNullException(nameof(path));
        }

        /// <summary>프로젝트 폴더 기준 경로 또는 절대 경로.</summary>
        public string Path { get; }

        /// <summary>마지막으로 읽거나 쓴 파일 내용(줄 끝은 LF로 맞춘 것). 아직 없으면 null.</summary>
        public string KnownText { get; private set; }

        /// <summary>
        /// 파일을 읽어 새 세션을 만든다. 없거나, 잠겨 읽지 못하거나, 편집할 수 없는 배치(깨진 JSON, merge 충돌 표시 포함)면
        /// InvalidOperationException(이유는 메시지). 실패하면 기준 글을 바꾸지 않는다.
        /// </summary>
        public MapLayoutEditSession Open()
        {
            string text;
            try
            {
                text = File.ReadAllText(Path, FileEncoding);
            }
            catch (FileNotFoundException)
            {
                throw new InvalidOperationException($"배치 파일이 없다. {Path}");
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                throw new InvalidOperationException($"배치 파일을 읽지 못했다. {Path}: {exception.Message}", exception);
            }

            MapLayoutEditSession session;
            try
            {
                session = new MapLayoutEditSession(MapLayoutJson.Parse(text));
            }
            catch (Exception exception) when (exception is FormatException || exception is ArgumentException)
            {
                throw new InvalidOperationException($"{Path}: {exception.Message}", exception);
            }

            KnownText = Normalize(text);
            acknowledged = null;
            return session;
        }

        /// <summary>
        /// 세션의 저장할 글을 파일에 쓰고 세션에 저장했다고 알린다(MarkSaved). 문제가 있어도 쓴다.
        /// 옆에 임시 파일로 다 쓴 뒤 바꿔 끼우므로, 쓰다 실패해도(디스크, 잠김, 읽기 전용) 원래 파일은 그대로다.
        /// 실패하면 InvalidOperationException이고 세션은 저장 안 됨 상태 그대로다.
        /// </summary>
        public MapLayoutSaveText Save(MapLayoutEditSession session)
        {
            var text = session.CreateSaveText();
            var temporary = Path + SavingSuffix;
            try
            {
                var folder = System.IO.Path.GetDirectoryName(Path);
                if (!string.IsNullOrEmpty(folder))
                {
                    Directory.CreateDirectory(folder);
                }

                File.WriteAllText(temporary, text.Json, FileEncoding);
                if (File.Exists(Path))
                {
                    File.Replace(temporary, Path, null);
                }
                else
                {
                    File.Move(temporary, Path);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                TryDelete(temporary);
                throw new InvalidOperationException($"배치 파일에 쓰지 못했습니다. 파일은 그대로입니다. {Path}: {exception.Message}", exception);
            }

            KnownText = Normalize(text.Json);
            acknowledged = null;
            session.MarkSaved(text.Json);
            if (IsAssetPath(Path))
            {
                AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceUpdate);
            }

            return text;
        }

        /// <summary>
        /// 파일이 마지막으로 읽거나 쓴 뒤 밖에서 바뀌었다(지워진 것 포함). 아직 읽은 적이 없거나, 이미 알고 넘어간 변경(AcceptOutsideChange)이거나,
        /// 지금 잠겨 읽을 수 없으면 false다(읽을 수 있을 때 다시 본다).
        /// </summary>
        public bool ChangedOutside()
        {
            if (KnownText == null)
            {
                return false;
            }

            var current = Snapshot();
            return current != null && current != KnownText && current != acknowledged;
        }

        /// <summary>밖에서 바뀐 것을 알고도 지금 세션을 지키기로 했을 때: 지금 파일 상태(지워진 것 포함)를 다시 묻지 않는다.</summary>
        public void AcceptOutsideChange()
        {
            acknowledged = Snapshot() ?? acknowledged;
        }

        /// <summary>지금 파일 내용(줄 끝 LF). 지워졌으면 빈 글, 읽지 못하면 null. 세션을 "파일과 다름"으로 표시할 때 쓴다.</summary>
        public string CurrentText()
        {
            var current = Snapshot();
            return current == MissingMarker ? string.Empty : current;
        }

        /// <summary>창을 다시 열거나 스크립트를 다시 불러온 뒤, 기억해 둔 기준 글을 되살린다.</summary>
        public void Restore(string knownText, string acknowledgedText)
        {
            KnownText = knownText;
            acknowledged = acknowledgedText;
        }

        /// <summary>스크립트 다시 불러오기에 넘길 "알고 넘어간 변경".</summary>
        public string Acknowledged => acknowledged;

        private string Snapshot()
        {
            if (!File.Exists(Path))
            {
                return MissingMarker;
            }

            try
            {
                return Normalize(File.ReadAllText(Path, FileEncoding));
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return null;
            }
        }

        private static string Normalize(string text) => text.Replace("\r\n", "\n");

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                // 임시 파일이 남아도 "~"로 끝나 Unity가 가져오지 않고, 다음 저장이 덮어쓴다.
            }
        }

        private static bool IsAssetPath(string path)
        {
            return path.Replace('\\', '/').StartsWith("Assets/", StringComparison.Ordinal);
        }
    }
}
