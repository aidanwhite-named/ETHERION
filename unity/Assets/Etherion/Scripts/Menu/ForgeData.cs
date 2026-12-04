using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;

namespace Etherion.Client
{
    // 6단계 Task 6: 합성소가 그리는 값(js/upgrade-ui.js Forge.kindOf · check · candidates, economy.js upgradeCheck · seals, fusion.js fuseCheck · rareFuseOdds · orbs, trade.js tradeable).
    //   강화 = 같은 일반 카드 3장 + 순례의 인장 3개 → 그 카드의 강화 카드(upgradeCard), 승화 = 같은 고급 카드 3장(+ 운명의 구슬) → 같은 깃발 레어 뽑기(fuseRare).
    //   뽑기와 소모는 서버가 한다 — 기기는 단추를 켜고 끄고 확률을 보여 줄 뿐.
    public sealed class ForgeData
    {
        public readonly GameData D; public readonly ShopMeta.Fuse F;
        public JObject Me;
        public ForgeData(GameData d, ShopMeta m, JObject me) { D = d; F = m.fuse; Me = me; }

        public bool All { get { return LobbyData.AllCards(Me); } }
        public int Cost { get { return F.cost; } }
        static int Int(JToken t) { if (t == null) return 0; double v; return t.Type != JTokenType.Null && double.TryParse(t.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v) ? (int)Math.Floor(v) : 0; }
        public int Seals { get { return Math.Max(0, Int(Me?["seals"])); } }
        public int Orbs { get { return Math.Max(0, Int(Me?["orbs"])); } }
        public int Have(string id) { return Int((Me?["collection"] as JObject)?[id]); }
        int Use(string kind, string id) { var c = D.CARDS[id]; var d = (Me?[kind] as JObject)?[c.group] as JObject; return Int((d?["cards"] as JObject)?[id]); }
        // Store.tradeable: 보유 − (저장한 덱 · 덱 초안 중 더 많이 쓰는 장수)
        public int Free(string id) { return Math.Max(0, Have(id) - Math.Max(Use("decks", id), Use("drafts", id))); }
        int Owned(string id) { return All ? CardFns.MaxCopiesOf(D, D.CARDS[id]) : Math.Min(CardFns.MaxCopiesOf(D, D.CARDS[id]), Have(id)); }

        public string UpOf(string id) { string u; return F.up.TryGetValue(id, out u) && D.CARDS.ContainsKey(u) ? u : null; }
        // "up"(강화 재료 · 강화 카드) · "rare"(고급) · null
        public string KindOf(string id)
        {
            CardDef c; if (!D.CARDS.TryGetValue(id, out c) || c.retired) return null;
            if (!string.IsNullOrEmpty(c.@base)) return "up";
            var u = UpOf(id); if (u != null && !D.CARDS[u].retired) return "up";
            if (Grades.GradeOf(D, c) == F.from) return "rare";
            return null;
        }
        public string BaseOf(string id) { var c = D.CARDS[id]; return string.IsNullOrEmpty(c.@base) ? id : c.@base; }

        public sealed class Check { public bool ok, seal, needOrb; public string msg, @base, up; public int free; public List<Odd> odds; }
        public sealed class Odd { public string id, grade; public double w, p; public bool full; public int score; }

        string GName(string g) { return D.T.GROUPS.ContainsKey(g) ? D.T.GROUPS[g].name : g; }
        string Need(string baseName, int free, string id)
        {
            int have = Have(id);
            return "“" + baseName + "” " + Cost + "장이 필요합니다. (가진 " + have + "장" + (have > free ? " 가운데 덱 · 초안에 든 " + (have - free) + "장은 쓸 수 없음" : "") + ")";
        }

        public Check UpgradeCheck(string upId)
        {
            CardDef c; if (!D.CARDS.TryGetValue(upId ?? "", out c) || string.IsNullOrEmpty(c.@base) || !D.CARDS.ContainsKey(c.@base)) return new Check { msg = "업그레이드할 수 있는 카드가 아닙니다." };
            var b = D.CARDS[c.@base];
            if (c.retired || b.retired) return new Check { msg = "“" + c.name + "”은 레거시 카드라 더는 만들 수 없습니다." };
            var r = new Check { @base = b.id, up = c.id, free = Free(b.id) };
            if (All) { r.msg = "관리자 · 필멸자는 모든 카드를 이미 쓸 수 있습니다."; return r; }
            if (!LobbyData.Owns(Me, c.group)) { r.msg = GName(c.group) + " 깃발이 없습니다."; return r; }
            int mx = CardFns.MaxCopiesOf(D, c);
            if (Have(c.id) >= mx) { r.msg = "“" + c.name + "”은 이미 가지고 있습니다. (덱에 " + mx + "장)"; return r; }
            if (r.free < Cost) { r.msg = Need(b.name, r.free, b.id); return r; }
            if (Seals < F.seals) { r.seal = true; r.msg = "순례의 인장 " + F.seals + "개가 필요합니다. (가진 " + Seals + "개 — 성로 순례의 관문을 이기면 얻습니다)"; return r; }
            r.ok = true; return r;
        }

