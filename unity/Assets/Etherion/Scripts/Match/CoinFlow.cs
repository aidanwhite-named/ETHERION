using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Combat;
using Etherion.Core.Flow;

namespace Etherion.Client
{
    // 3단계 Task 10: 코인 맞붙음 창의 상태 기계(순수) — 웹 coinClash GJ:1800-2146을 시간표 그대로 옮겼다(WEB_BATTLE.md 7절).
    //   돌기(spin) → 모두 내려앉음 → 고르기(decide) → 드러냄 → 닫힘(closing 240ms → closed).
    //   시계는 바깥에서 받는다(Tick(ms)) — 시험은 가짜 시계로 돌린다. k = 1/속도(웹 kSpeed). 6500 · 8000 · 400 · 300은 속도와 무관(웹과 같음).
    //   판 셈은 하지 않는다: 사람이 다시 굴리거나 넘기면 ICoinHost가 판(CombatRun)에 답하고 결과 면을 돌려준다.
    //   컴퓨터 쪽 다시 던지기는 판이 이미 정했다(MatchSession이 AiWantsReflip으로 답함) — CpuPick으로 읽어 보이기만 한다.

    public enum CoinAnim { None, Spin, Veiled, Land, Snap, Reflip }

    public sealed class CoinView
    {
        public bool heads;            // 지금 보이는(또는 내려앉을) 면
        public bool shown;            // 면이 정해져 보임(is-heads / is-tails)
        public CoinAnim anim = CoinAnim.Spin;
        public double animAt, animDur;  // 애니메이션 시작(ms, Flow.Now 기준) · 길이
        public double chingAt = -1;     // 앞면 반짝임 시작
    }

    // 창 한쪽(공격 a · 방어 d)의 들어오는 자료
    public sealed class CoinSideIn
    {
        public string who;            // "a" · "d"
        public int p;                 // 플레이어 번호
        public bool human, kept;
        public string name = "", unit = "";
        public List<CoinGroup> groups = new List<CoinGroup>();   // 다시 던지기 전 면
        public bool canReflip;
        public int ether;
        public bool clean, fate, jam; // 첫 코인의 표시(확률 줄)
        public double coinP = .5;
    }

    public interface ICoinHost
    {
        // 사람이 side 창의 gi번째 동전을 다시 굴렸다 → 판에 답하고 결과 면(앞면?)을 돌려준다
        bool Reflip(int side, int gi);
        // 사람이 넘겼다 → 판에 "아니요"
        void Skip(int side);
        // 컴퓨터 쪽이 다시 던진 동전 번호(없으면 −1)와 결과 면 — 부를 때 사람 쪽 남은 물음은 모두 "아니요"로 답해 둔다
        int CpuPick(int side, out bool heads);
    }

    // 6단계 Task 10: 서버가 갖는 온라인 판 — 사람이 아닌 쪽은 상대 기기(결정이 나중에 온다), 내 다시 던지기 결과는 서버가 정한다(나중에 온다)
    public interface IRemoteCoins
    {
        // 상대 쪽의 결정이 왔나: gi = 다시 던진 동전 번호(−1 = 넘어감) · heads = 결과 면
        bool RemoteKnown(int side, out int gi, out bool heads);
        // 사람이 gi번째 동전을 다시 굴렸다 → 결과 면(못 던지면 null — 넘어가기)
        void BeginReflip(int side, int gi, Action<bool?> done);
    }

    public sealed class CoinSide
    {
        public CoinSideIn In;
        public int index;             // 0 = 공격 · 1 = 방어
        public List<CoinGroup> groups;
        public List<CoinView> coins;
        public bool stopped, landed, hide, decided, reflipped, deciding, asking;
        public int pick = -1;
        public HashSet<int> canFlip = new HashSet<int>();
        public string res = "", hint = "", cpuState = "";
        public bool buttons;          // 사람: "다시 굴리기" · "넘어가기" 단추가 보임
        public bool sealButton;       // 사람: 돌 때 "운명 봉인" 단추
        public double sandAt = -1, sandDur;   // 모래 막대 시작 · 길이(ms)
        public bool? decision;        // 사람: 다시 굴렸나(참) · 넘겼나(거짓)
        public bool HasCoins { get { return groups.Count > 0; } }
        public bool Human { get { return In.human; } }
        public string Who { get { return In.who; } }
    }

