using System.Collections.Generic;
using Game.Core;

namespace Game.Runtime
{
    /// <summary>
    /// 권한이 없는 내 캐릭터의 무기 예측(#193, PlayerWeapon이 쓴다). 보고한 동작에 번호를 매겨 답이 올 때까지 들고 있다가
    /// 결과의 짝을 찾고, 권한 쪽의 탄·재장전 상태와 어긋났을 때만 내 Attack을 맞춘다.
    /// </summary>
    internal sealed class WeaponPrediction
    {
        private readonly List<Entry> pending = new List<Entry>();
        private int lastNumber;

        // 내 재장전이 먼저 끝났는지. 권한 쪽은 보고를 받고 시작하므로 늦게 끝나는 것이 정상이다.
        private bool reloadCompleted;

        /// <summary>답을 기다리는 동작 수. 테스트용.</summary>
        public int PendingCount => pending.Count;

        /// <summary>다음 동작의 번호. 새 Attack이 돼도 이어서 센다(먼저 보낸 보고의 답과 섞이지 않게).</summary>
        public int NextNumber()
        {
            return ++lastNumber;
        }

        public void AddShot(int number, bool usedAmmo, PlayerShot shot)
        {
            pending.Add(new Entry { Number = number, UsedAmmo = usedAmmo, Shot = shot });
        }

        public void AddReload(int number)
        {
            reloadCompleted = false;
            pending.Add(new Entry { Number = number, IsReload = true });
        }

        public void OnReloaded()
        {
            reloadCompleted = true;
        }

        /// <summary>답이 온 발을 꺼낸다. 그 번호의 발이 없으면(이미 정리됐거나 재장전) false.</summary>
        public bool TakeShot(int number, out PlayerShot shot)
        {
            var index = pending.FindIndex(entry => entry.Number == number);
            shot = index >= 0 ? pending[index].Shot : default;
            var found = index >= 0 && !pending[index].IsReload;
            if (index >= 0)
            {
                pending.RemoveAt(index);
            }

            return found;
        }

        /// <summary>
        /// 권한 쪽 상태(state.SettledNumber번까지 반영)에 아직 반영되지 않은 내 동작을 차례로 얹어 지금 있어야 할 상태를 구하고, 다르면 맞춘다.
        /// 그래서 보고가 가는 중이라 생기는 차이로는 탄 수가 바뀌지 않는다.
        /// </summary>
        public void Reconcile(Attack attack, WeaponState state)
        {
            pending.RemoveAll(entry => entry.Number <= state.SettledNumber);
            var magazine = attack.Definition.MagazineSize;
            var ammo = state.Ammo;
            var reloading = state.IsReloading;
            var progress = state.ReloadProgress;
            foreach (var entry in pending)
            {
                if (entry.IsReload)
                {
                    reloading = true;
                    progress = 0f;
                    continue;
                }

                // 재장전 뒤에 쏜 발이면 그 재장전은 끝난 것이다.
                if (reloading)
                {
                    reloading = false;
                    ammo = magazine;
                }

                if (entry.UsedAmmo && ammo > 0)
                {
                    ammo--;
                }
            }

            var same = reloading
                ? attack.IsReloading || (reloadCompleted && attack.Ammo == magazine)
                : !attack.IsReloading && attack.Ammo == ammo;
            if (!same)
            {
                attack.Restore(ammo, reloading, progress);
                reloadCompleted = false;
            }
        }

        /// <summary>기다리던 것을 버린다(새 Attack). 번호는 이어진다.</summary>
        public void Clear()
        {
            pending.Clear();
            reloadCompleted = false;
        }

        private struct Entry
        {
            public int Number;
            public bool IsReload;
            public bool UsedAmmo;
            public PlayerShot Shot;
        }
    }
}
