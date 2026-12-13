using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Runtime.Feedback
{
    /// <summary>지속 표시 하나의 상태. 켜져 있는지와 띄운 인스턴스(수명이 있어 스스로 사라졌으면 null)를 함께 든다.</summary>
    internal struct FeedbackSlot
    {
        public bool Shown;
        public GameObject Instance;
    }

    /// <summary>
    /// 연결 컴포넌트(UnitFeedback 등) 하나가 띄운 표시 인스턴스 목록. 풀링은 하지 않는다.
    /// 프리팹이 null이면 아무 일도 하지 않는다. 띄운 것은 모두 목록에 들고, Clear로 남은 것을 한꺼번에 지운다
    /// (다시 연결(새 판), 컴포넌트가 꺼지거나 파괴될 때).
    /// 파괴: 플레이 중에는 Destroy, 에디트 모드(테스트)에서는 DestroyImmediate.
    /// </summary>
    internal sealed class FeedbackInstances
    {
        private static readonly Predicate<GameObject> IsGone = instance => instance == null;

        private readonly List<GameObject> instances = new List<GameObject>();

        // 콜라이더 경고를 프리팹마다 한 번만 남긴다(연사 중 같은 경고가 쌓이지 않게).
        private readonly HashSet<GameObject> warnedPrefabs = new HashSet<GameObject>();

        /// <summary>아직 남아 있는 인스턴스 수(스스로 파괴된 것은 뺀다). 테스트용.</summary>
        internal int Count
        {
            get
            {
                instances.RemoveAll(IsGone);
                return instances.Count;
            }
        }

        /// <summary>
        /// prefab을 월드 position·rotation에 띄우고, parent가 있으면 월드 자리와 크기를 지킨 채 그 자식으로 붙인다
        /// (부모가 늘어난 스케일이어도 프리팹 모양이 그대로 보이게). prefab이 null이면 null.
        /// </summary>
        public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent, Object context)
        {
            if (prefab == null)
            {
                return null;
            }

            if (warnedPrefabs.Add(prefab) && prefab.GetComponentInChildren<Collider>(true) != null)
            {
                Debug.LogWarning("Feedback: 표시 프리팹 '" + prefab.name + "'에 콜라이더가 있다. 사격 레이캐스트를 막을 수 있다.",
                    context);
            }

            var instance = Object.Instantiate(prefab, position, rotation);
            if (parent != null)
            {
                instance.transform.SetParent(parent, true);
            }

            instances.RemoveAll(IsGone);
            instances.Add(instance);
            return instance;
        }

        /// <summary>
        /// 지속 표시를 켜거나 끈다. 꺼지면 인스턴스를 지운다. 새로 켜져 띄워야 하면 true를 돌려준다(띄우는 일은 부르는 쪽이 한다).
        /// 이미 같은 상태면 아무 일도 하지 않는다. 수명 있는 프리팹이 스스로 사라져도 상태가 이어지는 동안은 다시 띄우지 않는다.
        /// </summary>
        public bool Toggle(ref FeedbackSlot slot, bool show)
        {
            if (slot.Shown == show)
            {
                return false;
            }

            slot.Shown = show;
            if (show)
            {
                return true;
            }

            Despawn(slot.Instance);
            slot.Instance = null;
            return false;
        }

        /// <summary>인스턴스 하나를 지운다. null이면 아무 일도 하지 않는다.</summary>
        public void Despawn(GameObject instance)
        {
            if (instance == null)
            {
                return;
            }

            instances.Remove(instance);
            DestroyObject(instance);
        }

        /// <summary>남은 인스턴스를 모두 지운다. 지속 표시의 FeedbackSlot은 부르는 쪽이 default로 되돌린다.</summary>
        public void Clear()
        {
            foreach (var instance in instances)
            {
                DestroyObject(instance);
            }

            instances.Clear();
        }

        /// <summary>인스턴스(자식 포함)의 모든 IFeedbackLine에 두 점을 넘긴다.</summary>
        public static void SetLine(GameObject instance, Vector3 from, Vector3 to)
        {
            if (instance == null)
            {
                return;
            }

            foreach (var line in instance.GetComponentsInChildren<IFeedbackLine>(true))
            {
                line.SetLine(from, to);
            }
        }

        /// <summary>인스턴스(자식 포함)의 모든 IFeedbackRadius에 반경을 넘긴다.</summary>
        public static void SetRadius(GameObject instance, float radius)
        {
            if (instance == null)
            {
                return;
            }

            foreach (var target in instance.GetComponentsInChildren<IFeedbackRadius>(true))
            {
                target.SetRadius(radius);
            }
        }

        /// <summary>인스턴스(자식 포함, 꺼진 것 포함)의 모든 IFeedbackUnit에 유닛을 넘긴다.</summary>
        public static void SetUnit(GameObject instance, Game.Core.Unit unit)
        {
            if (instance == null)
            {
                return;
            }

            foreach (var target in instance.GetComponentsInChildren<IFeedbackUnit>(true))
            {
                target.SetUnit(unit);
            }
        }

        private static void DestroyObject(GameObject instance)
        {
            if (instance == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(instance);
            }
            else
            {
                Object.DestroyImmediate(instance);
            }
        }
    }
}
