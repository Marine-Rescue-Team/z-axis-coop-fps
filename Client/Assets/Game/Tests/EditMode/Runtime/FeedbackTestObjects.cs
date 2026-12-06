using System.Collections.Generic;
using Game.Core;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Runtime.Tests
{
    /// <summary>
    /// 표시 컴포넌트 테스트용. 만든 오브젝트와 띄운 인스턴스("(Clone)")를 모아 두었다가 지운다.
    /// 표시 프리팹 대신 씬의 빈 오브젝트를 원본으로 쓴다. private 직렬화 필드는 SerializedObject로 넣는다.
    /// </summary>
    internal sealed class FeedbackTestObjects
    {
        private const string PrefabPrefix = "FBTest_";

        private readonly List<Object> created = new List<Object>();

        public GameObject NewGameObject(string name)
        {
            var gameObject = new GameObject(name);
            created.Add(gameObject);
            return gameObject;
        }

        /// <summary>표시 프리팹 대신 쓸 원본. 이름은 FBTest_ + name이고, 띄운 것은 그 이름 + "(Clone)"이다.</summary>
        public GameObject NewPrefab(string name)
        {
            return NewGameObject(PrefabPrefix + name);
        }

        public static void Set(Object target, string property, Object value)
        {
            var serialized = new SerializedObject(target);
            serialized.FindProperty(property).objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void Set(Object target, string property, Vector3 value)
        {
            var serialized = new SerializedObject(target);
            serialized.FindProperty(property).vector3Value = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void Set(Object target, string property, float value)
        {
            var serialized = new SerializedObject(target);
            serialized.FindProperty(property).floatValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void Set(Object target, string property, int value)
        {
            var serialized = new SerializedObject(target);
            serialized.FindProperty(property).intValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>지금 남아 있는 prefab의 인스턴스들.</summary>
        public static List<GameObject> InstancesOf(GameObject prefab)
        {
            var cloneName = prefab.name + "(Clone)";
            var found = new List<GameObject>();
            foreach (var gameObject in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
            {
                if (gameObject.name == cloneName)
                {
                    found.Add(gameObject);
                }
            }

            return found;
        }

        /// <summary>prefab의 인스턴스가 정확히 하나 남아 있으면 그것을, 아니면 null.</summary>
        public static GameObject SingleInstanceOf(GameObject prefab)
        {
            var found = InstancesOf(prefab);
            return found.Count == 1 ? found[0] : null;
        }

        public static UnitDefinition UnitDefinition(float reviveInvincibleDuration = 0f)
        {
            return new UnitDefinition(100, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f,
                reviveInvincibleDuration: reviveInvincibleDuration);
        }

        public void DestroyAll()
        {
            // 띄운 인스턴스(월드에 띄운 것 포함)를 먼저 지운다.
            foreach (var gameObject in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
            {
                if (gameObject != null && gameObject.name.StartsWith(PrefabPrefix)
                                       && gameObject.name.EndsWith("(Clone)"))
                {
                    Object.DestroyImmediate(gameObject);
                }
            }

            foreach (var obj in created)
            {
                if (obj != null)
                {
                    Object.DestroyImmediate(obj);
                }
            }

            created.Clear();
        }
    }
}
