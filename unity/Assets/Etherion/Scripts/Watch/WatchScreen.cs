using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 3단계 Task 1 시험 화면: 자체 검사 + 컴퓨터끼리 한 판을 걸음 박자로 흘려 보기.
    //   판 계산(자체 검사 · 판)은 Task.Run 작업 스레드에서 — 판 하나를 그 스레드만 만진다. 화면은 메인 스레드가 큐에서 꺼내 그린다.
    public sealed class WatchScreen : MonoBehaviour
    {
        public const float RefW = 1600, RefH = 720;
        const int LogLines = 18;

        sealed class Beat { public string head, field, log; public int dur; }

        TMP_Text title, checkLine, head, field, log;
        TMP_FontAsset font;
        readonly ConcurrentQueue<Action> main = new ConcurrentQueue<Action>();
        readonly ConcurrentQueue<Beat> beats = new ConcurrentQueue<Beat>();
        float nextBeatAt;
        int gameNo;
        readonly StringBuilder logBuf = new StringBuilder();

        GameData D;
        SelfCheckFile cases;

        void Start()
        {
            font = Ui.Font();
            BuildUi();
            title.text = "ETHERION · Unity 테스트 " + Application.version;
            // Resources.Load는 메인 스레드에서만 된다 — 작업 스레드를 띄우기 전에 여기서 읽는다
            try { D = DataBundle.Shared; cases = DataBundle.SelfCheckCases(); }
            catch (Exception e) { checkLine.text = "<color=#ff7a6a>데이터 오류: " + e.Message + "</color>"; Debug.LogException(e); return; }
            RunSelfCheck();
            NewGame();
        }

        void BuildUi()
        {
            var canvas = Ui.Canvas("WatchCanvas", RefW, RefH);
            var root = canvas.transform;
            Ui.Panel(root, new Color(0.06f, 0.05f, 0.08f, 1));
            title = Ui.Text(root, font, 30, new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, -60), new Vector2(-24, -12), TextAlignmentOptions.Left);
            checkLine = Ui.Text(root, font, 22, new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, -100), new Vector2(-24, -64), TextAlignmentOptions.Left);
            head = Ui.Text(root, font, 22, new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, -140), new Vector2(-200, -104), TextAlignmentOptions.Left);
            field = Ui.Text(root, font, 18, new Vector2(0, 0), new Vector2(0.5f, 1), new Vector2(24, 24), new Vector2(-12, -150), TextAlignmentOptions.TopLeft);
            log = Ui.Text(root, font, 18, new Vector2(0.5f, 0), new Vector2(1, 1), new Vector2(12, 24), new Vector2(-24, -150), TextAlignmentOptions.BottomLeft);
            log.overflowMode = TextOverflowModes.Truncate;
            Ui.Button(root, font, "다시", new Vector2(1, 1), new Vector2(-180, -144), new Vector2(-24, -100), NewGame);
            Ui.Button(root, font, "처음으로", new Vector2(1, 1), new Vector2(-360, -144), new Vector2(-196, -100), () => UnityEngine.SceneManagement.SceneManager.LoadScene("Match"));   // Task 8: 시작 화면으로
        }

        void RunSelfCheck()
        {
            checkLine.text = "자체 검사 준비 중…";
            Task.Run(() =>
            {
                try
                {
                    var f = cases;
                    var r = SelfCheck.Run(D, f, n => main.Enqueue(() => checkLine.text = "자체 검사 " + n + "/" + f.Total));
                    main.Enqueue(() =>
                    {
                        checkLine.text = r.Ok ? "<color=#8fd18f>자체 검사 통과 " + r.pass + "/" + r.total + "</color>" : "<color=#ff7a6a>자체 검사 실패 " + r.Line + "</color>";
                        Debug.Log("selfcheck: " + r.Line);
                    });
                }
                catch (Exception e) { main.Enqueue(() => { checkLine.text = "<color=#ff7a6a>자체 검사 오류: " + e.Message + "</color>"; Debug.LogException(e); }); }
            });
        }

        void NewGame()
        {
            if (D == null) return;
            int my = ++gameNo;
            while (beats.TryDequeue(out _)) { }
            logBuf.Length = 0;
            log.text = ""; field.text = ""; head.text = "판 준비 중…";
            var seed = (long)UnityEngine.Random.Range(1, int.MaxValue);   // 화면용 무작위 — 판에는 시드로만 들어간다
            Task.Run(() =>
            {
                try { Play(my, seed); }
                catch (Exception e) { main.Enqueue(() => { head.text = "판 오류: " + e.Message; Debug.LogException(e); }); }
            });
        }

        // 작업 스레드 — 판 하나를 이 스레드만 만진다
        void Play(int my, long seed)
        {
            var groups = D.Manifest.groups;
            var rnd = new System.Random((int)(seed & 0x7fffffff));
            string g0 = groups[rnd.Next(groups.Count)], g1 = groups[rnd.Next(groups.Count)];
            var cfg = new MatchCfg
            {
                mode = "ai", speed = 0, headless = true, seed = seed, verify = true,
                p0 = Side(D, "A", g0), p1 = Side(D, "B", g1),
            };
            Headless.Play(D, cfg, new AiNormal(), new AiNormal(), (m, ev) =>
            {
                if (my != gameNo) return;
                if (ev.t == "combat" && ev.combat != null && ev.combat.steps != null)
                {
                    foreach (var s in ev.combat.steps)
                    {
                        if (s.logs == null || s.logs.Count == 0) continue;
                        var sb = new StringBuilder();
                        foreach (var l in s.logs) sb.Append(l.text).Append('\n');
                        beats.Enqueue(new Beat { head = Head(m, g0, g1, seed, ev.turn), field = Field(D, m), log = sb.ToString(), dur = Math.Max(120, s.dur) });
                    }
                }
                else if (ev.t == "end")
                {
                    var who = m.winner == null ? "무승부" : m.winner == 0 ? "A(" + g0 + ") 승리" : "B(" + g1 + ") 승리";
                    beats.Enqueue(new Beat { head = Head(m, g0, g1, seed, m.turn) + " · 끝: " + who + (m.reason != null ? " (" + m.reason + ")" : ""), field = Field(D, m), log = "", dur = 0 });
                }
            });
        }

        static SideCfg Side(GameData D, string name, string g)
        {
            return new SideCfg { name = name, group = g, cards = JsonCopy.IntMap(D.STARTER_DECKS[g]), isAI = true, ai = JsNullable<string>.Of("normal") };
        }

        static string Head(Match m, string g0, string g1, long seed, int turn)
        {
            return "턴 " + turn + " · A " + g0 + " 생명 " + m.players[0].life + "  vs  B " + g1 + " 생명 " + m.players[1].life + " · 시드 " + seed;
        }

        static string Field(GameData D, Match m)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < 2; i++)
            {
                sb.Append(i == 0 ? "<b>A 전장</b>\n" : "\n<b>B 전장</b>\n");
                foreach (var u in m.players[i].field)
                {
                    if (u == null) { sb.Append("  ·\n"); continue; }
                    CardDef c; D.CARDS.TryGetValue(u.id, out c);
                    sb.Append("  ").Append(c != null ? c.name : u.id).Append('\n');
                }
            }
            return sb.ToString();
        }

        void Update()
        {
            while (main.TryDequeue(out var a)) a();
            if (Time.unscaledTime < nextBeatAt) return;
            if (beats.TryDequeue(out var b))
            {
                head.text = b.head;
                field.text = b.field;
                if (b.log.Length > 0)
                {
                    logBuf.Append(b.log);
                    var lines = logBuf.ToString().Split('\n');
                    if (lines.Length > LogLines + 1)   // 새 줄이 늘 보이게 끝의 LogLines줄만 남긴다
                    {
                        logBuf.Length = 0;
                        logBuf.Append(string.Join("\n", lines, lines.Length - 1 - LogLines, LogLines + 1));
                    }
                    log.text = logBuf.ToString();
                }
                nextBeatAt = Time.unscaledTime + b.dur / 1000f;
            }
        }
    }
}
