using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>다른 PC가 옮기는 유닛의 앉음(#190). 이동 컴포넌트가 꺼져 있어도 몸 판정이 낮아졌다 돌아온다.</summary>
    public sealed class UnitMotorRemoteCrouchTests
    {
        [Test]
        public void SetRemoteCrouch_LowersBody_AndRestoresIt_WhileDisabled()
        {
            var unit = new GameObject("Unit");
            try
            {
                var body = unit.AddComponent<CharacterController>();
                body.height = 1.8f;
                body.center = new Vector3(0f, 0.9f, 0f);
                var motor = unit.AddComponent<UnitMotorDriver>();
                motor.enabled = false;
                motor.SetRemoteCrouch(false);
                var standing = body.height;
                var foot = body.center.y - body.height * 0.5f;

                motor.SetRemoteCrouch(true);
                Assert.That(motor.IsCrouched, Is.True);
                Assert.That(body.height, Is.LessThan(standing - 0.3f));
                Assert.That(body.center.y - body.height * 0.5f, Is.EqualTo(foot).Within(1e-4f));

                motor.SetRemoteCrouch(false);
                Assert.That(motor.IsCrouched, Is.False);
                Assert.That(body.height, Is.EqualTo(standing).Within(1e-4f));
            }
            finally
            {
                Object.DestroyImmediate(unit);
            }
        }
    }
}
