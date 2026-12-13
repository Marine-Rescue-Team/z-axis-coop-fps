using UnityEngine;

namespace Game.Pooling
{
    public readonly struct PoolStats
    {
        public GameObject Prefab { get; }
        public int Active { get; }
        public int Inactive { get; }
        public int PeakActive { get; }
        public int TotalCreated { get; }

        internal PoolStats(GameObject prefab, int active, int inactive, int peakActive, int totalCreated)
        {
            Prefab = prefab;
            Active = active;
            Inactive = inactive;
            PeakActive = peakActive;
            TotalCreated = totalCreated;
        }
    }
}