    public sealed class CoinFlow
    {
        public const double CoinLimitMs = 6500, ReflipLimitMs = 8000, InputGraceMs = 400;
        public static readonly Dictionary<string, string> StatKo = new Dictionary<string, string> { { "a", "공격" }, { "d", "방어" }, { "h", "체력" } };

        readonly ICoinHost host;
        readonly IRemoteCoins remote;
        readonly double k;
        readonly Func<double> rand;
        bool auto, noFlip, finished;
        readonly HashSet<int> left = new HashSet<int>();

        public CoinSide[] Sides { get; private set; }
        public int[] Order { get; private set; }     // 왼쪽 · 오른쪽(내 창이 왼쪽)
        public bool Solo { get { return Sides[1].In.kept; } }   // 정해진 방어 코인: 공격 쪽 창 하나만
        public string Phase { get; private set; }    // spin · decide · closing · closed
        public bool Hidden { get; private set; }     // × 로 닫음(창만 감춤)
        public bool Closed { get { return Phase == "closed"; } }
        public double Now { get; private set; }
        public double ClosingAt { get; private set; }
        public double K { get { return k; } }
        public bool Auto { get { return auto; } }
        public bool NoFlip { get { return noFlip; } }
        // 소리 · 번쩍임 · 떠오름(화면이 꺼내 간다): "sfx:coin_flip" · "slam:0" · "hit:1" · "ether:1"(에테르 −1, 플레이어 번호)
        public readonly List<string> Events = new List<string>();

        sealed class Job { public double at; public int seq; public Action a; }
        readonly List<Job> jobs = new List<Job>();
        int seq;

        public CoinFlow(CoinSideIn a, CoinSideIn d, int me, ICoinHost host, double k = 1, bool auto = false, bool noFlip = false, Func<double> rand = null)
        {
            this.host = host; remote = host as IRemoteCoins; this.k = k <= 0 ? 1 : k; this.auto = auto; this.noFlip = noFlip;
            var rnd = new Random(); this.rand = rand ?? (() => rnd.NextDouble());
            Sides = new[] { Make(a, 0), Make(d, 1) };
            Sides[1].In.kept = d.kept && d.groups.Count > 0;
            Order = Sides[1].In.p == me ? new[] { 1, 0 } : new[] { 0, 1 };
            Phase = "spin";
            bool humanRolls = Sides.Any(s => s.Human && s.HasCoins && !s.In.kept);
            foreach (var s in Sides) s.hide = humanRolls && !s.Human && !s.In.kept && s.HasCoins;
            foreach (var s in Sides)
            {
                if (!s.HasCoins) { s.stopped = s.landed = true; foreach (var c in s.coins) c.anim = CoinAnim.None; }
                if (s.In.kept)
                {
                    s.stopped = s.landed = true; s.cpuState = "운명이 봉인되어 있다";
                    for (int i = 0; i < s.coins.Count; i++) { s.coins[i].anim = CoinAnim.None; s.coins[i].shown = true; s.coins[i].heads = s.groups[i].heads; }
                    ResText(s);
                }
                if (s.Human && s.HasCoins && !s.In.kept) { s.sealButton = true; s.hint = "코인이 돌고 있다 — 운명을 봉인하라"; }
                if (s.hide) s.cpuState = "운명을 정하는 중…";
            }
            Emit("sfx:coin_flip");
            foreach (var s in Sides) { var ss = s; if (!s.Human && !s.stopped) Later(Math.Min((900 + this.rand() * 1400) * this.k, CoinLimitMs - 300), () => LandSide(ss, false)); }
            if (auto) Later(1000 * this.k, () => { foreach (var s in Sides) if (s.Human) LandSide(s, false); });
            Later(CoinLimitMs, () => { foreach (var s in Sides) LandSide(s, false); });
            if (Sides.All(s => s.landed)) Later(400 * this.k, Decide);
        }

