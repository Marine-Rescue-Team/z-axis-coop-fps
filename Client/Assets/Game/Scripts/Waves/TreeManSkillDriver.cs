using System.Collections.Generic;
using Game.Core;
using Game.Data;
using Game.Enemies;
using Game.Runtime;
using UnityEngine;

namespace Game.Waves
{
    /// <summary>
    /// 트리 맨의 기술(#355). 전구 장식 그랩: 닿을 수 있는 플레이어 가운데 무작위 한 명에게 던진다(BulbGrab). 없으면 생길 때까지 기다린다.
    /// 별 장식: 머리 위에 별을 띄운다(StarOrnament). 이미 별이 떠 있거나 모두가 별로 보이는 동안에는 다시 쓰지 않는다.
    /// </summary>
    [RequireComponent(typeof(BulbGrab))]
    public sealed class TreeManSkillDriver : BossSkillDriver
    {
        private readonly List<Unit> players = new List<Unit>();
        private TreeManSkillsAsset skills;
        private BulbGrab grab;
        private Unit star;

        protected override bool CanUseSkill => !grab.IsBusy && FindTargets() > 0;

        protected override bool CanUseUltimate => skills.Star != null && !StarVision.Of(Context).IsActive
                                                  && (star == null || star.IsRemoved || star.State != UnitLifeState.Alive);

        protected override bool Accept(BossSkillsAsset asset)
        {
            skills = asset as TreeManSkillsAsset;
            star = null;
            return skills != null;
        }

        protected override void OnInitialized()
        {
            grab = GetComponent<BulbGrab>();
            grab.Initialize(Context, skills.ToGrabSettings());
        }

        protected override bool UseSkill()
        {
            if (FindTargets() == 0)
            {
                return false;
            }

            grab.Begin(players[Random.Range(0, players.Count)]);
            return true;
        }

        protected override bool UseUltimate()
        {
            var height = GetComponent<CharacterController>().height;
            star = Spawner.Summon(skills.Star, transform.position + Vector3.up * height, transform.rotation, Spawner.PlayerScale);
            if (star != null && UnitLink.TryFind(star, out var link) && link.TryGetComponent<StarOrnament>(out var ornament))
            {
                ornament.Initialize(GetComponent<UnitLink>(), height, skills.StarDuration, StarVision.Of(Context),
                    skills.Star.Id, skills.DisguiseDuration);
            }

            return star != null;
        }

        private int FindTargets()
        {
            Context.Registry.GetUnits(Team.Player, UnitLifeState.Alive, players);
            players.RemoveAll(player => !grab.CanReach(player));
            return players.Count;
        }
    }
}
