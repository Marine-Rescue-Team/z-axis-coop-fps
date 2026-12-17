using System.Collections.Generic;
using Game.Runtime;
using UnityEditor;
using UnityEngine;

namespace Game.MatchFlow.Tests
{
    /// <summary>테스트가 만든 오브젝트와 에셋을 모아 두었다가 지운다. private 직렬화 필드는 SerializedObject로 넣는다.</summary>
    internal sealed class MatchFlowTestObjects
    {
        private readonly List<Object> created = new List<Object>();

        public T Add<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }

        public GameObject NewGameObject(string name)
        {
            return Add(new GameObject(name));
        }

        public static void Set(Object target, string property, Object value)
        {
            var serialized = new SerializedObject(target);
            serialized.FindProperty(property).objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public void DestroyAll()
        {
            foreach (var obj in created)
            {
                if (obj != null)
                {
                    Object.DestroyImmediate(obj);
                }
            }

            created.Clear();

            // EditMode에서는 OnDestroy가 불리지 않아 MatchRunner가 MatchViews에 넣은 뷰(파괴된 러너 포함)가 남는다. 다음 테스트로 새지 않게 비운다.
            MatchViews.Clear();
        }
    }
}
