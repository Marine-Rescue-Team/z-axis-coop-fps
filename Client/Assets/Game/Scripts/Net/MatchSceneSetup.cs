using Game.MatchFlow;
using Game.MatchFlow.Dev;
using Game.Runtime;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.Net
{
    /// <summary>
    /// 혼자 하는 판으로도 쓰는 게임 씬을 네트워크로 열었을 때 맞춘다. 판은 서버만 열므로 자동 시작을 끄고,
    /// 씬에 놓인 엠버는 접속마다 만드는 캐릭터로 대신하므로 치운다. SceneManager.sceneLoaded(모든 Start보다 먼저)에서 부른다.
    /// </summary>
    internal static class MatchSceneSetup
    {
        public static void Prepare(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var runner in root.GetComponentsInChildren<MatchRunner>(true))
                {
                    runner.AutoStart = false;
                }

                foreach (var extra in root.GetComponentsInChildren<ExtraEmbers>(true))
                {
                    extra.enabled = false;
                }

                foreach (var ember in root.GetComponentsInChildren<EmberPlayer>(true))
                {
                    // 파괴는 프레임 끝에 되므로 내 캐릭터 자리와 입력을 먼저 놓는다.
                    ember.GetComponent<PlayerLocality>().IsLocalPlayer = false;
                    ember.gameObject.SetActive(false);
                    Object.Destroy(ember.gameObject);
                }
            }
        }
    }
}
