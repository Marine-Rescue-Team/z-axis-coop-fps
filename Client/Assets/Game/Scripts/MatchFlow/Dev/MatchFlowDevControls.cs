using Game.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.MatchFlow.Dev
{
    /// <summary>
    /// 한 판 진행을 확인하기 위한 개발용 임시 조작과 표시. 실제 게임 화면과 조작이 생기면 지운다.
    /// B: 거점에 피해, H: 플레이어에 작은 피해(부활 직후 무적 확인용), P: 플레이어를 쓰러뜨림, R: 재시작.
    /// </summary>
    [RequireComponent(typeof(MatchRunner))]
    public sealed class MatchFlowDevControls : MonoBehaviour
    {
        [SerializeField, Min(1)] private int baseDamagePerPress = 1000;
        [SerializeField, Min(1)] private int playerDamagePerPress = 10;

        private MatchRunner runner;

        // 자동 부활까지 남은 시간을 보이려고, 지금 플레이어가 마지막으로 쓰러진 시각을 여기서 기록한다.
        // 판이 Tick하는 시간과 같은 Time 기준이라 거의 맞지만, 판이 끝나면 판의 타이머는 멈추고 이 값은 멈추지 않는다.
        private float playerDownedTime;

        private void Awake()
        {
            runner = GetComponent<MatchRunner>();
            runner.MatchCreated += OnMatchCreated;
        }

        private void OnDestroy()
        {
            if (runner != null)
            {
                runner.MatchCreated -= OnMatchCreated;
            }
        }

        private void OnMatchCreated(MatchRunner createdBy)
        {
            // 버린 판의 플레이어는 따로 구독을 풀지 않는다. 핸들러가 지금 플레이어인지 확인한다.
            if (createdBy.Player != null)
            {
                createdBy.Player.Downed += OnPlayerDowned;
            }
        }

        private void OnPlayerDowned(Unit unit)
        {
            if (unit == runner.Player)
            {
                playerDownedTime = Time.time;
            }
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            var match = runner.Current;
            if (keyboard == null || match == null)
            {
                return;
            }

            if (keyboard.bKey.wasPressedThisFrame)
            {
                match.Base.TakeDamage(Damage(baseDamagePerPress));
            }

            if (keyboard.hKey.wasPressedThisFrame && runner.Player != null)
            {
                runner.Player.TakeDamage(Damage(playerDamagePerPress));
            }

            if (keyboard.pKey.wasPressedThisFrame && runner.Player != null)
            {
                runner.Player.TakeDamage(Damage(runner.Player.MaxHealth));
            }

            if (keyboard.rKey.wasPressedThisFrame)
            {
                runner.Restart();
            }
        }

        /// <summary>DamageInfo는 여기서만 만든다. 생성자가 바뀌면 이곳만 고친다.</summary>
        private static DamageInfo Damage(int amount)
        {
            // 피해 종류는 임시로 일반 공격. 실제로 거점을 깎는 것은 적의 공격이다.
            return new DamageInfo(amount, DamageKind.NormalAttack);
        }

        private void OnGUI()
        {
            var match = runner != null ? runner.Current : null;
            if (match == null)
            {
                return;
            }

            var player = runner.Player;
            var playerText = player == null
                ? "없음"
                : $"{player.CurrentHealth}/{player.MaxHealth} ({player.State}{(player.IsRemoved ? ", 제거됨" : "")})";

            GUILayout.BeginArea(new Rect(10, 10, 460, 260), GUI.skin.box);
            GUILayout.Label($"판 상태: {match.State}");
            GUILayout.Label($"끝난 이유: {match.EndReason}");
            GUILayout.Label($"거점: {match.Base.CurrentDurability}/{match.Base.MaxDurability}");
            GUILayout.Label($"플레이어: {playerText}");
            if (player != null)
            {
                var position = player.Position;
                GUILayout.Label($"플레이어 위치: ({position.X:0.##}, {position.Y:0.##}, {position.Z:0.##})");
                GUILayout.Label($"무적: {(player.IsInvincible ? $"{player.InvincibleRemaining:0.0}초 남음" : "없음")}");
                if (player.State == UnitLifeState.Downed && !player.IsRemoved && player.Definition.AutoRevive
                    && match.State == MatchState.InProgress)
                {
                    var reviveIn = Mathf.Max(0f, player.Definition.AutoReviveDelay - (Time.time - playerDownedTime));
                    GUILayout.Label($"자동 부활까지: {reviveIn:0.0}초");
                }
            }

            GUILayout.Label($"접속 인원: {match.ConnectedPlayerCount}");
            GUILayout.Label(
                $"B: 거점에 {baseDamagePerPress} 피해   H: 플레이어에 {playerDamagePerPress} 피해   P: 플레이어 쓰러뜨림   R: 재시작");
            GUILayout.EndArea();
        }
    }
}
