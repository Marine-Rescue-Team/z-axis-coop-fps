using System;
using System.Collections.Generic;
using Game.Core;
using Game.Runtime;

namespace Game.Hud
{
    /// <summary>
    /// HUD에 그릴 값. 거점·플레이어·웨이브 진행·라운드 진행의 읽기 전용 뷰에서 그 순간의 값만 읽어 만든다. 규칙은 바꾸지 않는다.
    /// 화면과 상관없는 계산이라 UnityEngine을 쓰지 않는다.
    /// </summary>
    public readonly struct HudReadout
    {
        /// <summary>내 체력. 플레이어가 없거나 게임에서 빠졌으면 보이지 않는다.</summary>
        public HudBar Player { get; }

        /// <summary>내가 쓰러져 있는지. Player가 보일 때만 의미 있다.</summary>
        public bool PlayerDowned { get; }

        /// <summary>거점 체력. 거점(판)이 없으면 보이지 않는다.</summary>
        public HudBar Base { get; }

        /// <summary>웨이브 진행. 웨이브 진행이 없거나 웨이브가 0개인 라운드면 보이지 않는다.</summary>
        public HudWave Wave { get; }

        /// <summary>지금 라운드와 시작·종료 연출. 라운드 진행이 없으면(판 계획이 없는 개발 씬) 보이지 않는다.</summary>
        public HudRound Round { get; }

        /// <summary>라운드 시작 연출을 보이는 시간, 초(기획서: 2초 동안 "n라운드 시작").</summary>
        public const float RoundStartAnnouncementDuration = 2f;

        private HudReadout(HudBar player, bool playerDowned, HudBar baseBar, HudWave wave, HudRound round)
        {
            Player = player;
            PlayerDowned = playerDowned;
            Base = baseBar;
            Wave = wave;
            Round = round;
        }

        /// <param name="gate">지금 판의 거점. null이면 거점을 보이지 않는다.</param>
        /// <param name="player">내 플레이어. null이거나 제거됐으면 내 체력을 보이지 않는다.</param>
        /// <param name="waves">지금 판의 웨이브 진행. null이면 웨이브를 보이지 않는다.</param>
        /// <param name="rounds">지금 판의 라운드 진행. null이면 라운드와 연출을 보이지 않는다.</param>
        /// <param name="match">
        /// 지금 판의 상태(#202). 판이 끝났으면 라운드 시작·종료 연출을 보이지 않는다(결과 화면이 대신한다). null이면 보지 않는다.
        /// </param>
        public static HudReadout From(IGateView gate, IUnitView player, IWaveView waves, IRoundView rounds = null,
            IMatchStateView match = null)
        {
            var showPlayer = player != null && !player.IsRemoved;
            var playerBar = showPlayer ? new HudBar(player.CurrentHealth, player.MaxHealth) : default;
            var downed = showPlayer && player.State == UnitLifeState.Downed;

            var baseBar = gate != null ? new HudBar(gate.CurrentDurability, gate.MaxDurability) : default;

            // 웨이브가 없는 라운드는 보여줄 진행이 없다.
            var wave = waves != null && waves.WaveCount > 0 ? new HudWave(waves.CurrentWave, waves.WaveCount, waves.Cycle) : default;
            var ended = match != null && match.IsEnded;
            return new HudReadout(playerBar, downed, baseBar, wave, ReadRound(rounds, ended));
        }

        /// <summary>
        /// 팀원 목록(#202)에서 보일 팀원만 차례대로 results에 담는다(results는 먼저 비운다).
        /// 뷰가 없거나 유닛이 없거나 게임에서 빠진 팀원은 뺀다. 목록 길이에 기대지 않는다. teammates가 null이면 아무도 담지 않는다.
        /// </summary>
        public static void ReadTeammates(IReadOnlyList<ITeammateView> teammates, List<HudTeammate> results)
        {
            results.Clear();
            if (teammates == null)
            {
                return;
            }

            for (var index = 0; index < teammates.Count; index++)
            {
                var teammate = HudTeammate.From(teammates[index]);
                if (teammate.Visible)
                {
                    results.Add(teammate);
                }
            }
        }

        // 기획서 "한 판의 흐름": 라운드 시작 뒤 2초 동안 "n라운드 시작", 1, 2라운드의 보스 처치 뒤 2초 전환 동안 "n라운드 종료"와
        // n+1라운드 시작 안내. 전환은 마지막이 아닌 라운드에만 오고 그 길이가 기획서의 2초다(RoundFlow.TransitionDuration).
        // 최종전의 보스를 처치한 뒤(Cleared)에는 연출이 없다(승리 화면은 따로 한다).
        // 판이 끝났으면(matchEnded) 연출 도중이었어도 지운다. 끝난 판은 시간이 흐르지 않아 연출이 재시작 전까지 남기 때문이다.
        private static HudRound ReadRound(IRoundView rounds, bool matchEnded)
        {
            if (rounds == null || rounds.RoundCount <= 0)
            {
                return default;
            }

            var announcement = HudRoundAnnouncement.None;
            if (rounds.Section == RoundSection.Normal && rounds.NormalElapsed < RoundStartAnnouncementDuration)
            {
                announcement = HudRoundAnnouncement.Start;
            }
            else if (rounds.Section == RoundSection.Transition && rounds.Round < rounds.RoundCount)
            {
                announcement = HudRoundAnnouncement.End;
            }

            return new HudRound(rounds.Round, rounds.RoundCount, matchEnded ? HudRoundAnnouncement.None : announcement);
        }

        /// <summary>current / max를 0~1로 자른 값. max가 0 이하이면 0.</summary>
        public static float Ratio(int current, int max)
        {
            if (max <= 0)
            {
                return 0f;
            }

            return Math.Clamp((float)current / max, 0f, 1f);
        }
    }