        static CoinSide Make(CoinSideIn x, int i)
        {
            var gs = (x.groups ?? new List<CoinGroup>()).Select(o => new CoinGroup { g = o.g, heads = o.heads, p = o.p, parts = o.parts.Select(q => new CoinPart { st = q.st, v = q.v }).ToList() }).ToList();
            return new CoinSide { In = x, index = i, groups = gs, coins = gs.Select(o => new CoinView { heads = o.heads, animAt = 0 }).ToList() };
        }

        void Emit(string e) { Events.Add(e); }

        void Later(double ms, Action a) { jobs.Add(new Job { at = Now + Math.Max(0, ms), seq = seq++, a = a }); }

        public void Tick(double ms)
        {
            double end = Now + Math.Max(0, ms);
            for (int guard = 0; guard < 10000; guard++)
            {
                Job next = null;
                foreach (var j in jobs) if (j.at <= end && (next == null || j.at < next.at || (j.at == next.at && j.seq < next.seq))) next = j;
                if (next == null) break;
                jobs.Remove(next);
                Now = Math.Max(Now, next.at);
                next.a();
            }
            Now = end;
        }

        // ── 돌기 ──
        void LandSide(CoinSide sd, bool quick)
        {
            if (sd.stopped || finished) return;
            sd.stopped = true; sd.sealButton = false;
            if (sd.hide)
            {
                foreach (var c in sd.coins) { c.anim = CoinAnim.Veiled; c.animAt = Now; }
                Later(quick ? 0 : 640 * k, () =>
                {
                    if (finished) return;
                    sd.cpuState = "운명이 봉인되었다 — 결과는 가려져 있다"; sd.res = "?";
                    sd.landed = true;
                    if (Sides.All(s => s.landed)) Decide();
                });
                return;
            }
            for (int i = 0; i < sd.coins.Count; i++)
            {
                var c = sd.coins[i]; c.heads = sd.groups[i].heads; c.animAt = Now;
                if (quick) { c.anim = CoinAnim.Snap; c.animDur = 180 * k; } else { c.anim = CoinAnim.Land; c.animDur = 620 * k; }
            }
            Action settle = () =>
            {
                if (finished) return;
                foreach (var c in sd.coins) c.shown = true;
                Ring(sd, Enumerable.Range(0, sd.coins.Count).ToList());
                ResText(sd);
                sd.cpuState = "운명이 봉인되었다";
                if (sd.Human) sd.hint = "운명이 봉인되었다";
                Emit("slam:" + sd.index);
                sd.landed = true;
                if (Sides.All(s => s.landed)) Decide();
            };
            if (quick) settle(); else Later(640 * k, settle);
        }

        void Ring(CoinSide sd, List<int> idx)
        {
            if (Hidden) return;
            int j = 0;
            foreach (var i in idx)
            {
                if (!sd.groups[i].heads) continue;
                var c = sd.coins[i]; double at = Now + j++ * 120;
                Later(at - Now, () => { Emit("sfx:coinHeads"); c.chingAt = Now; });
            }
            if (j == 0 && idx.Count > 0) Emit("sfx:coinTails");
        }

        void ResText(CoinSide sd)
        {
            var hg = sd.groups.Where(o => o.heads).ToList();
            sd.res = sd.groups.Count == 0 ? "" : hg.Count > 0
                ? "앞면 " + hg.Count + " — " + string.Join(" · ", hg.SelectMany(o => o.parts).Select(q => Ko(q.st) + " " + Sgn(q.v)))
                : (sd.groups.Count > 1 ? "모두 뒷면" : "뒷면");
        }

