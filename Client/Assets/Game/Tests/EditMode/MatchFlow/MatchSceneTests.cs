using NUnit.Framework;
using UnityEditor;

namespace Game.MatchFlow.Tests
{
    /// <summary>한 판 씬(#112): 빌드 목록에는 접속 씬(#201)과 이 씬만 있고, 시험 씬(Scenes/Dev)의 에셋이나 스크립트를 쓰지 않는다.</summary>
    public class MatchSceneTests
    {
        private const string ConnectScene = "Assets/Game/Scenes/Connect/Connect.unity";
        private const string MatchScene = "Assets/Game/Scenes/Match/Match.unity";

        [Test]
        public void BuildSettings_OpenConnectScene_ThenMatchScene()
        {
            var scenes = EditorBuildSettings.scenes;

            Assert.That(scenes, Has.Length.EqualTo(2));
            Assert.That(scenes[0].path, Is.EqualTo(ConnectScene));
            Assert.That(scenes[1].path, Is.EqualTo(MatchScene));
            Assert.That(scenes, Has.All.Property("enabled").True);
        }

        [Test]
        public void MatchScene_DoesNotDependOnDevScenes()
        {
            var dependencies = AssetDatabase.GetDependencies(MatchScene, true);

            Assert.That(dependencies, Does.Contain(MatchScene));
            Assert.That(dependencies, Has.None.StartsWith("Assets/Game/Scenes/Dev/"));
        }
    }
}
