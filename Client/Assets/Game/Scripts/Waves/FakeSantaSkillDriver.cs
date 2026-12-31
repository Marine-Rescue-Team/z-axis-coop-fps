using System.Collections.Generic;
using Game.Core;
using Game.Data;
using Game.Enemies;
using Game.Runtime;
using UnityEngine;

namespace Game.Waves
{
    /// <summary>
    /// 가짜 산타의 기술(#356). 썰매 소환: 거리 안에 보이는 플레이어 가운데 무작위 한 명이 있는 쪽으로 보낸다(SantaSled). 없으면 기다린다.
    /// 루돌프 머신건: 둘레 빈자리에 터렛을 하나 놓는다. 터렛은 움직이지 않는 원거리 적이고, 정한 시간이 지나면 사라진다(UnitLifetime).
    /// 재소환은 판 계획의 최종전 보스 목록이 한다.
    /// </summary>
    [RequireComponent(typeof(SantaSled))]
    public sealed class FakeSantaSkillDriver : BossSkillDriver
    {
        private const float TurretDistance = 2.5f;

        private readonly List<Unit> players = new List<Unit>();
        private readonly List<Vector3> spots = new List<Vector3>();
        private FakeSantaSkillsAsset skills;
        private SantaSled sled;
        private Unit turret;

        protected override bool CanUseSkill => !sled.IsBusy && FindTargets() > 0;

        protected override bool CanUseUltimate => skills.Turret != null
                                                  && (turret == null || turret.IsRemoved || turret.State != UnitLifeState.Alive);

        protected override bool Accept(BossSkillsAsset asset)
        {
            skills = asset as FakeSantaSkillsAsset;
            turret = null;
            return skills != null;
        }

        protected override void OnInitialized()
        {
            sled = GetComponent<SantaSled>();
            sled.Initialize(Context, skills.ToSledSettings());
        }

        protected override bool UseSkill()
        {
            if (FindTargets() == 0)
            {
                return false;
            }

            sled.Begin(players[Random.Range(0, players.Count)]);
            return true;
        }

        protected override bool UseUltimate()
        {
            var body = skills.Turret.Prefab != null ? skills.Turret.Prefab.GetComponent<CharacterController>() : null;
            GroundSpots.Find(transform.position, transform.forward, TurretDistance, body != null ? body.radius : 0.5f,
                body != null ? body.height : 2f, 1, spots);
            if (spots.Count == 0)
            {
                return false;
            }

            turret = Spawner.Summon(skills.Turret, spots[0], transform.rotation, Spawner.PlayerScale);
            if (turret != null && UnitLink.TryFind(turret, out var link) && link.TryGetComponent<UnitLifetime>(out var lifetime))
            {
                lifetime.Begin(skills.TurretDuration);
            }

            return turret != null;
        }

        private int FindTargets()
        {
            Context.Registry.GetUnits(Team.Player, UnitLifeState.Alive, players);
            players.RemoveAll(player => !sled.CanReach(player));
            return players.Count;
        }
    }
}
