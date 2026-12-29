using System.Collections.Generic;
using Game.Core;
using Game.Runtime;
using UnityEngine;

namespace Game.MatchFlow
{
    /// <summary>
    /// 맵의 고드름(#359)을 판에 맞춰 돌린다. 맵 프리팹의 Icicles에 하나 있고 자식 IcicleLink를 순서대로 1번부터 센다.
    /// 라운드마다 켤 자리를 정하고, 떨어지면 범위 안의 살아 있는 플레이어와 적(보스 포함) 모두에게 같은 피해를 준다. 거점은 피해를 받지 않는다.
    /// 판을 가진 쪽(서버, 혼자 하는 판)에서만 돈다. 클라에는 진행 중인 판이 없어 아무 일도 하지 않고, 상태는 DeviceSync가 넣는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class IcicleField : MonoBehaviour
    {
        // 떨어지는 바닥에서 이만큼(m) 아래위까지 맞는다. 점프한 사람은 맞고 2층에 있는 사람은 맞지 않는다.
        private const float HeightBelow = 1f;
        private const float HeightAbove = 3f;

        private static readonly Team[] Teams = { Team.Player, Team.Enemy };

        private readonly List<Unit> targets = new List<Unit>();
        private readonly List<Unit> found = new List<Unit>();
        private IcicleLink[] links;
        private MatchRunner runner;
        private Match match;

        private void Awake()
        {
            links = GetComponentsInChildren<IcicleLink>(true);
            foreach (var link in links)
            {
                var spot = link;
                link.Icicle.Landed += _ => Land(spot);
            }
        }

        private void Update()
        {
            if (runner == null)
            {
                runner = FindAnyObjectByType<MatchRunner>();
            }

            if (runner != null)
            {
                Step(runner.Current, runner.Rounds?.Round ?? 1, Time.deltaTime);
            }
        }

        internal void Step(Match current, int round, float deltaTime)
        {
            var running = current != null && current.State == MatchState.InProgress;
            if (!ReferenceEquals(match, current) || (match != null && !running))
            {
                // 새 판이거나 판이 끝났다. 끝난 뒤에 낙하 표시가 멈춘 채 남지 않게 모두 끈다.
                match = current;
                foreach (var link in links)
                {
                    link.Icicle.Reset();
                }
            }

            for (var i = 0; i < links.Length && running; i++)
            {
                if (links[i].Settings.IsOn(round, i + 1))
                {
                    links[i].Icicle.TurnOn();
                }
                else
                {
                    links[i].Icicle.TurnOff();
                }

                links[i].Icicle.Tick(deltaTime);

                // 떨어진 피해로 판이 끝나면 나머지는 흘리지 않는다.
                running = match.State == MatchState.InProgress;
            }
        }

        private void Land(IcicleLink link)
        {
            var settings = link.Icicle.Settings;
            var center = link.GroundPoint;
            targets.Clear();
            foreach (var team in Teams)
            {
                match.Registry.GetUnits(team, UnitLifeState.Alive, found);
                foreach (var unit in found)
                {
                    var away = unit.Position.ToUnity() - center;
                    if (away.y >= -HeightBelow && away.y <= HeightAbove
                        && new Vector2(away.x, away.z).sqrMagnitude <= settings.Radius * settings.Radius)
                    {
                        targets.Add(unit);
                    }
                }
            }

            foreach (var unit in targets)
            {
                // 이 피해로 판이 끝났으면 나머지는 더 다치지 않는다.
                if (match.State != MatchState.InProgress)
                {
                    return;
                }

                var outward = unit.Position.ToUnity() - center;
                outward.y = 0f;
                unit.TakeDamage(new DamageInfo(settings.Damage, DamageKind.TerrainDevice, null, outward.ToNumerics()));
            }
        }
    }
}
