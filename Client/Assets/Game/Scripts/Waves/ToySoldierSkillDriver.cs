using System.Collections.Generic;
using Game.Core;
using Game.Data;
using Game.Enemies;
using Game.Runtime;
using UnityEngine;

namespace Game.Waves
{
    /// <summary>
    /// 장난감 병정의 기술(#354). 북 소환: 앞에 북을 하나 놓는다. 북은 하나만 두므로, 남아 있으면 부서질 때까지 기다린다.
    /// 병정 집결: 둘레에 병정 모자를 쓴 배불뚝이를 소환한다. 살아 있는 적의 동시 상한을 넘지 않는 만큼만 나온다.
    /// </summary>
    public sealed class ToySoldierSkillDriver : BossSkillDriver
    {
        private const float DrumDistance = 2.5f;
        private const float SoldierDistance = 2.8f;

        private readonly List<Vector3> spots = new List<Vector3>();
        private ToySoldierSkillsAsset skills;
        private Unit drum;

        protected override bool CanUseSkill => skills.Drum != null && (drum == null || drum.IsRemoved
                                                                       || drum.State != UnitLifeState.Alive);

        protected override bool CanUseUltimate => skills.Soldier != null && Spawner.AliveEnemyCount < skills.MaxAliveEnemies;

        protected override bool Accept(BossSkillsAsset asset)
        {
            skills = asset as ToySoldierSkillsAsset;
            drum = null;
            return skills != null;
        }

        protected override void UseSkill()
        {
            FindSpots(skills.Drum, DrumDistance, 1);
            // 둘레가 모두 막혔으면 보스 자리에 놓는다. 겹친 몸은 서로 밀려난다.
            var position = spots.Count > 0 ? spots[0] : transform.position;
            drum = Spawner.Summon(skills.Drum, position, transform.rotation, Spawner.PlayerScale);
            if (drum != null && UnitLink.TryFind(drum, out var link) && link.TryGetComponent<BoostDrum>(out var body))
            {
                body.Initialize(Context, skills.ToBoostSettings());
            }
        }

        protected override void UseUltimate()
        {
            var count = Mathf.Min(PlayerCountScaling.ScaleCount(skills.SoldierCount, Spawner.PlayerScale),
                skills.MaxAliveEnemies - Spawner.AliveEnemyCount);
            var spawner = Spawner;
            var soldier = skills.Soldier;
            FindSpots(soldier, SoldierDistance, count);
            for (var index = 0; index < count; index++)
            {
                // 빈자리가 모자라면 찾은 자리를 돌려 쓴다. 겹친 몸은 걸어 나오며 풀린다.
                var position = spots.Count > 0 ? spots[index % spots.Count] : transform.position;
                spawner.Summon(soldier, position, transform.rotation);
            }
        }

        private void FindSpots(EnemyTypeAsset type, float distance, int count)
        {
            var body = type.Prefab != null ? type.Prefab.GetComponent<CharacterController>() : null;
            GroundSpots.Find(transform.position, transform.forward, distance, body != null ? body.radius : 0.5f,
                body != null ? body.height : 2f, count, spots);
        }
    }
}
