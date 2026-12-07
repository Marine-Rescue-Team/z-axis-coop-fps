using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Pooling.Tests
{
    /// <summary>
    /// 풀 콜백이 불린 순서와 그때의 상태를 적어 두는 테스트용 컴포넌트.
    /// 에디터 전용 어셈블리의 MonoBehaviour는 AddComponent할 수 없어, 테스트 어셈블리와 따로 둔다.
    /// </summary>
    public sealed class PoolCallbackProbe : MonoBehaviour, IPoolable
    {
        public List<string> Calls { get; } = new List<string>();
        public Vector3 SpawnPosition { get; private set; }
        public Quaternion SpawnRotation { get; private set; }
        public Action<GameObject> Spawning { get; set; }
        public Action Despawning { get; set; }

        public void OnSpawned()
        {
            var root = transform.root;
            SpawnPosition = root.position;
            SpawnRotation = root.rotation;
            Calls.Add(root.gameObject.activeInHierarchy ? "Spawned:active" : "Spawned:inactive");
            Spawning?.Invoke(root.gameObject);
        }

        public void OnDespawned()
        {
            Calls.Add(transform.root.gameObject.activeInHierarchy ? "Despawned:active" : "Despawned:inactive");
            Despawning?.Invoke();
        }
    }
}
