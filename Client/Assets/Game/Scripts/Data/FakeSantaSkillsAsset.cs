using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Data
{
    /// <summary>가짜 산타의 썰매 소환(스킬)과 루돌프 머신건(궁극기) 수치(#356). 재소환은 판 계획의 보스 목록이 한다.</summary>
    [CreateAssetMenu(fileName = "FakeSantaSkills", menuName = "Game/Boss Skills/Fake Santa")]
    public sealed class FakeSantaSkillsAsset : BossSkillsAsset
    {
        [Header("썰매 소환")]
        [Tooltip("바닥에 경로를 알린 뒤 떠날 때까지의 시간, 초.")]
        [SerializeField, Min(0.01f)] private float warningTime = 1f;

        [Tooltip("썰매가 가는 가장 먼 거리, m. 이 안에 보이는 플레이어가 있어야 쓴다.")]
        [SerializeField, Min(0.01f)] private float distance = 24f;

        [Tooltip("썰매의 속도, 초당 m.")]
        [SerializeField, Min(0.01f)] private float speed = 16f;

        [Tooltip("처음 부딪힌 플레이어가 받는 피해.")]
        [SerializeField, Min(1)] private int damage = 30;

        [Tooltip("끌려가다 벽, 상자, 얼음 기둥에 부딪히면 더 받는 피해.")]
        [SerializeField, Min(1)] private int crashDamage = 70;

        [Tooltip("끌려가다 벽, 상자, 얼음 기둥에 부딪히면 기절하는 시간, 초.")]
        [SerializeField, Min(0.01f)] private float crashStun = 2f;

        [Header("루돌프 머신건")]
        [Tooltip("터렛의 적 종류. 움직이지 않는 원거리 적이다. 체력은 보스처럼 인원별로 줄어든다.")]
        [SerializeField] private EnemyTypeAsset turret;

        [Tooltip("터렛이 서 있는 시간, 초.")]
        [SerializeField, Min(0.01f)] private float turretDuration = 8f;

        public EnemyTypeAsset Turret => turret;
        public float TurretDuration => turretDuration;

        public override IEnumerable<EnemyTypeAsset> SummonedTypes => new[] { turret };

        public SantaSledSettings ToSledSettings()
        {
            return new SantaSledSettings(warningTime, distance, speed, damage, crashDamage, crashStun);
        }
    }
}
