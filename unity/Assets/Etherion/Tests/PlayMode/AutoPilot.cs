using System.Collections;
using System.Linq;
using Etherion.Core.Flow;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Etherion.Client.PlayTests
{
    // 3단계 Task 13: 사람 쪽 자동 입력 — 화면 입력 길(PrepInput.Execute · 멀리건 창 · 확인 창)로만 둔다.
    //   내 준비마다: 낼 수 있는 카드 하나 놓기(없고 결정도 없으면 한 장 결정화) → 준비 완료. 확인 창은 "그대로 마치기".
    //   코인 창은 자동 모드(etherion.pref.coinAuto)로 스스로 닫힌다.
    public sealed class AutoPilot
    {
        public const string Scene = "Assets/Etherion/Scenes/Match.unity";
        readonly MatchScreen screen;
        string actedKey;
        public int Acts, Readies;

        public AutoPilot(MatchScreen screen) { this.screen = screen; }

        // 소리는 끄고 코인은 자동 · 다시 던지기는 켠 채로
        public static void Prefs()
        {
            PlayerPrefs.SetString("etherion.pref.bgm", "off");
            PlayerPrefs.SetString("etherion.pref.sfx", "off");
            PlayerPrefs.SetString("etherion.pref.coinAuto", "on");
            PlayerPrefs.SetString("etherion.pref.coinNoFlip", "off");
            PlayerPrefs.SetInt(TutorialScreen.PrefIntro, 1);                                       // 첫 컴퓨터 대전 앞 1분 만에 알기 · 첫 판 안내 말풍선 없이(GuideTests가 따로 봄)
            PlayerPrefs.SetInt(FirstGuide.PrefDone, 1); PlayerPrefs.SetInt(FirstGuide.PrefOff, 1);
            ReplayStore.PathOverride = System.IO.Path.Combine(Application.temporaryCachePath, "replays-test.json");   // 시험 판이 이 기기의 다시보기를 덮지 않게
        }

        // Match.unity를 열고 MatchScreen이 시작 화면을 띄울 때까지
        public static IEnumerator Load()
        {
#if UNITY_EDITOR
            var op = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(LoadSceneMode.Single));
            while (!op.isDone) yield return null;
#else
            SceneManager.LoadScene("Match");
            yield return null;
#endif
            for (int i = 0; i < 600 && (MatchScreen.Live == null || !(MatchScreen.Live.StartOpen || MatchScreen.Live.TitleOpen)); i++) yield return null;
            Assert.IsNotNull(MatchScreen.Live, "MatchScreen이 없다");
            Assert.IsTrue(MatchScreen.Live.StartOpen || MatchScreen.Live.TitleOpen, "타이틀(6단계) · 시작 화면이 뜨지 않았다");
        }

        // 한 프레임 몫
        public void Step()
        {
            var s = screen.Session;
            if (s == null) return;
            Assert.IsNull(s.Error, "판 오류: " + s.Error);
            var input = screen.Prep;
            if (screen.MulliganOpen) { screen.TestKeepHand(); return; }
            if (input.Ask.Open) { input.Ask.Choose(1); return; }
            if (!input.Ctrl || input.Blocked() || input.HandLocked()) return;
            var m = s.M; var me = m.players[s.Me];
            string key = m.turn + ":" + m.phase;
            if (actedKey != key)
            {
                actedKey = key;
                foreach (var h in me.hand.ToList())
                {
                    var c = PrepCommand.Place(h.uid, null);
                    if (InputRules.WhyRefused(m, me, c) == null && input.Execute(c)) { Acts++; return; }
                }
                if ((me.crystals == null || me.crystals.Count == 0) && me.hand.Count > 0)
                {
                    var c = PrepCommand.Crystal(me.hand[0].uid);
                    if (InputRules.WhyRefused(m, me, c) == null && input.Execute(c)) { Acts++; return; }
                }
                return;
            }
            Readies++;
            input.Execute(PrepCommand.Ready());
        }
    }
}
