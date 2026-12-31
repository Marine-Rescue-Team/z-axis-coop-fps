using System;
using Game.Core;
using UnityEngine;

namespace Game.Data
{
    /// <summary>
    /// 고드름 기믹(#359)의 수치와 라운드별로 켜는 자리. Data/Devices/Icicle 하나를 맵의 모든 고드름이 쓴다.
    /// 시간 셋은 기획서의 값이고, 체력, 피해, 반지름, 켜는 자리는 기획(#345)이 정하기 전의 임시 값이다.
    /// </summary>
    [CreateAssetMenu(fileName = "Icicle", menuName = "Game/Icicle Settings")]
    public sealed class IcicleSettingsAsset : ScriptableObject
    {
        [Serializable]
        private struct RoundSpots
        {
            [Tooltip("켜는 자리의 번호(맵의 Icicle Mark 번호, 1부터).")]
            public int[] spots;
        }

        [Tooltip("파괴 가능할 때의 체력. 임시 값.")]
        [SerializeField, Min(1)] private int maxHealth = 100;

        [Tooltip("형성 중인 시간, 초.")]
        [SerializeField, Min(0.1f)] private float formingTime = 5f;

        [Tooltip("파괴한 뒤 낙하 범위를 보이는 시간, 초.")]
        [SerializeField, Min(0.1f)] private float warningTime = 0.7f;

        [Tooltip("떨어진 뒤 다시 자라기까지의 시간, 초.")]
        [SerializeField, Min(0.1f)] private float regrowTime = 60f;

        [Tooltip("범위 안의 플레이어, 일반 적, 보스가 똑같이 받는 피해. 임시 값: 배불뚝이(150)가 한 번에 쓰러진다.")]
        [SerializeField, Min(0)] private int damage = 150;

        [Tooltip("낙하 범위의 반지름, m. 임시 값: 매달린 상자의 폭과 비슷하다.")]
        [SerializeField, Min(0.1f)] private float radius = 2.5f;

        [Tooltip("라운드마다 켜는 자리. 첫 줄이 1라운드다. 줄보다 뒤의 라운드는 마지막 줄을 쓴다.")]
        [SerializeField] private RoundSpots[] rounds = Array.Empty<RoundSpots>();

        public IcicleSettings ToSettings()
        {
            return new IcicleSettings(maxHealth, formingTime, warningTime, regrowTime, damage, radius);
        }

        /// <summary>그 라운드(1부터)에 그 자리(1부터)를 켜는지. 라운드 목록이 비어 있으면 모두 켠다.</summary>
        public bool IsOn(int round, int spot)
        {
            if (rounds.Length == 0)
            {
                return true;
            }

            var spots = rounds[Mathf.Clamp(round, 1, rounds.Length) - 1].spots;
            return spots != null && Array.IndexOf(spots, spot) >= 0;
        }
    }
}
