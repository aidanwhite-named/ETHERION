using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;

namespace Etherion.Client
{
    // 6단계 Task 7: 실시간 거래(js/trade-live.js TradeLive) — 방 코드로 이어진 두 모험가가 한 거래 창에서 바로 맞바꾼다.
    //   웹은 PeerJS(WebRTC)로 두 기기를 바로 잇지만 Unity판은 서버 중계(RelayLink)로 잇는다 — 그래서 Unity판끼리만 이어진다.
    //   주고받는 말은 웹과 같다: hi {name, lv, sig} · put {cards, shards} · lock {on, k} · go {k} · done {k, ok, msg} · bye {why}.
    //   둘 다 같은 열쇠로 go를 보내면 각자 TradeLocal.liveSettle(서버가 두 쪽을 맞물려 한 번에 바꿈)을 부른다.
    public sealed class TradeLive
    {
        public sealed class Side { public JObject offer = TA.Blank(); public string lockK = "", goK = "", name = ""; public int lv; public bool here; }
        public sealed class Flash { public JObject give, get; public int extra; public JArray over; }
        public sealed class Rec { public long at; public string peer, id; public JObject give, get; }

        readonly GameData D;
        public string State = "idle";   // idle · connecting · wait · open · closed
        public string Role, Code = "", Err = "";
        public Side Me = new Side(), Foe = new Side();
        public Flash Last;
        public readonly List<Rec> History = new List<Rec>();
        public Net Net;
        public Func<JObject> MeData;            // 내 모험가(지금 me)
        public Action Changed;
        public Func<Func<RelayLink>> LinkFactory;   // 시험: 다른 연결 끼우기
        RelayLink link;
        string settling;

        public TradeLive(GameData d) { D = d; }
        void Fire() { try { Changed?.Invoke(); } catch (Exception e) { UnityEngine.Debug.LogException(e); } }
        void Reset() { State = "idle"; Role = null; Code = ""; Err = ""; Last = null; Me = new Side(); Foe = new Side(); }
        TradeData TD { get { return new TradeData(D, MeData?.Invoke()); } }

        public string PairKey() { string a = TA.Key(Me.offer), b = TA.Key(Foe.offer); return Role == "host" ? a + "|" + b : b + "|" + a; }
        public bool MyLock { get { return Me.lockK == PairKey(); } }
        public bool FoeLock { get { return Foe.lockK == PairKey(); } }
        public bool MyGo { get { return Me.goK == PairKey(); } }
        public bool FoeGo { get { return Foe.goK == PairKey(); } }

        RelayLink NewLink()
        {
            var l = new RelayLink(Net);
            l.Msg += m => MainThread.Post(() => Receive(m));
            l.Gone += () => MainThread.Post(Lost);
            return l;
        }

        public async void Host()
        {
            Leave(true); Reset(); Role = "host"; State = "connecting"; Fire();
            if (Net == null) { Err = "서버에 연결되어 있지 않습니다."; State = "closed"; Fire(); return; }
            link = NewLink();
            var (code, msg) = await link.OpenRoom();
            if (Role != "host" || State != "connecting") return;
            if (code == null) { Err = msg ?? "방을 열지 못했습니다."; State = "closed"; link = null; Fire(); return; }
            Code = code; State = "wait"; Fire();
        }
        public async void Join(string code)
        {
            code = new string((code ?? "").ToUpperInvariant().ToCharArray()).Trim();
            var clean = new System.Text.StringBuilder(); foreach (var ch in code) if (char.IsLetterOrDigit(ch)) clean.Append(ch);
            code = clean.ToString();
            if (code.Length != 5) { Err = "방 코드는 다섯 글자입니다."; Fire(); return; }
            Leave(true); Reset(); Role = "guest"; Code = code; State = "connecting"; Fire();
            if (Net == null) { Err = "서버에 연결되어 있지 않습니다."; State = "closed"; Fire(); return; }
            link = NewLink();
            var msg = await link.JoinRoom(code);
            if (Role != "guest" || State != "connecting") return;
            if (msg != null) { Err = msg.Contains("방이 없") ? "그 코드의 방을 찾지 못했습니다. 코드를 확인해 주세요." : msg; State = "closed"; link = null; Fire(); return; }
            SendHi();
        }
        void Send(JObject m) { if (link != null) { var l = link; _ = l.Send(m); } }
        void SendHi()
        {
            var me = MeData?.Invoke();
            Send(new JObject { ["t"] = "hi", ["name"] = me != null ? (string)me["id"] : "?", ["lv"] = 0, ["sig"] = Sig });
        }
        public static string Sig { get { return "unity-" + DataBundle.Shared.CARD_LIST.Count; } }
        void Lost()
        {
            if (State == "closed" || State == "idle") return;
            if (string.IsNullOrEmpty(Err)) Err = "상대와의 연결이 끊겼습니다. 놓아 둔 것은 그대로 내 보유에 있습니다.";
            State = "closed"; Foe.here = false; Fire();
        }
        public void Leave(bool quiet = false)
        {
            if (link != null) { var l = link; link = null; _ = SendBye(l); }
            if (!quiet) { Reset(); Fire(); }
        }
        static async System.Threading.Tasks.Task SendBye(RelayLink l) { await l.Send(new JObject { ["t"] = "bye", ["why"] = "상대가 거래 방을 나갔습니다." }); l.Close(); }

