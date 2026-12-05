using System;
using System.Linq;
using Etherion.Core.Combat;
using Etherion.Core.Flow;

namespace Etherion.Client
{
    // 6단계 Task 10: 서버가 갖는 판의 코인 맞붙음 창 ↔ 서버. 웹 coinClash의 G.online · G.cfg.srv 길과 같다.
    //   내 쪽: 다시 굴리면 coin 요청 → 서버가 정한 면으로 돌린다(못 던지면 넘어가기). 넘어가기도 알린다(상대 기기가 기다린다).
    //   상대 쪽: 상대 기기가 보낸 결정(판 소식 ev — 같은 열쇠 "턴:맞붙음:a|d")이 올 때까지 창이 기다린다.
    //   알림을 보내는 조건은 웹과 같다: 고정되지 않은 쪽 · 손해 본 동전(0 < p < 1)이 있고 · 에테르 1 이상.
    public sealed class OnlineCoins : ICoinHost, IRemoteCoins
    {
        readonly OnlineSession s;
        readonly OnlineCombat run;
        readonly FxCoin c;
        readonly bool[] told = new bool[2];
        public readonly CoinSideIn[] Sides;

        public OnlineCoins(OnlineSession s, OnlineCombat run, FxCoin c, bool noFlip)
        {
            this.s = s; this.run = run; this.c = c;
            Sides = CoinBridge.BuildSides(s, run, c, false);
            // 다시 굴리기를 끈 사람도 넘어가기는 알린다(웹 1984)
            if (noFlip) for (int i = 0; i < 2; i++) if (Sides[i].human && Asks(i)) Tell(i);
        }

        string Key(int side) { return OnlineSession.CoinKey(run.Turn, c.n, side == 0 ? "a" : "d"); }

        // 그 쪽 주인이 다시 굴릴지 정하나(웹 decide의 조건)
        public bool Asks(int side)
        {
            var x = Sides[side];
            if (x.kept || !x.canReflip) return false;
            return x.groups.Any(o => MatchFlow.CoinBad(o, x.who) && o.p > 0 && o.p < 1);
        }

        void Tell(int side)
        {
            if (told[side]) return;
            told[side] = true;
            s.SkipCoin(Key(side));
        }

        // 창이 닫힘: 아직 알리지 않은 내 결정은 넘어가기
        public void SkipRest() { for (int i = 0; i < 2; i++) if (Sides[i].human && Asks(i)) Tell(i); }

        // ── ICoinHost ──
        public bool Reflip(int side, int gi) { return Face(side, Sides[side].groups[gi].g); }
        public void Skip(int side) { if (Sides[side].human) Tell(side); }
        public int CpuPick(int side, out bool heads) { heads = false; return -1; }

        // ── IRemoteCoins ──
        public void BeginReflip(int side, int gi, Action<bool?> done)
        {
            if (told[side]) { done(null); return; }
            told[side] = true;
            int g = Sides[side].groups[gi].g, uid = side == 0 ? c.a : c.d;
            Go(side, g, uid, done);
        }

        async void Go(int side, int g, int uid, Action<bool?> done)
        {
            bool? h = null;
            try { h = await s.Reflip(c.n, uid, g, Key(side)); }
            catch (Exception e) { UnityEngine.Debug.LogException(e); }
            done(h);
        }

        public bool RemoteKnown(int side, out int gi, out bool heads)
        {
            gi = -1; heads = false;
            var e = s.FoeCoin(Key(side));
            if (e == null) return !s.Live;   // 판이 끝났으면 더 기다리지 않는다
            if (e["flip"] == null || e["flip"].Type != Newtonsoft.Json.Linq.JTokenType.Integer) return true;
            int g = (int)e["flip"];
            gi = Sides[side].groups.FindIndex(o => o.g == g);
            heads = e.Value<bool?>("heads") == true;
            return true;
        }

        public bool Face(int side, int g)
        {
            var st = run.Steps.FirstOrDefault(z => z.fx != null && z.fx.coin != null && z.fx.coin.n == c.n);
            if (st == null) return false;
            var o = Engine.CoinGroups(null, side == 0 ? st.fx.coin.coinsA : st.fx.coin.coinsD).FirstOrDefault(x => x.g == g);
            return o != null && o.heads;
        }
    }
}
