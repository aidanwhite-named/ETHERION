using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;
using Newtonsoft.Json.Linq;

namespace Etherion.Client
{
    // 6단계 Task 12: 칠룡의 고리 원정 — 이어하기만(웹 v3.26: 대기실에는 하던 원정이 끝나지 않았을 때만 "원정 계속"이 보이고, 새 원정은 열리지 않는다).
    //   상태는 me.expedition(기기가 정하는 soft 칸 — js/expedition.js Exp와 같은 모양):
    //   { group, stage, route: [{kind: group|dragon|void, g|d}], deck: {id: n}, got: [id], pending: [id] | null, over, won, startedAt, log: [{stage, won}], rewarded }
    //   용 · 빈 자리 · 길이 · 완주 보상은 export_meta.js가 shopmeta.json의 exp로 뽑아 둔다.
    //   보상 카드 · 완주 조각은 웹처럼 기기의 Store.grantCard · addGold — 로그인한 모험가는 서버가 정본이라 원정 덱에만 남는다(웹과 같음, QUIRKS).
    public sealed class ExpData
    {
        readonly GameData D;
        public readonly JObject Me;
        static JObject M { get { return ShopMeta.Shared.exp; } }
        public static int Len { get { return M != null ? (int)M["len"] : 6; } }
        public static int Bonus { get { return M != null ? (int)M["bonus"] : 500; } }

        public ExpData(GameData d, JObject me) { D = d; Me = me; }

        public JObject E { get { return Me?["expedition"] as JObject; } }
        public bool Has { get { return E != null; } }
        public bool InProgress { get { return E != null && E.Value<bool?>("over") != true; } }   // 대기실의 "원정 계속"
        public string Group { get { return (string)E?["group"]; } }
        public int Stage { get { return E?.Value<int?>("stage") ?? 0; } }
        public bool Over { get { return E?.Value<bool?>("over") == true; } }
        public bool Won { get { return E?.Value<bool?>("won") == true; } }
        public List<string> Pending { get { return (E?["pending"] as JArray)?.Select(x => (string)x).ToList(); } }
        public List<string> Got { get { return (E?["got"] as JArray ?? new JArray()).Select(x => (string)x).ToList(); } }
        public List<JObject> Route { get { return (E?["route"] as JArray ?? new JArray()).OfType<JObject>().ToList(); } }
        public JObject Node { get { var r = Route; return Stage >= 0 && Stage < r.Count ? r[Stage] : null; } }
        public OrderedMap<string, int> Deck
        {
            get { var m = new OrderedMap<string, int>(); if (E?["deck"] is JObject o) foreach (var p in o.Properties()) if ((int)p.Value > 0 && D.CARDS.ContainsKey(p.Name)) m[p.Name] = (int)p.Value; return m; }
        }

        // expNodeInfo: 이름 · 아래 글 · 장소 · 색 · 규칙(용 · 빈 자리)
        public sealed class Info { public string kind, name, sub, place, color, group; public JObject rule; }
        public Info InfoOf(JObject n)
        {
            var kind = (string)n["kind"];
            if (kind == "group")
            {
                var g = (string)n["g"]; var G = D.T.GROUPS.ContainsKey(g) ? D.T.GROUPS[g] : null;
                return new Info { kind = kind, name = G?.name ?? g, sub = G?.ai ?? "", place = G?.en ?? "", color = G?.color, group = g };
            }
            var d = kind == "dragon" ? M?["dragons"]?[(string)n["d"]] as JObject : M?["void"] as JObject;
            if (d == null) return new Info { kind = kind, name = "?", sub = "", place = "", color = "#7c7889" };
            return new Info { kind = kind, name = (string)d["name"], sub = (string)d["title"], place = (string)d["place"], color = (string)d["color"], group = (string)d["group"], rule = d };
        }

        // 판 설정(Exp.matchCfg): 상대 깃발 · 이름 · 규칙. 빈 자리의 상대는 내 깃발이 아닌 무작위(시드로)
        public (string opp, string name, MatchRules rules) Fight(long seed)
        {
            var n = Node; var info = InfoOf(n); var kind = info.kind;
            string opp = kind == "group" ? (string)n["g"] : kind == "dragon" ? info.group : null;
            if (opp == null) { var pool = D.Manifest.groups.Where(g => g != Group).ToList(); opp = pool[(int)((ulong)seed % (ulong)pool.Count)]; }
            string name = kind == "group" ? (D.T.GROUPS[opp].ai ?? D.T.GROUPS[opp].name) : kind == "dragon" ? info.name + " · " + info.sub : "오블리온의 그림자";
            MatchRules rules = null;
            if (info.rule != null)
            {
                var r = info.rule["rule"] as JObject ?? new JObject();
                rules = new MatchRules
                {
                    defAll = r.Value<int?>("defAll"), hpAll = r.Value<int?>("hpAll"), coinMul = r.Value<int?>("coinMul"), lifeTide = r.Value<int?>("lifeTide"), handSize = r.Value<int?>("handSize"),
                    noHeal = r.Value<bool?>("noHeal"), freeItem = r.Value<bool?>("freeItem"), noSpell = r.Value<bool?>("noSpell"),
                    name = (string)info.rule["ruleName"], text = (string)info.rule["ruleText"],
                };
            }
            return (opp, name, rules);
        }
        // 서버에 보낼 판 규칙(js의 cfg.rules: 규칙 칸 + name · text · who)
        public static JObject RulesJson(MatchRules r, string who)
        {
            if (r == null) return null;
            var o = new JObject();
            if (r.defAll != null) o["defAll"] = r.defAll; if (r.noHeal != null) o["noHeal"] = r.noHeal; if (r.lifeTide != null) o["lifeTide"] = r.lifeTide;
            if (r.handSize != null) o["handSize"] = r.handSize; if (r.coinMul != null) o["coinMul"] = r.coinMul; if (r.hpAll != null) o["hpAll"] = r.hpAll;
            if (r.freeItem != null) o["freeItem"] = r.freeItem; if (r.noSpell != null) o["noSpell"] = r.noSpell;
            o["name"] = r.name; o["text"] = r.text; o["who"] = who;
            return o;
        }