        static string Ko(string st) { string s; return StatKo.TryGetValue(st ?? "", out s) ? s : st; }
        public static string Sgn(int v) { return v > 0 ? "+" + v : v < 0 ? "−" + (-v) : "0"; }

        // ── 고르기 ──
        public static List<int> Tails(CoinSide sd)
        {
            var o = new List<int>();
            for (int i = 0; i < sd.groups.Count; i++) if (MatchFlow.CoinBad(sd.groups[i], sd.Who) && sd.groups[i].p > 0 && sd.groups[i].p < 1) o.Add(i);
            return o;
        }

        // AiWantsReflip과 같은 값(공격 a2 h1 d0 · 방어 d2 h2 a0)
        public static int Worth(CoinSide sd, int i)
        {
            var o = sd.groups[i]; int g = MatchFlow.CoinNeg(o, sd.Who) ? -1 : 1, s = 0;
            foreach (var q in o.parts)
            {
                int pref = sd.Who == "a" ? (q.st == "a" ? 2 : q.st == "h" ? 1 : 0) : (q.st == "d" ? 2 : q.st == "h" ? 2 : 0);
                s += g * q.v + (g * q.v > 0 ? pref : 0);
            }
            return s;
        }

        void Decide()
        {
            if (Phase != "spin" || finished) return;
            Phase = "decide";
            var pending = new List<CoinSide>();
            foreach (var sd in Sides)
            {
                if (sd.In.kept) continue;
                var tails = Tails(sd);
                if (sd.hide && remote == null) continue;   // 가린 컴퓨터 쪽은 드러낼 때 판에서 읽는다(사람이 정한 뒤 판이 답했다)
                if (tails.Count == 0 || !sd.In.canReflip || (noFlip && sd.Human))
                {
                    if (sd.Human) sd.hint = "";
                    continue;
                }
                if (sd.Human)
                {
                    pending.Add(sd);
                    foreach (var i in tails) sd.canFlip.Add(i);
                    sd.pick = tails.OrderByDescending(i => Worth(sd, i)).First();   // 안정 정렬: 같은 값이면 앞 동전
                    bool mixed = tails.Any(i => MatchFlow.CoinSwap(sd.groups[i]));
                    int negs = tails.Count(i => MatchFlow.CoinNeg(sd.groups[i], sd.Who));
                    string what = mixed ? (sd.Who == "a" ? "공격하는 차례라 공격 값으로 따져 손해인 코인을" : "방어하는 차례라 방어 · 체력 값으로 따져 손해인 코인을")
                        : negs == 0 ? "뒷면 코인을" : negs == tails.Count ? "앞면이 나온 − 코인을" : "뒷면 + 코인 · 앞면 − 코인을";
                    sd.hint = what + " 에테르 1로 다시 굴릴 수 있습니다" + (tails.Count > 1 ? ". 굴릴 코인은 눌러서 바꿉니다" : "") + " (남은 에테르 " + sd.In.ether + " · 한 번)";
                    sd.buttons = true;
                }
                else if (remote != null)
                {
                    // 상대 기기의 결정을 기다린다(다시 굴린 결과도 그쪽에서 정해 온다) — 가린 창은 아무 말 없이
                    pending.Add(sd);
                    if (!sd.hide) sd.hint = sd.In.name + "이(가) 다시 굴릴지 정하는 중…";
                    WaitRemote(sd);
                }
                else
                {
                    bool heads; int g = host.CpuPick(sd.index, out heads);
                    if (g < 0) continue;
                    pending.Add(sd);
                    sd.hint = sd.In.name + "이(가) 코인을 다시 던집니다…";
                    var s2 = sd; int gi = g; bool h2 = heads;
                    Later(650 * k, () => DoFlip(s2, gi, h2));
                }
            }
            if (pending.Count == 0) { double rv = RevealAll(); Later(Hidden ? 300 : (2200 + rv) * k, Finish); return; }
            foreach (var s in pending) left.Add(s.index);
            var mine = pending.Where(s => s.Human).ToList();
            if (mine.Count > 0)
            {
                foreach (var s in mine) { s.deciding = true; s.sandAt = Now; s.sandDur = ReflipLimitMs; }
                Later(ReflipLimitMs, () => { foreach (var s in mine) SkipSide(s); });
                if (Hidden) Later(0, () => { foreach (var s in mine) SkipSide(s); });
                if (auto) Later(3000 * k, () => { foreach (var s in mine) SkipSide(s); });
            }
        }

