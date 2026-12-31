using System;
using Game.Core;
using Game.Data;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 맵의 고드름 자리 하나와 코어 <see cref="Game.Core.Icicle"/>을 잇는다(#359). 파괴 가능할 때만 콜라이더를 켜서 그때만 총알에 맞는다.
    /// 시간을 흘리고 떨어질 때 피해를 주는 일은 판을 아는 IcicleField(서버와 혼자 하는 판)가 한다. 보이는 것은 IcicleView가 그린다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class IcicleLink : MonoBehaviour, ITerrainDevice
    {
        [SerializeField] private IcicleSettingsAsset settings;

        [Tooltip("맞는 자리. 파괴 가능할 때만 켠다.")]
        [SerializeField] private Collider hitCollider;

        [Tooltip("떨어지는 바닥의 가운데.")]
        [SerializeField] private Transform ground;

        private Icicle icicle;
        private bool isReplica;

        public IcicleSettingsAsset Settings => settings;

        /// <summary>떨어지는 바닥의 가운데(월드).</summary>
        public Vector3 GroundPoint => ground.position;

        // 네트워크가 이 오브젝트의 Awake보다 먼저 상태를 넣을 수 있어 처음 쓸 때 만든다.
        public Icicle Icicle
        {
            get
            {
                if (icicle == null)
                {
                    icicle = new Icicle(settings.ToSettings());
                    icicle.Changed += OnChanged;
                    hitCollider.enabled = false;
                }

                return icicle;
            }
        }

        public IDamageable Damageable => Icicle;

        public event Action<ITerrainDevice> Changed;

        public TerrainDeviceState Capture()
        {
            return new TerrainDeviceState((byte)Icicle.State, Icicle.Elapsed, Icicle.CurrentHealth);
        }

        public void Apply(TerrainDeviceState state)
        {
            isReplica = true;
            Icicle.Apply((IcicleState)state.Phase, state.Elapsed, state.Health);
        }

        private void Awake()
        {
            _ = Icicle;
        }

        private void Update()
        {
            if (isReplica)
            {
                Icicle.Advance(Time.deltaTime);
            }
        }

        private void OnChanged(Icicle changed)
        {
            hitCollider.enabled = changed.CanBeDamaged;
            Changed?.Invoke(this);
        }
    }
}