    /// <summary>체력 막대 하나의 값. default는 보이지 않는 막대다.</summary>
    public readonly struct HudBar
    {
        public bool Visible { get; }
        public int Current { get; }
        public int Max { get; }

        /// <summary>막대를 채울 비율, 0~1.</summary>
        public float Ratio { get; }

        public HudBar(int current, int max)
        {
            Visible = true;
            Current = current;
            Max = max;
            Ratio = HudReadout.Ratio(current, max);
        }
    }

    /// <summary>웨이브 진행 표시의 값. default는 보이지 않는 표시다.</summary>
    public readonly struct HudWave
    {
        public bool Visible { get; }

        /// <summary>마지막으로 시작한 웨이브 번호(1부터). 지금 회차의 첫 웨이브 전이면 0.</summary>
        public int Number { get; }

        public int Count { get; }

        /// <summary>반복 회차(IWaveView.Cycle). 처음 회차는 0이다.</summary>
        public int Cycle { get; }

        /// <summary>지금 회차의 첫 웨이브가 아직 시작되지 않았다.</summary>
        public bool IsBeforeFirstWave => Number == 0;

        public HudWave(int number, int count, int cycle)
        {
            Visible = true;
            Count = Math.Max(0, count);
            Number = Math.Clamp(number, 0, Count);
            Cycle = Math.Max(0, cycle);
        }
    }

    /// <summary>팀원 줄 하나의 값(#202). default는 보이지 않는 줄이다.</summary>
    public readonly struct HudTeammate
    {
        /// <summary>이름이 비어 있을 때 보일 이름.</summary>
        public const string DefaultName = "팀원";

        public bool Visible { get; }

        public string Name { get; }

        public HudBar Health { get; }

        /// <summary>쓰러져 있는지.</summary>
        public bool Downed { get; }

        private HudTeammate(string name, HudBar health, bool downed)
        {
            Visible = true;
            Name = name;
            Health = health;
            Downed = downed;
        }

        /// <param name="teammate">팀원. null이거나 유닛이 없거나 게임에서 빠졌으면 보이지 않는다.</param>
        public static HudTeammate From(ITeammateView teammate)
        {
            var unit = teammate?.Unit;
            if (unit == null || unit.IsRemoved)
            {
                return default;
            }

            var name = string.IsNullOrEmpty(teammate.Name) ? DefaultName : teammate.Name;
            return new HudTeammate(name, new HudBar(unit.CurrentHealth, unit.MaxHealth),
                unit.State == UnitLifeState.Downed);
        }
    }

    /// <summary>라운드 연출의 종류.</summary>
    public enum HudRoundAnnouncement
    {
        None,

        /// <summary>"n라운드 시작". 라운드 시작 뒤 2초 동안.</summary>
        Start,

        /// <summary>"n라운드 종료"와 n+1라운드 시작 안내. 1, 2라운드의 보스 처치 뒤 2초 전환 동안.</summary>
        End,
    }

    /// <summary>라운드 표시의 값. default는 보이지 않는 표시다.</summary>
    public readonly struct HudRound
    {
        public bool Visible { get; }

        /// <summary>지금 라운드 번호(1부터). 전환 중에는 끝난 라운드의 번호다.</summary>
        public int Number { get; }

        public int Count { get; }

        /// <summary>지금 보일 연출. 종료 연출이면 다음 라운드는 Number + 1이다.</summary>
        public HudRoundAnnouncement Announcement { get; }

        public HudRound(int number, int count, HudRoundAnnouncement announcement)
        {
            Visible = true;
            Count = Math.Max(0, count);
            Number = Math.Clamp(number, 0, Count);
            Announcement = announcement;
        }
    }
}