        double RevealSide(CoinSide sd)
        {
            if (!sd.hide) return 0;
            sd.hide = false;
            if (remote == null)
            {
                bool heads; int g = host.CpuPick(sd.index, out heads);
                if (g >= 0 && g < sd.groups.Count) { sd.groups[g].heads = heads; sd.reflipped = true; }
            }
            for (int i = 0; i < sd.coins.Count; i++) { var c = sd.coins[i]; c.heads = sd.groups[i].heads; c.anim = CoinAnim.Land; c.animAt = Now; c.animDur = 620 * k; }
            Later(640 * k, () =>
            {
                if (finished) return;
                foreach (var c in sd.coins) c.shown = true;
                Ring(sd, Enumerable.Range(0, sd.coins.Count).ToList()); ResText(sd);
                sd.cpuState = "운명이 드러났다";
                if (sd.reflipped) { Emit("ether:" + sd.In.p); sd.hint = "에테르 1로 코인 하나를 다시 던졌다"; }
                Emit("slam:" + sd.index);
            });
            return 640 + 200;
        }

        double RevealAll() { double m = 0; foreach (var s in Sides) m = Math.Max(m, RevealSide(s)); return m; }

        void Done(CoinSide sd, double? ms)
        {
            left.Remove(sd.index);
            if (left.Count == 0)
            {
                double rv = RevealAll();
                double w = ms ?? 1800;
                Later(Hidden ? 300 : ((rv > 0 ? Math.Max(w, 2200) : w) + rv) * k, Finish);
            }
            else if (Sides.Any(s => s.hide) && !Sides.Any(s => s.Human && left.Contains(s.index)))
            {
                var me = Sides.FirstOrDefault(s => s.Human && s.HasCoins);
                if (me != null && string.IsNullOrEmpty(me.hint)) me.hint = "상대의 결정을 기다리는 중…";
            }
        }

        void SkipSide(CoinSide sd)
        {
            if (!sd.Human || !left.Contains(sd.index) || sd.decided || sd.asking) return;
            sd.decided = true; sd.deciding = false; sd.decision = false;
            sd.canFlip.Clear(); sd.pick = -1; sd.buttons = false; sd.hint = ""; sd.sandAt = -1;
            host.Skip(sd.index);
            Done(sd, 900);
        }

