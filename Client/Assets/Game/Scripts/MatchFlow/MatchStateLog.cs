using System;
using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.MatchFlow
{
    /// <summary>
    /// 빌드한 실행 파일에서 한 판이 실제로 도는지 Player.log로 확인하기 위한 로그.
    /// 개발 빌드(에디터 포함)이거나 실행 인자에 -matchLog가 있을 때만 "[Match] ..." 줄을 남긴다. 그 밖에는 아무 일도 하지 않는다.
    /// 같은 오브젝트의 MatchRunner를 듣는다. 재시작하면 이전 판의 구독을 풀고 새 판에 다시 붙는다.
    /// 라운드 진행(MatchRunner.Rounds)이 있으면 라운드와 구간이 바뀔 때마다 "[Match] round n/N Section" 줄을 남기고,
    /// 상태 줄에도 그때의 라운드와 구간을 붙인다.
    /// </summary>
    [RequireComponent(typeof(MatchRunner))]
    public sealed class MatchStateLog : MonoBehaviour
    {
        public const string CommandLineFlag = "-matchLog";

        private MatchRunner runner;
        private Match subscribedMatch;
        private RoundFlow subscribedRounds;

        private void Awake()
        {
            if (!IsEnabled())
            {
                enabled = false;
                return;
            }

            // MatchRunner는 자기 Start에서 판을 만든다. 그보다 먼저 듣기 시작한다.
            runner = GetComponent<MatchRunner>();
            runner.MatchCreated += OnMatchCreated;
            if (runner.Current != null)
            {
                OnMatchCreated(runner);
            }
        }

        private void OnDestroy()
        {
            if (runner != null)
            {
                runner.MatchCreated -= OnMatchCreated;
            }

            Subscribe(null, null);
        }

        private void OnMatchCreated(MatchRunner createdBy)
        {
            Subscribe(createdBy.Current, createdBy.Rounds);
            // MatchRunner는 판을 시작한 뒤에 MatchCreated를 부르므로 시작 전환(InProgress)은 이미 지나갔다. 지금 상태를 함께 남긴다.
            Debug.Log("[Match] created");
            // 라운드 진행이 있으면 이 줄에 처음 라운드와 구간(round 1/N Normal)이 함께 붙는다.
            LogState(createdBy.Current, createdBy.Current.State);
        }

        private void OnStateChanged(Match match, MatchState state)
        {
            LogState(match, state);
        }

        private static void OnSectionChanged(RoundFlow rounds)
        {
            Debug.Log($"[Match] {DescribeRound(rounds)}");
        }

        private void Subscribe(Match match, RoundFlow rounds)
        {
            if (subscribedMatch != null)
            {
                subscribedMatch.StateChanged -= OnStateChanged;
            }

            if (subscribedRounds != null)
            {
                subscribedRounds.SectionChanged -= OnSectionChanged;
            }

            subscribedMatch = match;
            subscribedRounds = rounds;
            if (subscribedMatch != null)
            {
                subscribedMatch.StateChanged += OnStateChanged;
            }

            if (subscribedRounds != null)
            {
                subscribedRounds.SectionChanged += OnSectionChanged;
            }
        }

        private void LogState(Match match, MatchState state)
        {
            // 끝난 상태(Won, Lost)에만 끝난 이유를 붙인다. 판은 한 번 끝나면 다시 바뀌지 않으므로 EndReason이 그 이유다.
            var details = new List<string>();
            if (state == MatchState.Won || state == MatchState.Lost)
            {
                details.Add(match.EndReason.ToString());
            }

            if (subscribedRounds != null && ReferenceEquals(match, subscribedMatch))
            {
                details.Add(DescribeRound(subscribedRounds));
            }

            Debug.Log(details.Count > 0 ? $"[Match] state {state} ({string.Join(", ", details)})" : $"[Match] state {state}");
        }

        /// <summary>"round 2/3 Boss" 형식(라운드 번호/라운드 수, 구간).</summary>
        private static string DescribeRound(RoundFlow rounds)
        {
            return $"round {rounds.Round}/{rounds.RoundCount} {rounds.Section}";
        }

        /// <summary>"[Match]" 같은 확인용 로그를 남길지. 개발 빌드(에디터 포함)이거나 실행 인자에 -matchLog가 있으면 true.</summary>
        public static bool IsEnabled()
        {
            if (Debug.isDebugBuild)
            {
                return true;
            }

            foreach (var arg in Environment.GetCommandLineArgs())
            {
                if (string.Equals(arg, CommandLineFlag, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
