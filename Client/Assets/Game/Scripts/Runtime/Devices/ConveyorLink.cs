using System;
using Game.Core;
using Game.Data;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 컨베이어의 패널과 코어 <see cref="Game.Core.Conveyor"/>를 잇는다(#360). 패널에 붙고, 패널의 앞(+Z)이 벨트가 미는 방향이다.
    /// 시간을 흘리고 적을 미는 일은 판을 아는 ConveyorField(서버와 혼자 하는 판)가 한다. 보이는 것은 ConveyorView가 그린다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ConveyorLink : MonoBehaviour, ITerrainDevice
    {
        // 벨트 윗면에서 이만큼(m) 아래위까지 벨트 위로 본다. 떠오른 적과 다른 층의 적은 밀지 않는다.
        private const float HeightTolerance = 0.4f;

        [SerializeField] private ConveyorSettingsAsset settings;

        [Tooltip("벨트 상자. 한 변 1인 정육면체를 벨트 크기로 늘린 것.")]
        [SerializeField] private Transform belt;

        private Conveyor conveyor;
        private bool isReplica;

        // 네트워크가 이 오브젝트의 Awake보다 먼저 상태를 넣을 수 있어 처음 쓸 때 만든다.
        public Conveyor Conveyor
        {
            get
            {
                if (conveyor == null)
                {
                    conveyor = new Conveyor(settings.ToSettings());
                    conveyor.Changed += _ => Changed?.Invoke(this);
                }

                return conveyor;
            }
        }

        public IDamageable Damageable => Conveyor;

        public Transform Belt => belt;

        /// <summary>벨트가 미는 방향(수평, 길이 1).</summary>
        public Vector3 Direction => transform.forward;

        public event Action<ITerrainDevice> Changed;

        /// <summary>발이 벨트 위에 있는지.</summary>
        public bool IsOnBelt(Vector3 feet)
        {
            var local = belt.InverseTransformPoint(feet);
            var top = belt.TransformPoint(new Vector3(0f, 0.5f, 0f)).y;
            return Mathf.Abs(local.x) <= 0.5f && Mathf.Abs(local.z) <= 0.5f && Mathf.Abs(feet.y - top) <= HeightTolerance;
        }

        public TerrainDeviceState Capture()
        {
            return new TerrainDeviceState((byte)Conveyor.State, Conveyor.Elapsed, 0);
        }

        public void Apply(TerrainDeviceState state)
        {
            isReplica = true;
            Conveyor.Apply((ConveyorState)state.Phase, state.Elapsed);
        }

        private void Update()
        {
            if (isReplica)
            {
                Conveyor.Advance(Time.deltaTime);
            }
        }
    }
}