        void DoFlip(CoinSide sd, int i, bool? forced = null)
        {
            if (!left.Contains(sd.index) || sd.decided || i < 0 || i >= sd.groups.Count) return;
            if (sd.Human && remote != null && forced == null)
            {
                // 다시 던진 결과는 서버가 정한다 — 물어보고 받은 면으로 돌린다(못 던지는 코인이면 넘어가기)
                if (sd.asking) return;
                sd.asking = true; sd.buttons = false; sd.hint = "에테르 1 — 다시 던지는 중…";
                remote.BeginReflip(sd.index, i, h => { sd.asking = false; if (finished) return; if (h == null) SkipSide(sd); else DoFlip(sd, i, h); });
                return;
            }
            sd.decided = true; sd.deciding = false; sd.sandAt = -1;
            bool heads = forced.HasValue ? forced.Value : host.Reflip(sd.index, i);
            if (sd.Human) sd.decision = true;
            sd.canFlip.Clear(); sd.pick = -1; sd.buttons = false;
            var o = sd.groups[i]; o.heads = heads; sd.reflipped = true;
            Emit("ether:" + sd.In.p);
            var c = sd.coins[i]; c.anim = CoinAnim.Reflip; c.animAt = Now; c.shown = false; c.heads = heads;
            Emit("sfx:coin_reflip");
            sd.hint = "에테르 1 — 다시 던지는 중…";
            Later(520 * k, () =>
            {
                if (finished) return;
                c.anim = CoinAnim.Land; c.animAt = Now; c.animDur = 620 * k;
                bool neg = MatchFlow.CoinNeg(o, sd.Who), good = neg ? !heads : heads;
                Later(640 * k, () =>
                {
                    if (finished) return;
                    c.shown = true; ResText(sd); Ring(sd, new List<int> { i });
                    bool swap = o.parts.Any(x => x.v > 0) && o.parts.Any(x => x.v < 0);
                    sd.hint = swap ? (heads ? "앞면 — " + string.Join(" · ", o.parts.Select(x => Ko(x.st) + " " + Sgn(x.v))) : "뒷면 — 코인 값이 붙지 않습니다")
                        : neg ? (heads ? "또 앞면… 그대로 깎입니다" : "뒷면! 깎이지 않습니다") : (heads ? "앞면! 값이 붙습니다" : "또 뒷면…");
                    Emit((good ? "slam:" : "hit:") + sd.index);
                    Done(sd, null);
                });
            });
        }

        // 상대 기기의 결정이 올 때까지 120ms마다 본다
        void WaitRemote(CoinSide sd)
        {
            Later(120, () =>
            {
                if (finished || sd.decided) return;
                int gi; bool heads;
                if (!remote.RemoteKnown(sd.index, out gi, out heads)) { WaitRemote(sd); return; }
                if (gi >= 0 && gi < sd.groups.Count)
                {
                    if (sd.hide)
                    {
                        // 가린 상대는 조용히 다시 던진다(결과와 에테르는 창을 열 때 보인다)
                        sd.decided = true; sd.groups[gi].heads = heads; sd.reflipped = true;
                        Done(sd, 900);
                    }
                    else DoFlip(sd, gi, heads);
                }
                else { sd.decided = true; sd.hint = ""; Done(sd, 900); }
            });
        }

        void Finish()
        {
            if (finished) return;
            finished = true; jobs.Clear();
            Phase = "closing"; ClosingAt = Now;
            Later(240 * k, () => { Phase = "closed"; });
        }

        // ── 입력 ──
        CoinSide FirstHuman(Func<CoinSide, bool> f) { foreach (var i in Order) if (Sides[i].Human && f(Sides[i])) return Sides[i]; return null; }

        // Space · Enter: 돌 때는 봉인(처음 400ms 무시), 고를 때는 넘어가기. 받아들였으면 참
        public bool KeySeal()
        {
            if (finished) return false;
            if (Phase == "spin")
            {
                if (Now < InputGraceMs) return false;
                var sd = FirstHuman(s => !s.stopped); if (sd == null) return false;
                LandSide(sd, true); return true;
            }
            if (Phase == "decide") { var sd = FirstHuman(s => left.Contains(s.index)); if (sd == null) return false; SkipSide(sd); return true; }
            return false;
        }

        // R: 고른 코인을 다시 굴린다
        public bool KeyReflip()
        {
            if (Phase != "decide" || finished) return false;
            var sd = FirstHuman(s => left.Contains(s.index) && s.pick >= 0 && s.buttons); if (sd == null) return false;
            DoFlip(sd, sd.pick); return true;
        }

        public void ClickSeal(int side) { if (Phase == "spin" && !finished && Sides[side].Human) LandSide(Sides[side], true); }
        public void ClickReflip(int side) { var sd = Sides[side]; if (Phase == "decide" && sd.Human && sd.pick >= 0 && sd.buttons) DoFlip(sd, sd.pick); }
        public void ClickSkip(int side) { if (Phase == "decide") SkipSide(Sides[side]); }

