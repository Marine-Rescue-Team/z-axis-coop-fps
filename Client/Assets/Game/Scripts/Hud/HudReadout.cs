using System;
using Game.Core;

namespace Game.Hud
{
    /// <summary>
    /// HUD에 그릴 값. 판·플레이어·웨이브 진행에서 그 순간의 값만 읽어 만든다. 규칙은 바꾸지 않는다.
    /// 화면과 상관없는 계산이라 UnityEngine을 쓰지 않는다.
    /// </summary>
    public readonly struct HudReadout
    {
        /// <summary>내 체력. 플레이어가 없거나 게임에서 빠졌으면 보이지 않는다.</summary>
        public HudBar Player { get; }

        /// <summary>내가 쓰러져 있는지. Player가 보일 때만 의미 있다.</summary>
        public bool PlayerDowned { get; }

        /// <summary>거점 체력. 판이 없으면 보이지 않는다.</summary>
        public HudBar Base { get; }

        /// <summary>웨이브 진행. 웨이브 진행(WaveRunner)이 없거나 웨이브가 0개인 라운드면 보이지 않는다.</summary>
        public HudWave Wave { get; }

        private HudReadout(HudBar player, bool playerDowned, HudBar baseBar, HudWave wave)
        {
            Player = player;
            PlayerDowned = playerDowned;
            Base = baseBar;
            Wave = wave;
        }

        /// <param name="match">지금 판. null이면 거점을 보이지 않는다.</param>
        /// <param name="player">내 플레이어 유닛. null이거나 제거됐으면 내 체력을 보이지 않는다.</param>
        /// <param name="waves">지금 판의 웨이브 진행. null이면 웨이브를 보이지 않는다.</param>
        public static HudReadout From(Match match, Unit player, WaveRunner waves)
        {
            var showPlayer = player != null && !player.IsRemoved;
            var playerBar = showPlayer ? new HudBar(player.CurrentHealth, player.MaxHealth) : default;
            var downed = showPlayer && player.State == UnitLifeState.Downed;

            var gate = match?.Base;
            var baseBar = gate != null ? new HudBar(gate.CurrentDurability, gate.MaxDurability) : default;

            // 웨이브가 없는 라운드는 보여줄 진행이 없다.
            var wave = waves != null && waves.WaveCount > 0 ? new HudWave(waves.CurrentWave, waves.WaveCount, waves.Cycle) : default;
            return new HudReadout(playerBar, downed, baseBar, wave);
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

        /// <summary>반복 회차(WaveRunner.Cycle). 처음 회차는 0이다.</summary>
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
}