        // rareFuseOdds: 같은 깃발 레어(구슬이면 센 레어 + 유니크), 다 가진 카드는 무게 0
        public List<Odd> Odds(string baseId, bool orb)
        {
            CardDef b; if (!D.CARDS.TryGetValue(baseId ?? "", out b)) return new List<Odd>();
            Func<CardDef, bool> full = c => Me != null && !All && Owned(c.id) >= CardFns.MaxCopiesOf(D, c);
            var rares = D.CARD_LIST.Where(c => c.group == b.group && !c.retired && string.IsNullOrEmpty(c.@base) && Grades.GradeOf(D, c) == F.to).ToList();
            var list = new List<Odd>();
            if (!orb)
            {
                foreach (var c in rares)
                {
                    double s = Math.Max(1, Grades.CardScore(D, c) - F.@base); bool f = full(c); double adj;
                    list.Add(new Odd { id = c.id, grade = F.to, w = f ? 0 : Math.Pow(s, -F.power) * (F.adj.TryGetValue(c.id, out adj) ? adj : 1), full = f, score = Grades.CardScore(D, c) });
                }
            }
            else
            {
                var sc = rares.Select(c => Grades.CardScore(D, c)).OrderBy(x => x).ToList();
                int mid = sc.Count > 0 ? sc[(sc.Count - 1) / 2] : 0;
                var good = rares.Where(c => (Grades.CardScore(D, c) >= mid && Grades.CardScore(D, c) > sc[0]) || sc[0] == sc[sc.Count - 1]).ToList();
                var uniq = D.CARD_LIST.Where(c => c.group == b.group && !c.retired && string.IsNullOrEmpty(c.@base) && Grades.GradeOf(D, c) == "unique").ToList();
                int gA = good.Count(c => !full(c)), uA = uniq.Count(c => !full(c));
                double pu = uA > 0 ? (gA > 0 ? F.orbUnique : 1) : 0;
                foreach (var c in good) list.Add(new Odd { id = c.id, grade = F.to, w = full(c) ? 0 : (1 - pu) / gA, full = full(c), score = Grades.CardScore(D, c) });
                foreach (var c in uniq) list.Add(new Odd { id = c.id, grade = "unique", w = full(c) ? 0 : pu / uA, full = full(c), score = Grades.CardScore(D, c) });
            }
            double sum = list.Sum(x => x.w);
            foreach (var x in list) x.p = sum > 0 ? x.w / sum : 0;
            return list.OrderByDescending(x => x.p).ThenBy(x => x.score).ThenBy(x => x.id, StringComparer.Ordinal).ToList();
        }

        public Check FuseCheck(string baseId, bool orb)
        {
            CardDef b; if (!D.CARDS.TryGetValue(baseId ?? "", out b) || !string.IsNullOrEmpty(b.@base) || Grades.GradeOf(D, b) != F.from) return new Check { msg = "승화는 고급 카드 3장으로 합니다." };
            if (b.retired) return new Check { msg = "“" + b.name + "”은 레거시 카드라 승화할 수 없습니다." };
            var r = new Check { @base = b.id, free = Free(b.id) };
            if (All) { r.msg = "관리자 · 필멸자는 모든 카드를 이미 쓸 수 있습니다."; return r; }
            if (!LobbyData.Owns(Me, b.group)) { r.msg = GName(b.group) + " 깃발이 없습니다."; return r; }
            r.odds = Odds(b.id, orb);
            if (r.odds.Count == 0) { r.msg = "이 깃발에는 나올 카드가 없습니다."; return r; }
            if (!r.odds.Any(x => x.w > 0)) { r.msg = orb ? F.orbName + "로 나올 카드를 모두 최대 장수만큼 가지고 있습니다." : "이 깃발의 레어 카드를 모두 최대 장수만큼 가지고 있습니다."; return r; }
            if (r.free < Cost) { r.msg = Need(b.name, r.free, b.id); return r; }
            if (orb && Orbs < 1) { r.needOrb = true; r.msg = F.orbName + "이 없습니다. (문양 맞추기에서 낮은 확률로 얻습니다)"; return r; }
            r.ok = true; return r;
        }

