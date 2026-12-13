namespace Proto
{
    public enum ActionType : byte { Event, Projectile, Explosion, SpawnBox }

    /// <summary>액션 요청의 서버 확인 규칙. 쿨타임과 사거리만 본다 (협동 게임이라 버그 방지가 목적).</summary>
    public static class ActionRules
    {
        public const int Count = 4;

        public static readonly string[] Names = { "이벤트 방송", "투사체", "폭발", "물리 상자" };
        public static readonly float[] Cooldown = { 0.2f, 0.25f, 1.5f, 1f };
        public static readonly float[] MaxDistance = { 0f, 0f, 30f, 20f }; // 0이면 사거리 없음

        public const float ProjectileSpeed = 25f;
        public const float ProjectileLife = 3f;
        public const int ProjectileDamage = 25;
        public const float ExplosionRadius = 5f;
        public const int ExplosionDamage = 40;
        public const float ExplosionForce = 9f;
        public const int MaxBoxes = 20;

        /// <summary>요청을 받아들일지. 거절 이유는 문자열로 돌려 기록한다.</summary>
        public static string Validate(ActionType type, double now, double lastAccepted, float distance, bool alive)
        {
            var i = (int)type;
            if (!alive) return "shooterDead";
            if (now - lastAccepted < Cooldown[i] * 0.75) return "cooldown";
            if (MaxDistance[i] > 0f && distance > MaxDistance[i] + 2f) return "range";
            return null;
        }
    }
}
