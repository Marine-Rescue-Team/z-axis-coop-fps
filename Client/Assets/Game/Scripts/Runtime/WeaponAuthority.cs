using System;
using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 권한 쪽(서버)이 다른 PC의 무기 보고를 확인하고 처리한다(#193, PlayerWeapon이 쓴다).
    /// 보고는 네트워크에서 몰려 도착하므로 온 순서대로 쌓아 두고, 그 플레이어의 Attack이 허용하는 때에 하나씩 처리한다.
    /// 연사 속도와 재장전 시간은 Attack이 지키고, 도착 간격이 들쭉날쭉한 것은 조금 늦게 처리될 뿐 거절되지 않는다.
    /// 계속 빨리 쏘면 쌓이는 양이 Capacity를 넘고, 넘은 보고는 TooFast로 거절한다.
    /// </summary>
    internal sealed class WeaponAuthority
    {
        /// <summary>쌓아 두는 보고의 상한. 초당 8발이면 4초 동안 밀린 양이다.</summary>
        internal const int Capacity = 32;

        /// <summary>사거리 확인의 여유, m. 쏜 사람과 대상의 위치가 쏜 PC에서 보던 것과 동기화 지연만큼 다르다.</summary>
        internal const float RangeSlack = 3f;

        // 이보다 많이 밀려 있으면(초당 8발이면 약 0.5초) 따라잡는다. 그 아래는 도착 간격이 들쭉날쭉한 정도다.
        private const int CatchUpBacklog = 4;
        private const float CatchUpRate = 1.1f;

        private static readonly List<Collider> TargetColliders = new List<Collider>();

        private readonly Queue<Entry> queue = new Queue<Entry>();
        private int lastReceived;

        /// <summary>처리하는 중인지. 이때 Attack이 올린 이벤트는 보고에서 나온 것이다.</summary>
        public bool IsJudging { get; private set; }

        /// <summary>쌓여 있는 보고 수. 테스트용.</summary>
        public int QueuedCount => queue.Count;

        /// <summary>
        /// Attack의 시간을 흘릴 빠르기. 보통 1이고, 보고가 많이 밀려 있는 동안만 조금 빠르다. 서버 프레임이 낮거나 멈췄다 풀려 잃은 시간을
        /// 쉬지 않고 쏘는 동안에도 되찾게 한다. 너무 빨리 쏘는 PC가 얻는 이득도 이 배율까지다.
        /// </summary>
        public float TimeRate => queue.Count > CatchUpBacklog ? CatchUpRate : 1f;

        /// <summary>몇 번 동작까지 처리했는지(WeaponState.SettledNumber).</summary>
        public int SettledNumber => queue.Count > 0 ? queue.Peek().Report.Number - 1 : lastReceived;

        /// <summary>보고를 쌓는다. 바로 거절하는 것은 judged로 알린다.</summary>
        public void Receive(Attack attack, WeaponReport report, Component target, Action<WeaponVerdict> judged)
        {
            lastReceived = report.Number;
            if (!report.IsFinite || (report.Action != WeaponAction.Shot && report.Action != WeaponAction.Reload))
            {
                // 잘못된 값은 다른 PC로 퍼뜨리지 않는다.
                Reject(attack, new WeaponReport(report.Number, report.Action), WeaponOutcome.Invalid, judged);
                return;
            }

            if (queue.Count >= Capacity)
            {
                Reject(attack, report, WeaponOutcome.TooFast, judged);
                return;
            }

            // 기다리는 동안 오브젝트가 풀에서 다시 쓰이거나 상자가 새로 생겨도 쏠 때의 대상만 맞게 지금 기억한다.
            var source = target != null ? target.GetComponent<IDamageableSource>() : null;
            queue.Enqueue(new Entry { Report = report, Target = target, Damageable = source?.Damageable });
        }

        /// <summary>
        /// 지금 처리할 수 있는 보고를 모두 처리한다. attack의 시간을 흘린 직후에 부른다. eye는 권한 쪽이 아는 쏜 사람의 눈 위치다.
        /// acting이 false면(판이 진행 중이 아님) 쌓인 것을 모두 거절한다.
        /// </summary>
        public void Step(Attack attack, Vector3 eye, bool acting, Action<WeaponVerdict> judged)
        {
            while (queue.Count > 0)
            {
                var report = queue.Peek().Report;
                var alive = acting && attack.Owner.State == UnitLifeState.Alive && !attack.Owner.IsRemoved
                                    && !attack.Owner.IsStunned;
                var outOfAmmo = attack.UsesAmmo && attack.Ammo == 0 && !attack.IsReloading;
                if (alive && report.Action == WeaponAction.Shot && !outOfAmmo && !attack.CanFire)
                {
                    // 발사 간격이나 재장전이 끝나기를 기다린다.
                    return;
                }

                var entry = queue.Dequeue();
                var damage = 0;
                var killed = false;
                WeaponOutcome outcome;
                IsJudging = true;
                try
                {
                    if (!alive)
                    {
                        outcome = WeaponOutcome.CannotAct;
                    }
                    else if (report.Action == WeaponAction.Reload)
                    {
                        outcome = attack.StartReload() ? WeaponOutcome.Accepted : WeaponOutcome.CannotReload;
                    }
                    else if (outOfAmmo)
                    {
                        outcome = WeaponOutcome.NoAmmo;
                    }
                    else if (!attack.TryFire())
                    {
                        outcome = WeaponOutcome.CannotAct;
                    }
                    else
                    {
                        outcome = ApplyHit(attack, entry, eye, out damage, out killed);
                    }
                }
                finally
                {
                    IsJudging = false;
                }

                judged(new WeaponVerdict(report, outcome, damage, killed, StateOf(attack)));
            }
        }

        public WeaponState StateOf(Attack attack)
        {
            return new WeaponState(SettledNumber, attack.Ammo, attack.IsReloading, attack.ReloadProgress);
        }

        /// <summary>쌓인 보고를 버린다. 번호는 이어진다(새 판의 새 Attack).</summary>
        public void Discard()
        {
            queue.Clear();
        }

        /// <summary>쌓인 보고를 버리고 번호도 처음부터 받는다(접속이 끊김).</summary>
        public void Reset()
        {
            queue.Clear();
            lastReceived = 0;
        }

        /// <summary>대상에 피해를 주고 결과를 돌려준다. 혼자 하는 판의 사격과 보고 처리가 함께 쓴다.</summary>
        public static WeaponOutcome ApplyHit(Attack attack, IDamageable target, float distance, HitZone zone,
            Vector3 direction, out int damage, out bool killed)
        {
            damage = 0;
            killed = false;
            var result = attack.ApplyHit(target, distance, zone, direction.ToNumerics());
            switch (result)
            {
                case AttackHitResult.Applied:
                    damage = attack.DamageAt(zone, distance);
                    killed = !target.CanBeDamaged;
                    return WeaponOutcome.Damaged;
                case AttackHitResult.SameTeam:
                    return WeaponOutcome.SameTeam;
                case AttackHitResult.OutOfRange:
                    return WeaponOutcome.OutOfRange;
                default:
                    return WeaponOutcome.TargetCannotBeDamaged;
            }
        }

        /// <summary>표시가 쓰는 명중 결과. 피해 대상을 맞힌 것이 아니거나 거절이면 null.</summary>
        public static AttackHitResult? HitResultOf(WeaponOutcome outcome)
        {
            switch (outcome)
            {
                case WeaponOutcome.Damaged:
                    return AttackHitResult.Applied;
                case WeaponOutcome.TargetCannotBeDamaged:
                    return AttackHitResult.TargetCannotBeDamaged;
                case WeaponOutcome.SameTeam:
                    return AttackHitResult.SameTeam;
                case WeaponOutcome.OutOfRange:
                    return AttackHitResult.OutOfRange;
                default:
                    return null;
            }
        }

        private static WeaponOutcome ApplyHit(Attack attack, Entry entry, Vector3 eye, out int damage, out bool killed)
        {
            damage = 0;
            killed = false;
            if (entry.Damageable == null || entry.Target == null || !entry.Report.HasHit)
            {
                return WeaponOutcome.Accepted;
            }

            var distance = Vector3.Distance(eye, PointOn(entry.Target, entry.Report.HitPoint.ToUnity()));
            var range = attack.Definition.Range;
            if (distance > range && distance <= range + RangeSlack)
            {
                distance = range;
            }

            return ApplyHit(attack, entry.Damageable, distance, entry.Report.Zone,
                entry.Report.Direction.ToUnity().normalized, out damage, out killed);
        }

        // 거리는 권한 쪽이 아는 대상의 자리로 잰다. 보고된 지점은 큰 대상(거점)의 어느 쪽을 맞혔는지 고르는 데만 쓴다.
        private static Vector3 PointOn(Component target, Vector3 reported)
        {
            var nearest = target.transform.position;
            var nearestSqr = float.PositiveInfinity;
            target.GetComponentsInChildren(false, TargetColliders);
            foreach (var collider in TargetColliders)
            {
                if (!collider.enabled || collider.isTrigger)
                {
                    continue;
                }

                var point = collider.bounds.ClosestPoint(reported);
                var sqr = (point - reported).sqrMagnitude;
                if (sqr < nearestSqr)
                {
                    nearestSqr = sqr;
                    nearest = point;
                }
            }

            TargetColliders.Clear();
            return nearest;
        }

        private void Reject(Attack attack, WeaponReport report, WeaponOutcome outcome, Action<WeaponVerdict> judged)
        {
            judged(new WeaponVerdict(report, outcome, 0, false, StateOf(attack)));
        }

        private struct Entry
        {
            public WeaponReport Report;
            public Component Target;
            public IDamageable Damageable;
        }
    }
}