        // 고른 코인을 누르면 다시 굴리고, 다른 손해 코인을 누르면 그것을 고른다
        public void ClickCoin(int side, int i)
        {
            var sd = Sides[side];
            if (Phase != "decide" || !sd.Human || !sd.canFlip.Contains(i)) return;
            if (sd.pick == i) DoFlip(sd, i); else sd.pick = i;
        }

        // × : 창만 감춘다 — 내 코인은 바로 봉인, 고르기는 넘어가기(에테르 안 씀). 판 진행 · 결과는 같다
        public void Close()
        {
            if (Hidden || finished) return;
            Hidden = true;
            foreach (var s in Sides) if (s.Human && !s.stopped) LandSide(s, true);
            if (Phase == "decide") foreach (var s in Sides) SkipSide(s);
        }

        public void SetAuto(bool on)
        {
            auto = on;
            if (on && Phase == "spin") Later(500 * k, () => { foreach (var s in Sides) if (s.Human) LandSide(s, false); });
        }

        public void SetNoFlip(bool on)
        {
            noFlip = on;
            if (on && Phase == "decide") foreach (var s in Sides) SkipSide(s);
        }

        // 확률 줄(probHTML GJ:1837)
        public static string ProbText(CoinSide sd)
        {
            if (!sd.HasCoins) return "";
            if (sd.In.kept) return "코인 고정 — 이번 전투가 끝날 때까지";
            string Pct(double p) { return Math.Round(p * 100) + "%"; }
            double b = sd.In.coinP;
            if (sd.In.clean) return "코인 확률 " + Pct(b) + " −" + Pct(b) + " = 0%";
            if (sd.In.fate)
            {
                var ps = sd.groups.Select(o => o.p).Distinct().OrderByDescending(p => p);
                return "코인 확률 " + string.Join(" · ", ps.Select(p => sd.In.jam ? (p > 0 ? "− 동전 " : "+ 동전 ") + Pct(p) : (p > 0 ? "+ 동전 " : "− 동전 ") + Pct(p))) + (sd.In.jam ? " (자기장 교란)" : " (운명)");
            }
            return "코인 확률 " + Pct(b);
        }
    }

    // 마법 코인(spellCoinFx GJ:1758): 입력 없음. 650ms 돈 뒤 170ms 간격으로 560ms에 하나씩 내려앉고, 결과 글 뒤 1100ms에 닫힘
    public sealed class SpellCoinFlow
    {
        public const double Spin = 650, Gap = 170, Land = 560;
        public readonly double k;
        public readonly int count;
        public double Now { get; private set; }
        public SpellCoinFlow(int coins, double k = 1) { count = Math.Max(1, coins); this.k = k <= 0 ? 1 : k; }
        public double LandStart(int j) { return (Spin + j * Gap) * k; }
        public double LandedAll { get { return (Spin + (count - 1) * Gap + Land + 60) * k; } }
        public double CloseAt { get { return LandedAll + 1100 * k; } }
        public double EndAt { get { return CloseAt + 240 * k; } }
        public bool ShowResult { get { return Now >= LandedAll; } }
        public bool Closing { get { return Now >= CloseAt; } }
        public bool Done { get { return Now >= EndAt; } }
        public void Tick(double ms) { Now += Math.Max(0, ms); }

        public static string RowText(string label, int v, bool gate, IList<bool> faces)
        {
            int h = faces.Count(x => x);
            return gate ? (h > 0 ? "앞면 — 발동" : "뒷면 — 발동 안 함") : h > 0 ? "앞면 " + h + " — " + label + " " + CoinFlow.Sgn(v * h) : (faces.Count > 1 ? "모두 뒷면" : "뒷면");
        }
    }
}
