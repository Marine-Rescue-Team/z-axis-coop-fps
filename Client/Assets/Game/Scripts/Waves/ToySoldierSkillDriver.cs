using System.Collections.Generic;
using Game.Core;
using Game.Data;
using Game.Enemies;
using Game.Runtime;
using UnityEngine;

namespace Game.Waves
{
    /// <summary>
    /// 장난감 병정의 기술(#354). 북 소환: 앞에 북을 하나 놓는다. 북은 맵에 하나만 두므로, 남아 있으면(앞 라운드의
    /// 병정이 놓은 것도) 부서질 때까지 기다린다.
    /// 병정 집결: 둘레에 병정 모자를 쓴 배불뚝이를 소환한다. 살아 있는 적의 동시 상한을 넘지 않는 만큼만 나온다.
    /// </summary>
    public sealed class ToySoldierSkillDriver : BossSkillDriver
    {
        private const float DrumDistance = 2.5f;
        private const float SoldierDistance = 2.8f;

        private readonly List<Vector3> spots = new List<Vector3>();
        private ToySoldierSkillsAsset skills;
        private readonly List<Unit> enemies = new List<Unit>();

        protected override bool CanUseSkill => skills.Drum != null && !HasDrum();

        protected override bool CanUseUltimate => skills.Soldier != null && Spawner.AliveEnemyCount < skills.MaxAliveEnemies;

        protected override bool Accept(BossSkillsAsset asset)
        {
            skills = asset as ToySoldierSkillsAsset;
            return skills != null;
        }

        protected override bool UseSkill()
        {
            FindSpots(skills.Drum, DrumDistance, 1);
            if (spots.Count == 0)
            {
                return false;
            }

            var drum = Spawner.Summon(skills.Drum, spots[0], transform.rotation, Spawner.PlayerScale);
            if (drum != null && UnitLink.TryFind(drum, out var link) && link.TryGetComponent<BoostDrum>(out var body))
            {
                body.Initialize(Context, skills.ToBoostSettings());
            }

            return true;
        }

        protected override bool UseUltimate()
        {
            var count = Mathf.Min(PlayerCountScaling.ScaleCount(skills.SoldierCount, Spawner.PlayerScale),
                skills.MaxAliveEnemies - Spawner.AliveEnemyCount);
            var spawner = Spawner;
            var owner = Owner;
            var soldier = skills.Soldier;
            FindSpots(soldier, SoldierDistance, count);
            var rotation = transform.rotation;

            // 겹쳐 나오면 서로 끼므로 빈자리가 모자라면 있는 만큼만 나온다. 나오는 도중 이 보스가 사라지면(판 재시작) 새 판에 내보내지 않게 멈춘다.
            for (var index = 0; index < spots.Count && ReferenceEquals(Owner, owner); index++)
            {
                spawner.Summon(soldier, spots[index], rotation);
            }

            return spots.Count > 0;
        }

        private bool HasDrum()
        {
            Context.Registry.GetUnits(Team.Enemy, UnitLifeState.Alive, enemies);
            var found = false;
            foreach (var enemy in enemies)
            {
                found |= UnitLink.TryFind(enemy, out var link) && link.TryGetComponent<BoostDrum>(out _);
            }

            enemies.Clear();
            return found;
        }

        private void FindSpots(EnemyTypeAsset type, float distance, int count)
        {
            var body = type.Prefab != null ? type.Prefab.GetComponent<CharacterController>() : null;
            GroundSpots.Find(transform.position, transform.forward, distance, body != null ? body.radius : 0.5f,
                body != null ? body.height : 2f, count, spots);
        }
    }
}
