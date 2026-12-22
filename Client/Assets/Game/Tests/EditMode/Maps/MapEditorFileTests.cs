using System;
using System.Collections.Generic;
using System.IO;
using Game.Maps.Editor;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Maps.Tests
{
    /// <summary>
    /// 맵 편집 창의 파일 다루기(#205 검수): 쓰기 실패와 원자적 저장, 저장 직전 밖에서 바뀐 파일, 다시 읽기 실패, 줄 끝만 다른 파일,
    /// 회전 버튼 각도, 스크립트 다시 불러오기 뒤 되살리기. 창은 띄우지 않고 만들어(CreateInstance) 창의 진입점을 그대로 부른다.
    /// 대화 상자는 Ask를 바꿔 끼워 답한다. 모두 임시 폴더의 고정 배치 사본으로 한다.
    /// </summary>
    public class MapEditorFileTests
    {
        private const string Crate = "Wooden Crate 2";

        private string folder;
        private string path;
        private MapEditorWindow window;
        private readonly List<string> asked = new List<string>();

        [SetUp]
        public void MakeFolder()
        {
            folder = Path.Combine(Path.GetTempPath(), "MapEditorFileTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            path = Path.Combine(folder, "Layout.json");
            File.Copy(MapTestLayout.Path, path);
            asked.Clear();
        }

        [TearDown]
        public void CleanUp()
        {
            if (window != null)
            {
                Object.DestroyImmediate(window);
            }

            if (Directory.Exists(folder))
            {
                foreach (var file in Directory.GetFiles(folder))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                Directory.Delete(folder, true);
            }
        }

        // ---- 저장 실패와 원자적 저장 ----

        [Test]
        public void Save_ToAReadOnlyFile_FailsAndKeepsTheFileAndTheEdit()
        {
            var store = new MapLayoutFileStore(path);
            var session = store.Open();
            Assert.That(session.MoveProp(Crate, 25f, 6f), Is.True);
            var before = File.ReadAllBytes(path);
            File.SetAttributes(path, FileAttributes.ReadOnly);

            var error = Assert.Throws<InvalidOperationException>(() => store.Save(session));

            Assert.That(error.Message, Does.Contain(path));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before), "원래 파일은 그대로");
            Assert.That(session.IsDirty, Is.True, "저장하지 못했으니 저장 안 됨 그대로");
            Assert.That(File.Exists(path + ".saving~"), Is.False, "쓰다 만 임시 파일을 남기지 않는다");
            Assert.That(store.ChangedOutside(), Is.False);
        }

        [Test]
        public void Save_ToALockedFile_FailsAndKeepsTheFile()
        {
            var store = new MapLayoutFileStore(path);
            var session = store.Open();
            session.MoveProp(Crate, 25f, 6f);
            var before = File.ReadAllBytes(path);
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.Throws<InvalidOperationException>(() => store.Save(session));
                Assert.That(session.IsDirty, Is.True);
            }

            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
        }

        [Test]
        public void Save_WritesBesideThenSwaps_AndCreatesAMissingFile()
        {
            var store = new MapLayoutFileStore(path);
            var session = store.Open();
            // 지난번에 쓰다 남은 임시 파일이 있어도 덮어쓰고 지운다.
            File.WriteAllText(path + ".saving~", "half");
            session.MoveProp(Crate, 25f, 6f);

            var saved = store.Save(session);

            Assert.That(File.ReadAllText(path), Is.EqualTo(saved.Json));
            Assert.That(File.Exists(path + ".saving~"), Is.False);

            // 파일이 지워진 뒤 저장하면 새로 만든다.
            File.Delete(path);
            session.MoveProp(Crate, 26f, 6f);
            var again = store.Save(session);
            Assert.That(File.ReadAllText(path), Is.EqualTo(again.Json));
            Assert.That(session.IsDirty, Is.False);
        }

        [Test]
        public void Window_SaveFailure_ShowsTheReason_KeepsDirty_AndSaveChangesKeepsTheWindowUnsaved()
        {
            Open();
            Assert.That(window.Session.MoveProp(Crate, 25f, 6f), Is.True);
            File.SetAttributes(path, FileAttributes.ReadOnly);

            Assert.That(window.SaveNow(), Is.False);
            Assert.That(window.FileError, Does.Contain("저장하지 못했습니다"));
            Assert.That(window.Session.IsDirty, Is.True);

            // 창을 닫을 때의 "저장"이 실패하면 저장 안 됨이 남는다(그래야 창이 닫히지 않는다).
            window.SaveChanges();
            Assert.That(window.hasUnsavedChanges, Is.True);

            File.SetAttributes(path, FileAttributes.Normal);
            window.SaveChanges();
            Assert.That(window.hasUnsavedChanges, Is.False);
            Assert.That(window.FileError, Is.Null, "저장하면 오류 안내를 지운다");
        }

        // ---- 저장 직전 밖에서 바뀐 파일 ----

        [Test]
        public void Window_Save_AfterAnOutsideChange_AsksFirst_CancelKeepsTheFile()
        {
            Open(answer: 1);
            window.Session.MoveProp(Crate, 25f, 6f);
            var outside = ChangeOutside();

            Assert.That(window.SaveNow(), Is.False);

            Assert.That(asked, Has.Count.EqualTo(1));
            Assert.That(File.ReadAllText(path), Is.EqualTo(outside), "취소하면 밖에서 바꾼 파일을 덮어쓰지 않는다");
            Assert.That(window.Session.IsDirty, Is.True);
        }

        [Test]
        public void Window_Save_AfterAnOutsideChange_OverwriteWritesTheWindowLayout()
        {
            Open(answer: 0);
            window.Session.MoveProp(Crate, 25f, 6f);
            ChangeOutside();

            Assert.That(window.SaveNow(), Is.True);

            Assert.That(asked, Has.Count.EqualTo(1));
            Assert.That(File.ReadAllText(path), Is.EqualTo(window.Session.Text));
            Assert.That(File.ReadAllText(path), Does.Not.Contain("Wooden Crate 2b"));
        }

        [Test]
        public void Window_Save_AfterAnOutsideChange_ReloadTakesTheFile()
        {
            Open(answer: 2);
            window.Session.MoveProp(Crate, 25f, 6f);
            var outside = ChangeOutside();

            Assert.That(window.SaveNow(), Is.False);

            Assert.That(File.ReadAllText(path), Is.EqualTo(outside));
            Assert.That(window.Session.TryGetProp("Wooden Crate 2b", out _), Is.True);
            Assert.That(window.Session.IsDirty, Is.False);
        }

        [Test]
        public void Window_Save_WithoutOutsideChange_DoesNotAsk()
        {
            Open(answer: 1);
            window.Session.MoveProp(Crate, 25f, 6f);
            Assert.That(window.SaveNow(), Is.True);
            Assert.That(asked, Is.Empty);
        }

        // ---- 밖에서 바뀐 파일: 지금 것 유지와 다시 읽기 실패 ----

        [Test]
        public void Window_KeepMine_MarksTheScreenAsUnsaved_AndDoesNotAskAgain()
        {
            Open(answer: 1);
            ChangeOutside();
            Assert.That(window.Session.IsDirty, Is.False);

            window.CheckOutsideChange();

            Assert.That(asked, Has.Count.EqualTo(1));
            Assert.That(window.Session.TryGetProp(Crate, out _), Is.True, "화면의 배치는 그대로");
            Assert.That(window.Session.IsDirty, Is.True, "화면과 파일이 다르므로 저장 안 됨");
            window.CheckOutsideChange();
            Assert.That(asked, Has.Count.EqualTo(1), "같은 변경으로 다시 묻지 않는다");

            // 유지한 배치를 저장하면 그대로 덮어쓴다(이미 알고 넘어간 변경이라 묻지 않는다).
            Assert.That(window.SaveNow(), Is.True);
            Assert.That(asked, Has.Count.EqualTo(1));
            Assert.That(File.ReadAllText(path), Does.Not.Contain("Wooden Crate 2b"));
        }

        [TestCase("{ not json")]
        [TestCase("<<<<<<< HEAD\n{}\n=======\n{}\n>>>>>>> theirs\n")]
        public void Window_ReloadOfABrokenFile_KeepsTheEdit_ShowsWhy_AndAsksOnce(string broken)
        {
            Open(answer: 0);
            window.Session.MoveProp(Crate, 25f, 6f);
            var edited = window.Session.Text;
            File.WriteAllText(path, broken);

            window.CheckOutsideChange();

            Assert.That(asked, Has.Count.EqualTo(1));
            Assert.That(window.Session, Is.Not.Null);
            Assert.That(window.Session.Text, Is.EqualTo(edited), "읽지 못하면 지금 편집을 지킨다");
            Assert.That(window.Session.IsDirty, Is.True);
            Assert.That(window.FileError, Does.Contain("다시 읽지 못해"));
            window.CheckOutsideChange();
            Assert.That(asked, Has.Count.EqualTo(1), "같은 변경으로 다시 묻지 않는다");
        }

        [Test]
        public void Window_DeletedFile_AsksOnce_KeepsTheEdit_AndSavingRecreatesIt()
        {
            Open(answer: 0);
            window.Session.MoveProp(Crate, 25f, 6f);
            File.Delete(path);

            window.CheckOutsideChange();
            window.CheckOutsideChange();

            Assert.That(asked, Has.Count.EqualTo(1));
            Assert.That(window.Session.IsDirty, Is.True);
            Assert.That(window.FileError, Does.Contain("없다"));
            Assert.That(window.SaveNow(), Is.True);
            Assert.That(File.Exists(path), Is.True);
        }

        [Test]
        public void Store_LineEndingOnlyDifference_IsNotAChange()
        {
            var store = new MapLayoutFileStore(path);
            store.Open();
            var text = File.ReadAllText(path);
            Assert.That(text, Does.Not.Contain("\r\n"), "고정 배치는 LF로 저장돼 있다");

            File.WriteAllText(path, text.Replace("\n", "\r\n"));

            Assert.That(store.ChangedOutside(), Is.False);
            File.WriteAllText(path, text.Replace("\n", "\r\n").Replace("\"Wooden Crate 2\"", "\"Wooden Crate 2b\""));
            Assert.That(store.ChangedOutside(), Is.True);
        }

        [Test]
        public void Store_CrlfFile_OpensClean()
        {
            // git이 CRLF로 받아 둔 파일: 열어도 저장 안 됨이 아니고 밖에서 바뀐 것도 아니다.
            File.WriteAllText(path, File.ReadAllText(path).Replace("\n", "\r\n"));
            var store = new MapLayoutFileStore(path);
            var session = store.Open();
            Assert.That(session.IsDirty, Is.False);
            Assert.That(store.ChangedOutside(), Is.False);
        }

        // ---- 회전 버튼 ----

        [TestCase(0, 15f)]
        [TestCase(1, 5f)]
        [TestCase(2, 15f)]
        [TestCase(3, 45f)]
        [TestCase(4, 90f)]
        public void Window_RotateButtons_TurnByTheRotationSnap(int choice, float step)
        {
            Open();
            window.RotateSnapChoice = choice;
            window.Select(Crate);
            window.Session.TryGetProp(Crate, out var before);
            Assert.That(before.Rotation, Is.EqualTo(0f));

            window.RotateSelected(1);
            window.Session.TryGetProp(Crate, out var turned);
            Assert.That(turned.Rotation, Is.EqualTo(step).Within(1e-3f));

            window.RotateSelected(-1);
            window.RotateSelected(-1);
            window.Session.TryGetProp(Crate, out var back);
            Assert.That(back.Rotation, Is.EqualTo(360f - step).Within(1e-3f));
        }

        [Test]
        public void RotateStep_IsTheSnapOrFifteen()
        {
            Assert.That(MapCanvasMath.RotateStep(0f), Is.EqualTo(15f));
            Assert.That(MapCanvasMath.RotateStep(90f), Is.EqualTo(90f));
        }

        // ---- 작은 물체 ----

        [Test]
        public void HitGrip_SmallPropOnScreen_InsideIsTheBody_OutsideCornerIsTheGrip()
        {
            // 0.4m 상자를 10px/m로 보면 4px: 손잡이(반지름 7px)가 몸통을 다 덮는다.
            var small = new MapFootprint(new MapRect(10f, 10f, 10.4f, 10.4f), 0f);
            Assert.That(MapCanvasMath.HitGrip(small, new Vector2(10.39f, 10.39f), 10f, true), Is.EqualTo(MapGrip.Body));
            Assert.That(MapCanvasMath.HitGrip(small, new Vector2(10.8f, 10.8f), 10f, true), Is.EqualTo(MapGrip.Resize(1, 1)));
        }

        // ---- 스크립트 다시 불러오기 ----

        [Test]
        public void Window_KeepAndRestore_KeepsTheLayoutAndDirty_AndSaysTheHistoryWasCleared()
        {
            Open();
            window.Session.MoveProp(Crate, 25f, 6f);
            var edited = window.Session.Text;
            var saved = window.Session.SavedText;

            window.Keep();
            Assert.That(window.RestoreKept(), Is.True);

            Assert.That(window.Session.Text, Is.EqualTo(edited));
            Assert.That(window.Session.SavedText, Is.EqualTo(saved));
            Assert.That(window.Session.IsDirty, Is.True);
            Assert.That(window.Session.CanUndo, Is.False);
            Assert.That(window.Notice, Is.EqualTo(MapEditorWindow.HistoryClearedNotice));

            // 되살린 뒤에도 밖에서 바뀐 것을 알아보고, 저장할 수 있다.
            Assert.That(window.SaveNow(), Is.True);
            Assert.That(File.ReadAllText(path), Is.EqualTo(edited));
        }

        [Test]
        public void Window_KeepAndRestore_WithoutHistory_SaysNothing()
        {
            Open();
            window.Keep();
            Assert.That(window.RestoreKept(), Is.True);
            Assert.That(window.Notice, Is.Null);
        }

        private void Open(int answer = 0)
        {
            window = ScriptableObject.CreateInstance<MapEditorWindow>();
            window.Ask = (message, ok, cancel, alt) =>
            {
                asked.Add(message);
                return answer;
            };
            window.UseLayoutFile(path);
            Assert.That(window.Session, Is.Not.Null);
        }

        private string ChangeOutside()
        {
            var text = File.ReadAllText(path).Replace("\"Wooden Crate 2\"", "\"Wooden Crate 2b\"");
            File.WriteAllText(path, text);
            return text;
        }
    }
}
