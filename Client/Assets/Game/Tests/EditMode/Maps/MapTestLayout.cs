using Game.Maps.Editor;

namespace Game.Maps.Tests
{
    /// <summary>
    /// 편집 세션·회전·맵 편집 창 테스트가 쓰는 고정 배치(TestData/MapTestLayout.json, 만든 때의 LoadingDock.json 사본).
    /// 이 테스트들은 특정 물체 이름과 물체 사이 간격에 기대므로, 기획자가 실제 맵 파일을 고쳐도 깨지지 않게 따로 둔다.
    /// 실제 파일이 규칙을 지키는지는 LoadingDockLayoutTests·LoadingDockPrefabTests가 실제 파일로 확인한다.
    /// </summary>
    internal static class MapTestLayout
    {
        internal const string Path = "Assets/Game/Tests/EditMode/Maps/TestData/MapTestLayout.json";

        internal static MapLayoutData LoadData() => LoadingDockLayoutFile.LoadData(Path);

        internal static MapLayout Load() => LoadingDockLayoutFile.Load(Path);
    }
}
