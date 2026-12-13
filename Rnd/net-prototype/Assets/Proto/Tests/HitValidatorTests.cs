using NUnit.Framework;
using Proto;

public class HitValidatorTests
{
    static readonly WeaponSpec Rifle = new WeaponSpec(10, 0.1f, 60f);

    static HitResult Run(bool weaponKnown = true, bool shooterAlive = true, bool exists = true, bool canDamage = true,
        double now = 10.0, double last = 0.0, float distance = 10f)
        => HitValidator.Validate(weaponKnown, Rifle, shooterAlive, exists, canDamage, now, last, distance);

    [Test] public void 정상_요청은_받아들인다() => Assert.AreEqual(HitResult.Accepted, Run());
    [Test] public void 모르는_무기는_거절() => Assert.AreEqual(HitResult.UnknownWeapon, Run(weaponKnown: false));
    [Test] public void 쏜_사람이_쓰러져_있으면_거절() => Assert.AreEqual(HitResult.ShooterDead, Run(shooterAlive: false));
    [Test] public void 대상이_없으면_거절() => Assert.AreEqual(HitResult.NoTarget, Run(exists: false));
    [Test] public void 대상이_피해를_못_받으면_거절() => Assert.AreEqual(HitResult.TargetDead, Run(canDamage: false));

    [Test]
    public void 발사_간격보다_빠르면_거절_허용비율_안은_통과()
    {
        Assert.AreEqual(HitResult.FireRate, Run(now: 10.05, last: 10.0));   // 0.05 < 0.1 * 0.75
        Assert.AreEqual(HitResult.Accepted, Run(now: 10.08, last: 10.0));   // 0.08 >= 0.075
    }

    [Test]
    public void 사거리에_여유값까지는_통과_넘으면_거절()
    {
        Assert.AreEqual(HitResult.Accepted, Run(distance: 60f + HitValidator.RangeMargin));
        Assert.AreEqual(HitResult.OutOfRange, Run(distance: 60f + HitValidator.RangeMargin + 0.1f));
    }
}
