using System.Collections.Generic;
using System.Linq;
using Game.Core;
using Game.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace Game.Hud.Tests
{
    // 스킬 칸 HUD(#212). HUD는 MatchViews.LocalAbilities(정적)에서 읽으므로 테스트마다 비우고 시작하고 끝낸다.
    // 뷰는 가짜로 채운다: HUD가 캐릭터 종류를 모르고 뷰의 값과 이름만 그린다는 것을 엠버가 아닌 값으로 확인한다.
    public class AbilityHudTests
    {
        private const string HudPrefabPath = "Assets/Game/Prefabs/UI/MatchHud.prefab";
        private const string InputAssetPath = "Assets/Game/Input/PlayerControls.inputactions";

        private readonly List<Object> objects = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            MatchViews.LocalAbilities = null;
            MatchViews.Match = null;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var target in objects)
            {
                if (target != null)
                {
                    Object.DestroyImmediate(target);
                }
            }

            objects.Clear();
            MatchViews.LocalAbilities = null;
            MatchViews.Match = null;
        }

        private AbilityHud NewHud()
        {
            var gameObject = new GameObject("Hud");
            objects.Add(gameObject);
            return gameObject.AddComponent<AbilityHud>();
        }

        private static AbilitySlotState Ready(string name, float cooldown = 8f, float duration = 2f)
        {
            return new AbilitySlotState(name, false, 0f, duration, 0f, cooldown, true);
        }

        // 엠버가 아닌 캐릭터(트위그 모양)의 이름과 수치. HUD 코드는 이 캐릭터를 모른다.
        private static FakeAbilitiesView OtherCharacter()
        {
            return new FakeAbilitiesView
            {
                Skill1 = Ready("눈더미 은신", 12f, 10f),
                Skill2 = Ready("서리 수류탄", 10f, 8f),
                Ultimate = new AbilitySlotState("혹한 사격", false, 0f, 4f, 0f, 0f, false),
                GaugeCurrent = 1100,
                GaugeMax = 5500,
            };
        }

        [Test]
        public void Read_NoAbilitiesView_DrawsNothing()
        {
            NewHud();

            var readout = AbilityHud.Read();

            Assert.That(readout.Visible, Is.False);
            Assert.That(readout.Skill1.Visible, Is.False);
            Assert.That(readout.Skill2.Visible, Is.False);
            Assert.That(readout.Ultimate.Visible, Is.False);
        }

        [Test]
        public void Read_AnyCharacterView_ShowsThreeSlotsWithItsNamesAndCommonKeys()
        {
            var hud = NewHud();
            MatchViews.LocalAbilities = OtherCharacter();

            var readout = AbilityHud.Read();

            Assert.That(readout.Visible, Is.True);
            Assert.That(hud.SlotLabel(readout.Skill1), Is.EqualTo("[Shift] 눈더미 은신\n사용 가능"));
            Assert.That(hud.SlotLabel(readout.Skill2), Is.EqualTo("[E] 서리 수류탄\n사용 가능"));
            Assert.That(hud.SlotLabel(readout.Ultimate), Is.EqualTo("[Q] 혹한 사격\n20%"));
            Assert.That(readout[AbilitySlot.Skill2].Name, Is.EqualTo("서리 수류탄"));
        }

        [Test]
        public void Readout_ReadySkill_IsReadyAndFull()
        {
            var view = OtherCharacter();

            var slot = AbilityHudReadout.From(view).Skill1;

            Assert.That(slot.Phase, Is.EqualTo(AbilityHudPhase.Ready));
            Assert.That(slot.Fill, Is.EqualTo(1f));
            Assert.That(slot.Remaining, Is.EqualTo(0f));
            Assert.That(slot.Key, Is.EqualTo("Shift"));
        }

        // 재사용 대기는 효과가 끝난 순간부터 센다(#106). 켜져 있는 동안 뷰의 CooldownRemaining은 대기 전체 그대로지만
        // HUD는 남은 지속을 보이고 대기 막대를 그리지 않는다.
        [Test]
        public void Readout_ActiveSkill_ShowsActiveRemaining_NotFullCooldown()
        {
            var view = OtherCharacter();
            view.Skill2 = new AbilitySlotState("서리 수류탄", true, 6f, 8f, 10f, 10f, false);

            var slot = AbilityHudReadout.From(view).Skill2;

            Assert.That(slot.Phase, Is.EqualTo(AbilityHudPhase.Active));
            Assert.That(slot.Remaining, Is.EqualTo(6f));
            Assert.That(slot.Fill, Is.EqualTo(0.75f).Within(1e-5f));
            Assert.That(AbilityHud.StatusText(slot), Is.EqualTo("사용 중 6.0초"));
        }

        [Test]
        public void Readout_CoolingSkill_ShowsCooldownRemaining_AndElapsedFill()
        {
            var view = OtherCharacter();
            view.Skill1 = new AbilitySlotState("눈더미 은신", false, 0f, 10f, 3.04f, 12f, false);

            var slot = AbilityHudReadout.From(view).Skill1;

            Assert.That(slot.Phase, Is.EqualTo(AbilityHudPhase.Cooldown));
            Assert.That(slot.Remaining, Is.EqualTo(3.04f));
            Assert.That(slot.RemainingTenths, Is.EqualTo(31));
            Assert.That(slot.Fill, Is.EqualTo(1f - 3.04f / 12f).Within(1e-5f));
            Assert.That(AbilityHud.StatusText(slot), Is.EqualTo("대기 3.1초"));
        }

        [Test]
        public void Readout_ReadyButCannotUse_IsBlocked()
        {
            var view = OtherCharacter();
            view.Skill1 = new AbilitySlotState("눈더미 은신", false, 0f, 10f, 0f, 12f, false);

            var slot = AbilityHudReadout.From(view).Skill1;

            Assert.That(slot.Phase, Is.EqualTo(AbilityHudPhase.Blocked));
            Assert.That(slot.Fill, Is.EqualTo(0f));
            Assert.That(AbilityHud.StatusText(slot), Is.EqualTo(AbilityHud.BlockedText));
        }

        [Test]
        public void Readout_Ultimate_ShowsGaugePercent_AndUsableOnlyWhenFull()
        {
            var view = OtherCharacter();

            view.GaugeCurrent = 5499;
            var charging = AbilityHudReadout.From(view).Ultimate;
            Assert.That(charging.Phase, Is.EqualTo(AbilityHudPhase.Charging));
            Assert.That(charging.GaugePercent, Is.EqualTo(99));
            Assert.That(charging.Fill, Is.EqualTo(0.99f).Within(1e-5f));
            Assert.That(AbilityHud.StatusText(charging), Is.EqualTo("99%"));

            view.GaugeCurrent = 5500;
            view.Ultimate = new AbilitySlotState("혹한 사격", false, 0f, 4f, 0f, 0f, true);
            var ready = AbilityHudReadout.From(view).Ultimate;
            Assert.That(ready.Phase, Is.EqualTo(AbilityHudPhase.Ready));
            Assert.That(ready.GaugePercent, Is.EqualTo(100));
            Assert.That(AbilityHud.StatusText(ready), Is.EqualTo("100% " + AbilityHud.ReadyText));

            // 가득이어도 쓸 수 없으면(쓰러짐) 사용 불가로 보인다.
            view.Ultimate = new AbilitySlotState("혹한 사격", false, 0f, 4f, 0f, 0f, false);
            Assert.That(AbilityHudReadout.From(view).Ultimate.Phase, Is.EqualTo(AbilityHudPhase.Blocked));
        }

        [Test]
        public void Readout_UltimateActive_ShowsActiveRemaining()
        {
            var view = OtherCharacter();
            view.GaugeCurrent = 0;
            view.Ultimate = new AbilitySlotState("혹한 사격", true, 2.5f, 4f, 0f, 0f, false);

            var slot = AbilityHudReadout.From(view).Ultimate;

            Assert.That(slot.Phase, Is.EqualTo(AbilityHudPhase.Active));
            Assert.That(slot.Fill, Is.EqualTo(0.625f).Within(1e-5f));
            Assert.That(AbilityHud.StatusText(slot), Is.EqualTo("사용 중 2.5초"));
        }

        [Test]
        public void Readout_UltimateWithCooldown_ShowsCooldownBeforeGauge()
        {
            var view = OtherCharacter();
            view.Ultimate = new AbilitySlotState("혹한 사격", false, 0f, 4f, 1.5f, 3f, false);

            var slot = AbilityHudReadout.From(view).Ultimate;

            Assert.That(slot.Phase, Is.EqualTo(AbilityHudPhase.Cooldown));
            Assert.That(slot.Remaining, Is.EqualTo(1.5f));
        }

        [Test]
        public void Readout_EmptySlot_IsHidden()
        {
            var view = OtherCharacter();
            view.Skill2 = default;

            var readout = AbilityHudReadout.From(view);

            Assert.That(readout.Visible, Is.True);
            Assert.That(readout.Skill2.Visible, Is.False);
            Assert.That(readout.Skill1.Visible, Is.True);
        }

        [Test]
        public void Tenths_RoundsUp_WithoutFloatNoise()
        {
            Assert.That(AbilityHudReadout.Tenths(3f), Is.EqualTo(30));
            Assert.That(AbilityHudReadout.Tenths(0.3f), Is.EqualTo(3));
            Assert.That(AbilityHudReadout.Tenths(0.01f), Is.EqualTo(1));
            Assert.That(AbilityHudReadout.Tenths(0f), Is.EqualTo(0));
            Assert.That(AbilityHudReadout.Tenths(float.NaN), Is.EqualTo(0));
        }

        [Test]
        public void Percent_FloorsAndClamps()
        {
            Assert.That(AbilityHudReadout.Percent(4299, 4300), Is.EqualTo(99));
            Assert.That(AbilityHudReadout.Percent(4300, 4300), Is.EqualTo(100));
            Assert.That(AbilityHudReadout.Percent(5, 0), Is.EqualTo(0));
            Assert.That(AbilityHudReadout.Percent(-5, 100), Is.EqualTo(0));
        }

        [Test]
        public void SlotLabel_ChangesWhenValuesChange()
        {
            var hud = NewHud();
            var view = OtherCharacter();
            view.Skill1 = new AbilitySlotState("눈더미 은신", true, 1.25f, 10f, 12f, 12f, false);
            Assert.That(hud.SlotLabel(AbilityHudReadout.From(view).Skill1), Is.EqualTo("[Shift] 눈더미 은신\n사용 중 1.3초"));

            view.Skill1 = new AbilitySlotState("눈더미 은신", false, 0f, 10f, 12f, 12f, false);
            Assert.That(hud.SlotLabel(AbilityHudReadout.From(view).Skill1), Is.EqualTo("[Shift] 눈더미 은신\n대기 12.0초"));
        }

        // 키 이름은 한 곳(AbilityHudReadout.KeyOf)에 있다. 입력 에셋의 키가 바뀌면 여기서 알린다.
        [Test]
        public void KeyOf_MatchesInputAssetKeyboardBindings()
        {
            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputAssetPath);
            Assert.That(asset, Is.Not.Null);

            AssertBinding(asset, "Player/Skill1", "<Keyboard>/leftShift");
            AssertBinding(asset, "Player/Skill2", "<Keyboard>/e");
            AssertBinding(asset, "Player/Ultimate", "<Keyboard>/q");
            Assert.That(AbilityHudReadout.KeyOf(AbilitySlot.Skill1), Is.EqualTo("Shift"));
            Assert.That(AbilityHudReadout.KeyOf(AbilitySlot.Skill2), Is.EqualTo("E"));
            Assert.That(AbilityHudReadout.KeyOf(AbilitySlot.Ultimate), Is.EqualTo("Q"));
        }

        private static void AssertBinding(InputActionAsset asset, string action, string path)
        {
            var found = asset.FindAction(action);
            Assert.That(found, Is.Not.Null, action);
            Assert.That(found.bindings.Select(binding => binding.path), Has.Member(path), action);
        }

        [Test]
        public void Arrange_ThreeSlotsInARow_InsideScreen_ClearOfPlayerBar()
        {
            var sizes = new[] { new Vector2(1920f, 1080f), new Vector2(1280f, 1024f), new Vector2(2560f, 1080f), new Vector2(800f, 600f) };
            foreach (var screen in sizes)
            {
                var rects = AbilityHud.Arrange(screen.x, screen.y, new Vector2(40f, 32f), new Vector2(240f, 72f), 8f);
                var matchLayout = MatchHud.Arrange(screen.x, screen.y, new Vector2(40f, 32f), new Vector2(380f, 40f),
                    new Vector2(640f, 40f), new Vector2(280f, 48f));

                Assert.That(rects.Length, Is.EqualTo(3));
                for (var i = 0; i < rects.Length; i++)
                {
                    Assert.That(rects[i].xMin, Is.GreaterThanOrEqualTo(0f), screen.ToString());
                    Assert.That(rects[i].yMin, Is.GreaterThanOrEqualTo(0f), screen.ToString());
                    Assert.That(rects[i].xMax, Is.LessThanOrEqualTo(screen.x + 0.01f), screen.ToString());
                    Assert.That(rects[i].yMax, Is.LessThanOrEqualTo(screen.y + 0.01f), screen.ToString());
                    Assert.That(rects[i].Overlaps(matchLayout.Player), Is.False, screen.ToString());
                    if (i > 0)
                    {
                        Assert.That(rects[i].xMin, Is.GreaterThan(rects[i - 1].xMax), screen.ToString());
                    }
                }
            }
        }

        // HUD 프리팹 하나에 두 HUD가 함께 있어, 프리팹을 놓은 씬(Match, 캐릭터 시험 씬 등)에는 따로 붙일 것이 없다.
        [Test]
        public void HudPrefab_HasAbilityHud()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath);

            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.GetComponent<MatchHud>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<AbilityHud>(), Is.Not.Null);
        }

        private sealed class FakeAbilitiesView : IAbilitiesView
        {
            public AbilitySlotState Skill1 { get; set; }
            public AbilitySlotState Skill2 { get; set; }
            public AbilitySlotState Ultimate { get; set; }
            public int GaugeCurrent { get; set; }
            public int GaugeMax { get; set; }

            public AbilitySlotState Get(AbilitySlot slot)
            {
                switch (slot)
                {
                    case AbilitySlot.Skill1:
                        return Skill1;
                    case AbilitySlot.Skill2:
                        return Skill2;
                    default:
                        return Ultimate;
                }
            }
        }
    }
}
