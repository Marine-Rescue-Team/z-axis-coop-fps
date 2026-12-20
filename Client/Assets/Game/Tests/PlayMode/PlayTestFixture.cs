using System;
using System.Collections;
using System.Collections.Generic;
using Game.MatchFlow;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace Game.PlayMode.Tests
{
    /// <summary>
    /// PlayMode 테스트의 바탕(#175). 사용법은 같은 폴더의 README.md.
    /// <list type="bullet">
    /// <item>입력: InputTestFixture가 테스트마다 입력 시스템을 따로 떼어(실제 키보드·마우스 입력이 섞이지 않는다) 만들고, 여기서 가상 키보드 하나를 더한다.
    /// HoldKeys/ReleaseKeys는 "지금 눌린 키 전체"를 상태 이벤트 하나로 넣는다. 다음 프레임의 입력 갱신에서 반영되어 그 프레임 Update부터 보인다.
    /// Tap은 한 프레임만 누른다(WasPressedThisFrame이 정확히 한 프레임 true).</item>
    /// <item>시간: Time.captureDeltaTime으로 한 프레임의 시간을 고정한다(기본 1/60초). 실제 시간과 상관없이 프레임마다 같은 dt가 흘러 결과가 매번 같다.
    /// 낮은 프레임은 SetFrameRate(15) 등으로 만든다. WaitSeconds는 게임 시간(프레임 수 × dt)으로 기다린다.</item>
    /// <item>엠버: SpawnEmber가 MatchRunner와 실제 프리팹(EmberPlayer.prefab)을 놓고 판에 붙어 땅에 설 때까지 기다린다.</item>
    /// <item>씬: LoadScene은 실제 씬(Match.unity 등)을 덧붙여 연다. 씬 단위 흐름을 볼 때만 쓴다.</item>
    /// <item>정리: 테스트가 만든 루트 오브젝트(효과 인스턴스 포함)를 모두 지우고, 연 씬을 닫고, Time·MatchViews·입력 장치를 되돌린다.
    /// 오브젝트는 입력 시스템을 되돌리기 전에(TearDown) 지워 입력 액션이 테스트용 입력 시스템에서 꺼지게 한다.</item>
    /// </list>
    /// InputTestFixture를 물려받으므로 [SetUp]/[TearDown] 대신 Setup/TearDown을 override한다(문서의 규칙).
    /// </summary>
    public abstract class PlayTestFixture : InputTestFixture
    {
        public const string EmberPrefabPath = "Assets/Game/Prefabs/EmberPlayer.prefab";
        public const float DefaultFrameRate = 60f;

        private readonly HashSet<Key> heldKeys = new HashSet<Key>();
        private readonly HashSet<GameObject> rootsBefore = new HashSet<GameObject>();
        private Scene loadedScene;
        private float savedTimeScale;
        private float savedCaptureDeltaTime;

        /// <summary>가상 키보드. 직접 읽을 일은 드물고 HoldKeys/Tap을 쓴다.</summary>
        protected Keyboard Keyboard { get; private set; }

        /// <summary>SpawnEmber가 놓은 판. 없으면 null.</summary>
        protected MatchRunner Runner { get; private set; }

        /// <summary>SpawnEmber가 놓은 엠버. 없으면 null.</summary>
        protected EmberPlayer Ember { get; private set; }

        /// <summary>엠버의 이동(위치, 속도, 접지, 앉음).</summary>
        protected UnitMotorDriver EmberMotor { get; private set; }

        public override void Setup()
        {
            base.Setup();
            Keyboard = InputSystem.AddDevice<Keyboard>();
            heldKeys.Clear();
            savedTimeScale = Time.timeScale;
            savedCaptureDeltaTime = Time.captureDeltaTime;
            Time.timeScale = 1f;
            SetFrameRate(DefaultFrameRate);
            rootsBefore.Clear();
            rootsBefore.UnionWith(SceneManager.GetActiveScene().GetRootGameObjects());
        }

        public override void TearDown()
        {
            try
            {
                // 연 씬은 먼저 꺼서(OnDisable) 입력 액션을 지금 입력 시스템에서 끈다. 씬 닫기는 UnityTearDown에서 한다.
                if (loadedScene.IsValid() && loadedScene.isLoaded)
                {
                    foreach (var root in loadedScene.GetRootGameObjects())
                    {
                        root.SetActive(false);
                    }
                }

                foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
                {
                    if (!rootsBefore.Contains(root))
                    {
                        Object.DestroyImmediate(root);
                    }
                }

                MatchViews.LocalPlayer = null;
                MatchViews.Base = null;
                MatchViews.Waves = null;
                MatchViews.Rounds = null;
                MatchViews.LocalAbilities = null;
                MatchViews.Match = null;
                MatchViews.Requests = null;
                MatchViews.Teammates = null;
                Time.captureDeltaTime = savedCaptureDeltaTime;
                Time.timeScale = savedTimeScale;
                heldKeys.Clear();
                Runner = null;
                Ember = null;
                EmberMotor = null;
            }
            finally
            {
                base.TearDown();
            }
        }

        [UnityTearDown]
        public IEnumerator CloseLoadedScene()
        {
            if (loadedScene.IsValid() && loadedScene.isLoaded)
            {
                yield return SceneManager.UnloadSceneAsync(loadedScene);
            }

            loadedScene = default;
            yield return null;
        }

        // ---- 입력 ----

        /// <summary>키를 누른 채로 둔다(이미 눌린 키는 그대로). 다음 프레임부터 눌린 것으로 보인다.</summary>
        protected void HoldKeys(params Key[] keys)
        {
            heldKeys.UnionWith(keys);
            QueueKeyboardState();
        }

        /// <summary>키를 뗀다. 다음 프레임부터 떼어진 것으로 보인다.</summary>
        protected void ReleaseKeys(params Key[] keys)
        {
            heldKeys.ExceptWith(keys);
            QueueKeyboardState();
        }

        /// <summary>눌린 키를 모두 뗀다.</summary>
        protected void ReleaseAllKeys()
        {
            heldKeys.Clear();
            QueueKeyboardState();
        }

        /// <summary>한 프레임만 누른다. 그 프레임에 WasPressedThisFrame이 true다(스킬, 점프, 재시작 키). yield return으로 부른다.</summary>
        protected IEnumerator Tap(Key key)
        {
            HoldKeys(key);
            yield return null;
            ReleaseKeys(key);
        }

        // 키 하나씩 보내면 같은 바이트에 있는 키끼리 덮어쓸 수 있어, 눌린 키 전체를 한 번에 보낸다.
        private void QueueKeyboardState()
        {
            var keys = new Key[heldKeys.Count];
            heldKeys.CopyTo(keys);
            InputSystem.QueueStateEvent(Keyboard, new KeyboardState(keys));
        }

        // ---- 시간 ----

        /// <summary>한 프레임의 시간을 1/fps초로 고정한다. 테스트가 끝나면 되돌린다.</summary>
        protected static void SetFrameRate(float fps)
        {
            Time.captureDeltaTime = 1f / fps;
        }

        /// <summary>지금 프레임 길이로 seconds초(게임 시간)에 해당하는 프레임 수.</summary>
        protected static int FramesFor(float seconds)
        {
            return Mathf.Max(1, Mathf.CeilToInt(seconds / Time.captureDeltaTime - 1e-3f));
        }

        protected static IEnumerator WaitFrames(int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                yield return null;
            }
        }

        /// <summary>게임 시간으로 seconds초 기다린다.</summary>
        protected static IEnumerator WaitSeconds(float seconds)
        {
            return WaitFrames(FramesFor(seconds));
        }

        /// <summary>condition이 true가 될 때까지 기다린다. 게임 시간 maxSeconds가 지나도 아니면 실패시킨다.</summary>
        protected static IEnumerator WaitUntil(Func<bool> condition, float maxSeconds, string what)
        {
            var frames = FramesFor(maxSeconds);
            for (var i = 0; i < frames && !condition(); i++)
            {
                yield return null;
            }

            Assert.That(condition(), Is.True, what + " (" + maxSeconds + "초 안에 되지 않았다)");
        }

        // ---- 엠버와 씬 ----

        /// <summary>
        /// MatchRunner와 실제 엠버 프리팹을 놓는다. 엠버는 position(발 위치, 바닥 높이)에 yaw(도, +Z가 0)를 보고 선다.
        /// 바닥에 딱 붙여 놓으면 컨트롤러가 접촉 여유(skinWidth)만큼 뜨지 않은 채 머물러 높이가 한동안 다르므로 DropHeight 위에서 떨어뜨린다.
        /// runnerJson이 있으면 MatchRunner의 인스펙터 값을 덮어쓴다(JsonUtility 형식, 예: {"playerReviveDelay":1}).
        /// 판이 만들어져 엠버가 붙고 땅에 설 때까지 기다린다. yield return으로 부른다.
        /// </summary>
        protected IEnumerator SpawnEmber(Vector3 position, float yaw = 0f, string runnerJson = null)
        {
            position += Vector3.up * TestStage.DropHeight;
            var runnerObject = new GameObject("MatchRunner");
            var runner = runnerObject.AddComponent<MatchRunner>();
            JsonUtility.FromJsonOverwrite("{\"playerSpawnPosition\":" + JsonUtility.ToJson(position) + "}", runner);
            if (runnerJson != null)
            {
                JsonUtility.FromJsonOverwrite(runnerJson, runner);
            }

            var instance = Object.Instantiate(LoadPrefab(EmberPrefabPath), position, Quaternion.Euler(0f, yaw, 0f));
            instance.name = "EmberPlayer";
            // 프리팹은 누구의 것도 아니다. 만든 쪽이 이 PC의 플레이어로 정한다(네트워크가 내 캐릭터를 정하는 순서와 같다).
            instance.GetComponent<PlayerLocality>().IsLocalPlayer = true;
            Runner = runner;
            Ember = instance.GetComponent<EmberPlayer>();
            EmberMotor = instance.GetComponent<UnitMotorDriver>();

            yield return WaitUntil(() => Ember.Match != null && Ember.Kit != null, 1f, "엠버가 판에 붙는다");
            yield return Settle(instance.transform, EmberMotor);
        }

        /// <summary>
        /// 놓은 유닛이 떨어져 땅에 닿고 높이가 더 바뀌지 않을 때까지(5프레임 연속 0.1mm 이하) 기다린다.
        /// 그 뒤의 높이를 서 있는 높이(원점이 바닥, #224)로 쓴다.
        /// </summary>
        protected static IEnumerator Settle(Transform body, UnitMotorDriver motor)
        {
            var stableFrames = 0;
            var lastY = body.position.y;
            yield return WaitUntil(() =>
            {
                var y = body.position.y;
                stableFrames = motor.IsGrounded && Mathf.Abs(y - lastY) < 1e-4f ? stableFrames + 1 : 0;
                lastY = y;
                return stableFrames >= 5;
            }, 1f, body.name + "가 땅에 선다");
        }

        /// <summary>실제 씬을 덧붙여 연다(빌드 설정에 없어도 된다). 테스트가 끝나면 닫는다. 한 테스트에 하나만.</summary>
        protected IEnumerator LoadScene(string assetPath)
        {
#if UNITY_EDITOR
            var operation = EditorSceneManager.LoadSceneAsyncInPlayMode(assetPath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            loadedScene = SceneManager.GetSceneByPath(assetPath);
            yield return operation;
            yield return null;
#else
            Assert.Ignore("PlayMode 테스트는 에디터에서만 돈다.");
            yield break;
#endif
        }

        protected static GameObject LoadPrefab(string assetPath)
        {
#if UNITY_EDITOR
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            Assert.That(prefab, Is.Not.Null, assetPath);
            return prefab;
#else
            Assert.Ignore("PlayMode 테스트는 에디터에서만 돈다.");
            return null;
#endif
        }
    }
}
