using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Etherion.Client.PlayTests
{
    // 6단계 Task 3: 켜면 타이틀 → Begin → (서버 주소가 없는 시험판) 연습 대전 시작 화면 → 대전 시작이 판으로
    public sealed class MenuTests
    {
        [SetUp] public void Up() { AutoPilot.Prefs(); }
        [TearDown] public void Down() { ResumeStore.Clear(); }

        [UnityTest, Timeout(120000)]
        public IEnumerator Title_Begin_ToPractice_ToMatch()
        {
            yield return AutoPilot.Load();
            var screen = MatchScreen.Live;
            Assert.IsTrue(screen.TitleOpen, "켜면 타이틀");
            Assert.IsFalse(screen.Menus.HasServer, "시험 환경에는 서버 주소가 없다");
            screen.Menus.Title.Go();
            for (int i = 0; i < 300 && !screen.StartOpen; i++) yield return null;
            Assert.IsTrue(screen.StartOpen, "Begin 뒤 연습 대전 시작 화면");
            Assert.IsFalse(screen.TitleOpen);
            var groups = DataBundle.Shared.Manifest.groups;
            screen.TestStart(groups[0], groups[1], "normal", 5, 2);
            for (int i = 0; i < 60 && (screen.Session == null || screen.Session.M == null); i++) yield return null;
            Assert.IsNotNull(screen.Session, "판이 열림");
            Assert.IsFalse(screen.Menus.Open);
        }
    }
}
