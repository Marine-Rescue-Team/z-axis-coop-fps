using Game.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.MatchFlow.Dev
{
    /// <summary>
    /// 한 판 진행을 확인하기 위한 개발용 임시 조작과 표시. 실제 게임 화면과 조작이 생기면 지운다.
    /// B: 거점에 피해, P: 플레이어를 쓰러뜨림, R: 재시작.
    /// </summary>
    [RequireComponent(typeof(MatchRunner))]
    public sealed class MatchFlowDevControls : MonoBehaviour
    {
        [SerializeField, Min(1)] private int baseDamagePerPress = 1000;

        private MatchRunner runner;

        private void Awake()
        {
            runner = GetComponent<MatchRunner>();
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

            GUILayout.BeginArea(new Rect(10, 10, 400, 200), GUI.skin.box);
            GUILayout.Label($"판 상태: {match.State}");
            GUILayout.Label($"끝난 이유: {match.EndReason}");
            GUILayout.Label($"거점: {match.Base.CurrentDurability}/{match.Base.MaxDurability}");
            GUILayout.Label($"플레이어: {playerText}");
            GUILayout.Label($"접속 인원: {match.ConnectedPlayerCount}");
            GUILayout.Label($"B: 거점에 {baseDamagePerPress} 피해   P: 플레이어 쓰러뜨림   R: 재시작");
            GUILayout.EndArea();
        }
    }
}