        public Check CheckOf(string baseId, bool orb = false)
        {
            var k = KindOf(baseId);
            if (k == "up") return UpgradeCheck(UpOf(baseId));
            if (k == "rare") return FuseCheck(baseId, orb);
            return new Check { msg = "합성할 수 있는 카드가 아닙니다." };
        }

        public sealed class Cand { public CardDef c; public Check ch; public int free; public bool done; }
        // candidates: 가진 깃발 · 가진 카드 · 그 합성 종류. 합칠 수 있는 것 → 재료 많은 것 → 단체 · 레벨 · id
        public List<Cand> Candidates(string mode)
        {
            var gi = D.Manifest.groups; var outL = new List<Cand>();
            if (Me == null) return outL;
            foreach (var c in D.CARD_LIST)
            {
                if (!string.IsNullOrEmpty(c.@base) || Have(c.id) <= 0 || KindOf(c.id) != mode || !LobbyData.Owns(Me, c.group)) continue;
                var ch = CheckOf(c.id);
                bool done = !ch.ok && !ch.seal && ch.free >= Cost && ch.@base != null;
                outL.Add(new Cand { c = c, ch = ch, free = Math.Min(ch.free, Cost), done = done });
            }
            return outL.OrderByDescending(x => x.ch.ok ? 1 : 0).ThenBy(x => x.done ? 1 : 0).ThenByDescending(x => x.free).ThenBy(x => gi.IndexOf(x.c.group)).ThenBy(x => x.c.lv).ThenBy(x => x.c.id, StringComparer.Ordinal).ToList();
        }

        // 상점 · 덱 조정실 카드의 표식(Forge.badgeHTML): 가진 카드만, 재료 말고 다른 까닭이면 없음. (재료 n, 지금 합칠 수 있나)
        public (string kind, int n, bool ready)? Badge(string id)
        {
            var c = D.CARDS[id];
            if (Me == null || !string.IsNullOrEmpty(c.@base) || All) return null;
            var k = KindOf(id); if (k == null || Have(id) <= 0) return null;
            var ch = CheckOf(id);
            if (!ch.ok && !ch.seal && (ch.@base == null || ch.free >= Cost)) return null;
            return (k, Math.Min(ch.free, Cost), ch.ok);
        }

        // Upgrade.button: 카드 창의 단추 글 — null이면 단추 없음
        public string ButtonLabel(string id)
        {
            var k = KindOf(id); if (k == null || Me == null || All) return null;
            var b = BaseOf(id); var ch = CheckOf(b);
            if (k == "up" && !ch.ok && !ch.seal && ch.free >= Cost) return null;
            if (!ch.ok) return "합성소에서 보기";
            return k == "up" ? "업그레이드 (“" + D.CARDS[b].name + "” " + Cost + "장 → 강화)" : "승화 (“" + D.CARDS[b].name + "” " + Cost + "장 → 레어 뽑기)";
        }
        // Upgrade.note: 카드 창의 설명 줄
        public string Note(string id)
        {
            var k = KindOf(id); if (k == null || Me == null || All) return "";
            var b = BaseOf(id); var bc = D.CARDS[b]; var ch = CheckOf(b);
            string what = k == "up" ? "“" + bc.name + "” " + Cost + "장 → “" + D.CARDS[UpOf(b)].name + "”" : "“" + bc.name + "” " + Cost + "장 → " + GName(bc.group) + " 레어 1장 (확률 뽑기)";
            return "<color=" + (k == "up" ? "#5fd6c4" : "#6aa8ff") + ">" + (k == "up" ? "강화" : "승화") + "</color>: " + what + " · 쓸 수 있는 재료 <b>" + Math.Min(ch.free, Cost) + "</b>/" + Cost + (ch.ok ? "" : "\n<color=#ef6a5c>" + ch.msg + "</color>");
        }

        public static string KindWord(CardDef c)
        {
            switch (c.type) { case "unit": return "유닛"; case "item": return "아이템"; case "atk": return "공격 마법"; case "def": return "방어 마법"; case "any": return "공용 마법"; case "hand": return "계략 마법"; default: return "마법"; }
        }
    }
}
