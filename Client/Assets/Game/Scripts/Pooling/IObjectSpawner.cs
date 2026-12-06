using UnityEngine;

namespace Game.Pooling
{
    /// <summary>게임 오브젝트를 만들고 회수하는 공통 창구.</summary>
    /// <remarks>
    /// 풀에서 나온 인스턴스는 직접 파괴하지 않고 <see cref="Despawn"/>으로 반환한다.
    /// <c>OnEnable</c>에서는 반환하지 않는다. <see cref="IPoolable.OnSpawned"/> 호출이 시작된 뒤에 반환할 수 있다.
    /// <see cref="PoolService.DespawnAll"/>은 다른 주인이 쥔 인스턴스도 회수한다.
    /// 인스턴스의 주인이 스스로 정리할 때는 전체 회수를 호출하지 않는다.
    /// </remarks>
    public interface IObjectSpawner
    {
        /// <summary>프리팹을 지정된 위치와 회전으로 꺼낸다. 꺼내는 중 반환되면 null을 돌려준다.</summary>
        GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation);

        /// <summary>인스턴스를 회수한다. 풀에서 나온 인스턴스가 아니면 파괴한다.</summary>
        void Despawn(GameObject instance);
    }
}