        // ── 받은 말 ──
        public void Receive(JObject m)
        {
            if (m == null) return;
            var t = (string)m["t"];
            if (t == "hi")
            {
                bool first = !Foe.here;
                var nm = (string)m["name"] ?? "?"; Foe.name = nm.Length > 16 ? nm.Substring(0, 16) : nm; Foe.lv = m.Value<int?>("lv") ?? 0; Foe.here = true;
                var sig = (string)m["sig"]; if (!string.IsNullOrEmpty(sig) && sig != Sig) Err = "두 기기의 게임 버전(카드 데이터)이 다릅니다. 같은 버전으로 맞춘 뒤 거래하세요.";
                State = "open";
                if (first && Role == "host") SendHi();
                if (first) Send(new JObject { ["t"] = "put", ["cards"] = TA.Cards(Me.offer).DeepClone(), ["shards"] = TA.Shards(Me.offer) });
            }
            else if (t == "put") { var a = TA.Clean(D, m); if (TA.N(a) > ShopMeta.Shared.trade.maxCards) return; Foe.offer = a; Last = null; }
            else if (t == "lock") Foe.lockK = m.Value<bool?>("on") == true ? (string)m["k"] ?? "" : "";
            else if (t == "go") { Foe.goK = (string)m["k"] ?? ""; TrySettle(); }
            else if (t == "done") { if (m.Value<bool?>("ok") != true) Err = "상대 쪽 반영이 실패했습니다: " + Cut((string)m["msg"], 80); }
            else if (t == "bye") { Err = Cut((string)m["why"] ?? "상대가 나갔습니다.", 80); State = "closed"; Foe.here = false; if (link != null) { link.Close(); link = null; } }
            Fire();
        }
        static string Cut(string s, int n) { s = s ?? ""; return s.Length > n ? s.Substring(0, n) : s; }

        // ── 내 쪽 ──
        public void Put(JObject offer)
        {
            Me.offer = TA.Clean(D, offer); Me.lockK = ""; Me.goK = ""; Last = null;
            Send(new JObject { ["t"] = "put", ["cards"] = TA.Cards(Me.offer).DeepClone(), ["shards"] = TA.Shards(Me.offer) });
            Fire();
        }
        public bool Lock(bool on)
        {
            if (on) { var e = TD.EscrowCheck(Me.offer, ShopData.NowMs); if (e != null) { Err = e; Fire(); return false; } }
            if (on && TA.Empty(Me.offer) && TA.Empty(Foe.offer)) { Err = "양쪽 모두 비어 있습니다."; Fire(); return false; }
            Err = "";
            Me.lockK = on ? PairKey() : ""; if (!on) Me.goK = "";
            Send(new JObject { ["t"] = "lock", ["on"] = on, ["k"] = Me.lockK });
            Fire(); return true;
        }
        public bool Go()
        {
            if (!MyLock || !FoeLock) return false;
            var e = TD.EscrowCheck(Me.offer, ShopData.NowMs); if (e != null) { Err = e; Fire(); return false; }
            Me.goK = PairKey();
            Send(new JObject { ["t"] = "go", ["k"] = Me.goK });
            TrySettle(); Fire(); return true;
        }
        async void TrySettle()
        {
            var k = PairKey();
            if (!(Me.goK == k && Foe.goK == k && Me.lockK == k && Foe.lockK == k)) return;
            if (settling == k) return; settling = k;
            JObject give = (JObject)Me.offer.DeepClone(), get = (JObject)Foe.offer.DeepClone();
            JObject r = null; string msg = null;
            if (Net != null)
            {
                var res = await Net.Trade("liveSettle", give, get, Foe.name, Code + ":" + k);
                r = res.ok ? res.j["result"] as JObject : null; msg = res.ok ? r?.Value<string>("msg") : res.msg;
            }
            bool ok = r != null && r.Value<bool?>("ok") == true;
            Send(new JObject { ["t"] = "done", ["k"] = k, ["ok"] = ok, ["msg"] = msg ?? "" });
            if (ok && r.Value<bool?>("pending") == true) Err = "상대 쪽 확인을 기다리고 있습니다. 2분 안에 오지 않으면 놓은 것을 돌려받습니다(교역소 소식).";
            else if (ok)
            {
                History.Insert(0, new Rec { at = ShopData.NowMs, peer = Foe.name, give = give, get = get, id = (string)r["id"] });
                Last = new Flash { give = give, get = get, extra = r.Value<int?>("extra") ?? 0, over = r["over"] as JArray };
                Me = new Side { name = Me.name }; Foe.offer = TA.Blank(); Foe.lockK = ""; Foe.goK = "";
                Sfx.Play("trade_done", .7f);
            }
            else Err = msg ?? "반영하지 못했습니다.";
            settling = null;
            Fire();
        }
    }
}
