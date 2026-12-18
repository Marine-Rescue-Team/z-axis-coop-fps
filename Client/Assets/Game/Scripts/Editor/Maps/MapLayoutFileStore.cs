using System;
using System.IO;
using System.Text;
using UnityEditor;

namespace Game.Maps.Editor
{
    /// <summary>
    /// 맵 편집 창의 배치 파일 읽기·쓰기. 파일이 정본이고, 창은 세션(MapLayoutEditSession)의 글을 이 파일에 쓴다.
    /// 마지막으로 읽거나 쓴 글을 기억해, 파일이 밖에서(git pull, 다른 편집기) 바뀌었는지 알아본다.
    /// 경로가 Assets 아래면 쓴 뒤 에셋을 다시 가져온다. 테스트는 Assets 밖 임시 경로를 쓴다.
    /// </summary>
    internal sealed class MapLayoutFileStore
    {
        // BOM 없는 UTF-8. 파일의 줄바꿈과 끝 줄바꿈은 MapLayoutJson.ToJson이 정한다.
        private static readonly Encoding FileEncoding = new UTF8Encoding(false);

        public MapLayoutFileStore(string path)
        {
            Path = path ?? throw new ArgumentNullException(nameof(path));
        }

        /// <summary>프로젝트 폴더 기준 경로 또는 절대 경로.</summary>
        public string Path { get; }

        /// <summary>마지막으로 읽거나 쓴 파일 내용. 아직 없으면 null.</summary>
        public string KnownText { get; private set; }

        /// <summary>
        /// 파일을 읽어 새 세션을 만든다. 읽지 못하거나 편집할 수 없는 배치면 InvalidOperationException(이유는 메시지).
        /// 읽은 글을 기억한다(밖에서 바뀌었는지 볼 기준).
        /// </summary>
        public MapLayoutEditSession Open()
        {
            if (!File.Exists(Path))
            {
                throw new InvalidOperationException($"배치 파일이 없다. {Path}");
            }

            var text = File.ReadAllText(Path, FileEncoding);
            MapLayoutEditSession session;
            try
            {
                session = new MapLayoutEditSession(MapLayoutJson.Parse(text));
            }
            catch (Exception exception) when (exception is FormatException || exception is ArgumentException)
            {
                throw new InvalidOperationException($"{Path}: {exception.Message}", exception);
            }

            KnownText = text;
            return session;
        }

        /// <summary>
        /// 세션의 저장할 글을 파일에 쓰고 세션에 저장했다고 알린다(MarkSaved). 문제가 있어도 쓴다.
        /// 저장한 글과 그 배치의 문제를 돌려준다.
        /// </summary>
        public MapLayoutSaveText Save(MapLayoutEditSession session)
        {
            var text = session.CreateSaveText();
            var folder = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllText(Path, text.Json, FileEncoding);
            KnownText = text.Json;
            session.MarkSaved(text.Json);
            if (IsAssetPath(Path))
            {
                AssetDatabase.ImportAsset(Path, ImportAssetOptions.ForceUpdate);
            }

            return text;
        }

        /// <summary>파일이 마지막으로 읽거나 쓴 뒤 밖에서 바뀌었다(지워진 것도 포함). 아직 읽은 적이 없으면 false.</summary>
        public bool ChangedOutside()
        {
            if (KnownText == null)
            {
                return false;
            }

            return !File.Exists(Path) || File.ReadAllText(Path, FileEncoding) != KnownText;
        }

        /// <summary>밖에서 바뀐 것을 알고도 지금 세션을 지키기로 했을 때, 지금 파일 내용을 새 기준으로 삼아 다시 묻지 않는다.</summary>
        public void AcceptOutsideChange()
        {
            KnownText = File.Exists(Path) ? File.ReadAllText(Path, FileEncoding) : string.Empty;
        }

        /// <summary>창을 다시 열거나 스크립트를 다시 불러온 뒤, 기억해 둔 기준 글을 되살린다.</summary>
        public void Restore(string knownText)
        {
            KnownText = knownText;
        }

        private static bool IsAssetPath(string path)
        {
            return path.Replace('\\', '/').StartsWith("Assets/", StringComparison.Ordinal);
        }
    }
}