        // 경기 끝(Exp.onEnd): 지면 끝, 이기면 보상 후보 3장(단체 전투는 그 단체 카드, 용 · 빈 자리는 내 단체 카드 — 원정 덱에 최대 장수 미만 · 돌아온 카드 · 강화 카드 빼고 · 유니크 2종까지, 낮은 레벨일수록 잘 나옴)
        public void OnEnd(bool won, Random rnd)
        {
            var e = E; if (e == null || Over) return;
            var log = e["log"] as JArray; if (log == null) { log = new JArray(); e["log"] = log; }
            int st = Stage;
            if (!won) { e["over"] = true; e["won"] = false; log.Add(new JObject { ["stage"] = st, ["won"] = false }); return; }
            log.Add(new JObject { ["stage"] = st, ["won"] = true });
            var n = Node; var src = (string)n["kind"] == "group" ? (string)n["g"] : Group;
            var deck = Deck;
            var pool = CardFns.CardsOfGroup(D, src).Where(c => (deck.ContainsKey(c.id) ? deck[c.id] : 0) < CardFns.MaxCopiesOf(D, c) && !c.comeback && string.IsNullOrEmpty(c.@base) && CardFns.UniqueBlock(D, deck, c.id) == null).ToList();
            var picks = new List<string>(); var bag = pool.ToList();
            while (picks.Count < 3 && bag.Count > 0)
            {
                double tot = bag.Sum(c => Math.Max(1, 9 - c.lv)), r = rnd.NextDouble() * tot; int i = 0;
                for (; i < bag.Count; i++) { r -= Math.Max(1, 9 - bag[i].lv); if (r <= 0) break; }
                i = Math.Min(i, bag.Count - 1); picks.Add(bag[i].id); bag.RemoveAt(i);
            }
            e["pending"] = new JArray(picks.ToArray());
            e["stage"] = st + 1;
            if (st + 1 >= Len) { e["over"] = true; e["won"] = true; }
        }

        // 보상 고르기(Exp.choose) — 원정 덱 +1 · 얻은 카드. 돌려주는 값: 완주 보상을 이번에 받음
        public bool Choose(string id)
        {
            var e = E; var p = Pending; if (e == null || p == null || !p.Contains(id)) return false;
            // 이미 붙어 있는 토큰을 다시 넣으면 Newtonsoft가 복사본을 넣는다 — 없을 때만 새로 단다
            var deck = e["deck"] as JObject; if (deck == null) { deck = new JObject(); e["deck"] = deck; }
            deck[id] = (deck.Value<int?>(id) ?? 0) + 1;
            var got = e["got"] as JArray; if (got == null) { got = new JArray(); e["got"] = got; }
            got.Add(id);
            e["pending"] = JValue.CreateNull();
            if (Over && Won && e.Value<bool?>("rewarded") != true) { e["rewarded"] = true; return true; }
            return false;
        }

        public void Abandon() { Me?.Remove("expedition"); }

        // 시험 · 그림: 원정을 하나 만든다(웹 Exp.start — Unity판은 새 원정을 열지 않으므로 시험에서만)
        public static JObject Make(GameData D, string g, OrderedMap<string, int> deck, int seed)
        {
            var rnd = new Random(seed);
            List<T> Shuf<T>(IEnumerable<T> l) { var a = l.ToList(); for (int i = a.Count - 1; i > 0; i--) { int j = rnd.Next(i + 1); var t = a[i]; a[i] = a[j]; a[j] = t; } return a; }
            var F = D.T.GROUPS[g].faction;
            var gs = Shuf(D.Manifest.groups.Where(x => x != g && D.T.GROUPS[x].faction == F)).Concat(Shuf(D.Manifest.groups.Where(x => D.T.GROUPS[x].faction != F))).ToList();
            var ds = Shuf(((JObject)M["dragons"]).Properties().Select(p => p.Name));
            var route = new JArray(
                new JObject { ["kind"] = "group", ["g"] = gs[0] }, new JObject { ["kind"] = "group", ["g"] = gs[1] }, new JObject { ["kind"] = "dragon", ["d"] = ds[0] },
                new JObject { ["kind"] = "group", ["g"] = gs[2] }, new JObject { ["kind"] = "dragon", ["d"] = ds[1] }, new JObject { ["kind"] = "void" });
            return new JObject { ["group"] = g, ["stage"] = 0, ["route"] = route, ["deck"] = DeckEdit.Json(deck), ["got"] = new JArray(), ["pending"] = JValue.CreateNull(), ["over"] = false, ["won"] = false, ["startedAt"] = ResumeStore.NowMs, ["log"] = new JArray() };
        }
    }
}
