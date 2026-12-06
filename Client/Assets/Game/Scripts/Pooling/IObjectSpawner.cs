using UnityEngine;

namespace Game.Pooling
{
    /// <summary>게임 오브젝트를 만들고 회수하는 공통 창구.</summary>
    public interface IObjectSpawner
    {
        GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation);
        void Despawn(GameObject instance);
    }
}
