using System;
using System.IO;

namespace Game.Maps.Editor
{
    /// <summary>
    /// 하역장(#54) 배치 데이터 파일. 배치 값은 모두 이 파일에 있고(#204), 빌더와 테스트가 여기서 읽는다.
    /// 부를 때마다 디스크에서 새로 읽는다(값을 담아 두지 않는다). 파일을 고치고 빌더를 다시 돌리면 도메인 리로드 없이 새 값이 쓰인다.
    /// <para>
    /// 평면도(Planning/intro-page/images/map-size.png, 60 × 35m, 임시)와 다른 점(걷기와 길 찾기 때문에 고침):
    /// 1) 계단 세 곳의 진행을 늘렸다. 평면도대로면 가운데 56도, 2F→1.5F 39도, 1.5F→1F 35도라 이동 한계(slopeLimit·NavMesh 45도)를 넘거나 붙는다.
    ///    가운데는 위쪽 끝(x 21)과 폭 9.7m를 두고 아래쪽으로 4.2 → 10.5m(약 31도). 2F→1.5F는 아래쪽 끝(y 25)을 두고 위쪽으로 4 → 5.3m(약 31도).
    ///    1.5F→1F는 위쪽 끝(x 5.3)을 두고 아래쪽으로 4.4 → 5.2m(약 31도).
    /// 2) 늘린 가운데 계단에 걸리는 선물 상자 3(x 29~31.4)을 x 32.4~34.8로 3.6m 옮겼다(갠트리 기둥과의 틈을 1.8m로).
    /// 3) 난간과 겹치는 선물 상자 둘을 2F 안쪽으로 옮겼다. 상자 1은 y 8.2~12.1 → 8~11.9(0.2m),
    ///    상자 5는 y 23.3~25.2 → 22.75~24.65(0.55m. 양옆 난간과의 틈을 0.75m·0.15m로).
    /// 4) 난간을 더 둘렀다. 늘린 가운데 계단 양옆(y 12.1 선을 x 21부터, y 21.8 선), 2F→1.5F 계단 옆(x 5.3 선), y 25 선을 x 5.3부터.
    ///    낮아지는 계단 옆으로 떨어지거나 NavMesh가 계단 옆면을 턱으로 잇지 않게 한다. 가운데 계단의 1F 쪽 옆(계단 바깥)에는 옆벽을 둔다.
    ///    옆벽 높이(3.6m)는 2F 덩어리가 끝나는 x 28.5에서의 계단 면 높이(1.8m) + 난간 높이다.
    /// 5) 갠트리 레일 중심을 평면도 그림에서 다시 재어 x 37.9, 51.45로 둔다(간격 13.5m). 아래쪽 기둥은 y 32.2~34.8.
    /// 6) NavMesh(에이전트 반지름 0.5m)는 열리지만 배불뚝이(반지름 0.65m + 접촉 여유 0.08m)는 못 지나가는 틈을 없앴다.
    ///    길을 막는 물체끼리, 벽·층 벽·난간과의 틈이 0.8m 이하이거나 1.8m 이상이 되게 옮겼다.
    ///    나무상자 1 y +0.45m(북쪽 벽과 1.4 → 1.85m), 나무상자 3 y +0.1m(난간 끝과 1.77 → 1.84m),
    ///    나무상자 5 x +0.25m(나무상자 4와 1.6 → 1.85m), 얼음 기둥 1 y −0.4m(나무상자 2와 1.07 → 0.75m),
    ///    얼음 기둥 3 y −0.5m(2F 벽과 1.25 → 0.75m).
    /// 7) 나무상자 7의 아래쪽 끝을 평면도대로 y 24.1로 맞췄다.
    /// 8) 적이 나오는 자리를 입구 벽 쪽(x 59.3)으로 옮기고 흩기 반경을 2m로 줄였다. 컨베이어 판 위에서 나오지 않게.
    /// 9) 난간 높이는 엠버 점프(7² / (2 × 20) ≈ 1.23m)와 공중 턱 오르기(0.3m)로 넘지 못하게 1.8m.
    /// </para>
    /// </summary>
    internal static class LoadingDockLayoutFile
    {
        /// <summary>프로젝트 폴더 기준 경로(Unity 에셋 경로와 같다).</summary>
        internal const string AssetPath = "Assets/Game/Data/Maps/LoadingDock.json";

        /// <summary>파일을 읽어 데이터로 돌려준다. 파일이 없거나 JSON·버전이 맞지 않으면 InvalidOperationException.</summary>
        public static MapLayoutData LoadData() => LoadData(AssetPath);

        /// <summary>path의 배치 파일을 읽는다(테스트와 맵 편집 창이 임시 경로를 줄 때). 실패는 LoadData()와 같다.</summary>
        internal static MapLayoutData LoadData(string path)
        {
            if (!File.Exists(path))
            {
                throw new InvalidOperationException($"하역장 배치 파일이 없다. {path}");
            }

            return ParseText(File.ReadAllText(path), path);
        }

        /// <summary>파일 내용을 읽는다. 읽지 못하면 파일 경로를 앞에 붙인 InvalidOperationException.</summary>
        internal static MapLayoutData ParseText(string text, string path = AssetPath)
        {
            try
            {
                return MapLayoutJson.Parse(text);
            }
            catch (FormatException exception)
            {
                throw new InvalidOperationException($"{path}: {exception.Message}", exception);
            }
        }

        /// <summary>파일을 읽어 배치를 만든다. 만들 수 없는 값(빈 영역, 빠진 값)이 있으면 InvalidOperationException.</summary>
        public static MapLayout Load() => Load(AssetPath);

        internal static MapLayout Load(string path)
        {
            var data = LoadData(path);
            try
            {
                return new MapLayout(data);
            }
            catch (ArgumentException exception)
            {
                throw new InvalidOperationException($"{path}: {exception.Message}", exception);
            }
        }
    }
}
