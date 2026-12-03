using System;
using System.Collections.Generic;
using Etherion.Core.Js;

namespace Etherion.Core.Data
{
    // 엔진 · 판 진행 · 컴퓨터가 부르는 cards.js 함수(기준 커밋 b7deed93): cardCost 143 · pinModesOf 156-164 · pinAbilities 166-175 · sgnNum 177 ·
    // isUniqueCard 181 · uniqueKinds 182 · uniqueBlock 183-187 · maxCopiesOf 189 ·
    // itemAbilities 209-257 · abilSlotsOf 264-278(slotKeys로 — 아래) · unitAbilSlots 280-284 · isPinAb 316 · cardsOfGroup 673 · itemClasses 679 · isAllClass 680 · classFits 681 ·
    // canEquip 682 · classTagText 684-688. 능력 묶음(gift · 아이템 · 이번 턴 grant)은 AbSrc로 열쇠 → JS 값을 읽는다.
    //   - ABIL_SLOT_CACHE(WeakMap)는 옮기지 않는다: 데이터가 판 동안 바뀌지 않아 결과가 같다(정적 가변 상태 금지).
    //   - abilSlotsOf가 하던 "각 칸의 한국어 글(raw)을 itemAbilities 안의 자리로 정렬하고 ON_EQUIP_KW 칸을 빼기"는 내보낼 때 미리 계산한다(설계 6.2):
    //     gift · item의 slotKeys = 정렬을 마친 열쇠 목록. 규칙은 글을 읽지 않는다(Core_RulesDoNotReadKoreanText). 옛 글 읽기는 시험(Basics/OldTextRules)에만 남아 같음을 지킨다.
    public static class CardFns
    {
        // 143 cardCost(c): 비용 = 레벨
        public static int CardCost(CardDef c) { return c.lv; }

        // pinModesOf(src, isItem) — 유닛 카드(lock · pin) · 아이템(set · lock · pin)의 표시
        public static PinModes PinModesOf(CardDef c)
        {
            return c == null ? new PinModes() : PinModesOf(null, c.@lock, c.pin, false);
        }

        public static PinModes PinModesOf(ItemDef im)
        {
            return im == null ? new PinModes() : PinModesOf(im.set, im.@lock, im.pin, true);
        }

        public static PinModes PinModesOf(AbSrc src, bool isItem)
        {
            if (src == null) return new PinModes();
            return PinModesOf(src["set"] as StatSet, src["lock"] as StatSet, src["pin"] as PinDef, isItem);
        }

        static PinModes PinModesOf(StatSet set, StatSet @lock, PinDef pin, bool isItem)
        {
            var o = new PinModes();
            if (isItem && set != null) foreach (var k in new[] { "a", "d", "h" }) o.Set(k, "U");
            if (@lock != null) foreach (var k in @lock.KeyOrder) if (StatOf(@lock, k) != 0) o.Set(k, "U");
            if (pin != null) foreach (var k in pin.KeyOrder) { var m = PinOf(pin, k); if (!string.IsNullOrEmpty(m)) o.Set(k, m); }
            if (o.h == "L") o.h = "U";
            return o;
        }

        public static int StatOf(StatSet s, string k)
        {
            switch (k) { case "a": return s.a; case "d": return s.d; case "h": return s.h; }
            throw new ArgumentException("stat " + k);
        }

        static string PinOf(PinDef p, string k)
        {
            switch (k) { case "a": return p.a; case "d": return p.d; case "h": return p.h; }
            throw new ArgumentException("pin stat " + k);
        }

        // pinAbilities(src, isItem): "[고정: 공격]" · "[버팀: 방어·체력]" · 아이템 to는 "[고정: 공격 7]"
        public static List<string> PinAbilities(GameData D, AbSrc src, bool isItem)
        {
            var out_ = new List<string>();
            if (isItem && JsV.Truthy(src["set"])) return out_;
            var pm = PinModesOf(src, isItem);
            var to = src["to"] as StatSet;
            foreach (var m in new[] { "L", "U", "D" })
            {
                var ks = new List<string>();
                foreach (var k in new[] { "a", "d", "h" }) if (pm.Get(k) == m) ks.Add(k);
                if (ks.Count == 0) continue;
                var parts = new List<string>();
                foreach (var k in ks) parts.Add(D.T.STAT_KO[k] + (to != null && to.Has(k) ? " " + StatOf(to, k) : ""));
                out_.Add("[" + D.T.PIN_KO[m] + ": " + string.Join("·", parts) + "]");
            }
            return out_;
        }

        // sgnNum(v): 음수는 U+2212(−)
        public static string SgnNum(double v)
        {
            return v > 0 ? "+" + JsMath.NumberToString(v) : v < 0 ? "−" + JsMath.NumberToString(Math.Abs(v)) : "0";
        }

        // 181 isUniqueCard(c): 유니크(강화 특수능력 gift.u를 가진 유닛). 옮긴 곳은 모두 카드 id를 넘긴다(모르는 id는 거짓)
        public static bool IsUniqueCard(GameData D, string id)
        {
            CardDef c;
            return id != null && D.CARDS.TryGetValue(id, out c) && c.type == "unit" && c.gift != null && !string.IsNullOrEmpty(c.gift.u);
        }

        // 182 uniqueKinds(cards): 덱에 1장 넘게 든 유니크 카드 id(for…in 차례)
        public static List<string> UniqueKinds(GameData D, OrderedMap<string, int> cards)
        {
            var r = new List<string>();
            if (cards != null) foreach (var kv in cards) if (kv.Value > 0 && IsUniqueCard(D, kv.Key)) r.Add(kv.Key);
            return r;
        }

        // 183–187 uniqueBlock(cards, id): id를 하나 더 넣으면 유니크 종류 상한(UNIQUE_DECK_MAX)을 넘는가 — 넘으면 까닭 글, 아니면 null.
        //   이미 든 유니크(cards[id] > 0)는 종류가 늘지 않아 null
        public static string UniqueBlock(GameData D, OrderedMap<string, int> cards, string id)
        {
            int max = D.T.UNIQUE_DECK_MAX, have;
            if (!IsUniqueCard(D, id) || (cards != null && cards.TryGetValue(id, out have) && have > 0)) return null;
            return UniqueKinds(D, cards).Count >= max ? "유니크는 덱에 " + max + "종까지 넣을 수 있습니다." : null;
        }

        // 189 maxCopiesOf(c): 덱에 넣을 수 있는 최대 장수 — 카드의 limit, 없으면(0) RULES.maxCopies. 옮긴 곳은 카드를 넘긴다
        public static int MaxCopiesOf(GameData D, CardDef c) { return c != null && c.limit != 0 ? c.limit : D.RULES.maxCopies; }

        // isPinAb(raw): "[고정: …]" · "[버팀: …]" · "[눌림: …]"
        public static bool IsPinAb(GameData D, string raw)
        {
            foreach (var k in D.T.PIN_KO_KEYS) if (raw.StartsWith("[" + k + ":", StringComparison.Ordinal)) return true;
            return false;
        }

        // itemAbilities(it): 능력 글 목록(카드에 보이는 차례 — abOrder가 있으면 그 차례를 앞에)
        public static List<string> ItemAbilities(GameData D, AbSrc it)
        {
            var o = new List<string>();
            var u = it["u"];
            if (JsV.Truthy(u) && u is string us && D.KW.UNIQUE_ABIL != null && D.KW.UNIQUE_ABIL.ContainsKey(us)) o.Add("[" + D.KW.UNIQUE_ABIL[us].n + "]");
            if (JsV.Truthy(it["rob"])) o.Add("[강탈]");
            if (JsV.Truthy(it["leech"])) o.Add("[흡혈]");
            if (JsV.Truthy(it["veil"])) o.Add("[그림자 걸음]");
            if (JsV.Truthy(it["pact"])) o.Add("[피의 계약 " + JsV.Str(it["pact"]) + "]");
            if (JsV.Truthy(it["bleed"])) o.Add("[출혈 " + JsV.Str(it["bleed"]) + "]");
            if (JsV.Truthy(it["shred"])) o.Add("[관통]");
            if (JsV.Truthy(it["magic"])) o.Add("[방어무시]");
            if (JsV.Truthy(it["arcane"])) o.Add("[방어 이용 " + JsV.Str(it["arcane"]) + "]");
            if (JsV.Truthy(it["crit"])) o.Add("[치명]");
            if (JsV.Truthy(it["chain"])) o.Add("[연쇄]");
            if (JsV.Truthy(it["throw"])) o.Add(JsV.Truthy(it["every"]) ? "[사격 " + JsV.Str(it["throw"]) + "]" : "[투척 " + JsV.Str(it["throw"]) + "]");
            if (JsV.Truthy(it["ignite"])) o.Add("[점화 " + JsV.Str(it["ignite"]) + "]");
            if (JsV.Truthy(it["farmor"])) o.Add("[화염 갑주 " + JsV.Str(it["farmor"]) + "]");
            if (JsV.Truthy(it["shock"])) o.Add("[감전 " + JsV.Str(it["shock"]) + "]");
            if (JsV.Truthy(it["ranged"])) o.Add("[원거리]");
            if (JsV.Truthy(it["ward"])) o.Add("[가호 " + JsV.Str(it["ward"]) + "]");
            if (JsV.Truthy(it["heal"])) o.Add("[치유 " + JsV.Str(it["heal"]) + "]");
            if (JsV.Truthy(it["calm"])) o.Add("[바다의 보호 " + JsV.Str(it["calm"]) + "]");
            if (JsV.Truthy(it["swell"])) o.Add("[너울]");
            if (JsV.Truthy(it["tidal"])) o.Add("[물때 " + JsV.Str(it["tidal"]) + "]");
            var ag = it["auraG"];
            if (JsV.Truthy(it["aura"]) && JsV.Truthy(ag) && ag is string ags && D.KW.RARE_AURA != null && D.KW.RARE_AURA.ContainsKey(ags))
                o.Add("[" + D.KW.RARE_AURA[ags].n + " " + JsV.Str(it["aura"]) + "]");
            if (JsV.Truthy(it["shield"])) o.Add("[보호막 코인]");
            if (JsV.Truthy(it["thorns"])) o.Add("[가시 " + JsV.Str(it["thorns"]) + "]");
            if (JsV.Truthy(it["regen"])) o.Add("[재생 " + JsV.Str(it["regen"]) + "]");
            if (JsV.Truthy(it["bash"])) o.Add("[방패 반격]");
            if (JsV.Truthy(it["taunt"])) o.Add("[수호]");
            if (JsV.Truthy(it["purify"])) o.Add("[정화]");
            if (JsV.Truthy(it["firm"])) o.Add("[굳건]");
            if (JsV.Truthy(it["conduct"])) o.Add("[전도]");
            if (JsV.Truthy(it["mesmer"])) o.Add("[매혹]");
            foreach (var kn in D.T.SP_ABIL_NAMES) if (JsV.Truthy(it[kn[0]])) o.Add("[" + kn[1] + "]");
            o.AddRange(PinAbilities(D, it, true));
            if (JsV.Truthy(it["evName"])) o.Add("[" + JsV.Str(it["evName"]) + "]");
            if (it["abOrder"] is List<string> abOrder)
            {
                var first = new List<string>();
                foreach (var k in abOrder)
                {
                    var one = new OrderedMap<string, object>();
                    if (k == "evName") one["evName"] = it["evName"];
                    else { one[k] = it[k]; one["every"] = it["every"]; }
                    foreach (var x in ItemAbilities(D, AbSrc.Of(one))) if (o.Contains(x) && !first.Contains(x)) first.Add(x);
                }
                var r = new List<string>(first);
                foreach (var x in o) if (!first.Contains(x)) r.Add(x);
                return r;
            }
            return o;
        }

        // abilSlotsOf(src): 능력 칸 [{ k, v }] (카드에 보이는 차례) — src.slotKeys(내보낼 때 미리 계산한 차례 · 장착할 때 한 번인 칸은 빠짐)를 그대로 따른다
        public static List<AbSlot> AbilSlotsOf(GameData D, AbSrc src)
        {
            var out_ = new List<AbSlot>();
            var keys = src != null ? src["slotKeys"] as List<string> : null;
            if (keys == null) return out_;
            foreach (var k in keys) out_.Add(new AbSlot { k = k, v = src[k] });
            return out_;
        }

        // 불러올 때 slotKeys가 데이터와 어긋나지 않는지(두 방향): ① 모든 열쇠가 ABIL_SLOT_KEYS 안이고 · 중복 없고 · src에서 참이다,
        //   ② src에서 참인 ABIL_SLOT_KEYS 열쇠는 모두 slotKeys에 있다(능력을 더하고 slotKeys를 잊으면 멈춘다). 칸이 되지 않는 것은 JS abilSlotsOf가 거르던 것 가운데
        //   글을 읽지 않고 가려낼 수 있는 것뿐이다: evName이 장착 한 번 칸(evKind "life") · u가 UNIQUE_ABIL에 없음 · aura가 auraG 없음 또는 RARE_AURA에 없음(그때 itemAbilities가 글을 안 만든다).
        //   (글이 없거나 [고정:…] 꼴뿐인 칸은 이 열쇠들에서 나오지 않는다 — 그 밖의 열쇠는 늘 글이 있고 고정 꼴이 아니다)
        internal static void CheckSlotKeys(GameData D, string where, AbSrc src)
        {
            var keys = src != null ? src["slotKeys"] as List<string> : null;
            if (keys == null) return;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var k in keys)
            {
                if (!D.T.ABIL_SLOT_KEYS.Contains(k)) throw new DataException(where + ": slotKeys has unknown slot key '" + k + "'");
                if (!seen.Add(k)) throw new DataException(where + ": slotKeys repeats '" + k + "'");
                if (!JsV.Truthy(src[k])) throw new DataException(where + ": slotKeys lists '" + k + "' but it is not set");
            }
            foreach (var k in D.T.ABIL_SLOT_KEYS)
            {
                if (!JsV.Truthy(src[k]) || seen.Contains(k)) continue;
                if (k == "evName" && src["evKind"] as string == "life") continue;
                if (k == "u" && !(src[k] is string us && D.KW.UNIQUE_ABIL != null && D.KW.UNIQUE_ABIL.ContainsKey(us))) continue;
                if (k == "aura" && !(JsV.Truthy(src["auraG"]) && src["auraG"] is string ag && D.KW.RARE_AURA != null && D.KW.RARE_AURA.ContainsKey(ag))) continue;
                throw new DataException(where + ": ability '" + k + "' is set but missing from slotKeys (tools/oracle/export.js ruleFields)");
            }
        }

        // unitAbilSlots(c, im): own = 유닛 칸, keep = 붙는 아이템 칸, cut = 잘린 아이템 칸
        public static UnitSlots UnitAbilSlots(GameData D, CardDef c, ItemDef im)
        {
            var own = c != null && c.type == "unit" ? AbilSlotsOf(D, AbSrc.Of(c.gift)) : new List<AbSlot>();
            var all = im != null ? AbilSlotsOf(D, AbSrc.Of(im)) : new List<AbSlot>();
            int room = Math.Max(0, D.T.ABIL_CAP - own.Count);
            var r = new UnitSlots { own = own, keep = new List<AbSlot>(), cut = new List<AbSlot>() };
            for (int i = 0; i < all.Count; i++) (i < room ? r.keep : r.cut).Add(all[i]);
            return r;
        }

        // 673 cardsOfGroup(g): CARD_LIST.filter(c => c.group === g). C#의 CARD_LIST는 깃발 파일 차례라 JS 전체 차례와 다르지만,
        //   한 깃발로 거른 차례는 같다(R17 — tools/oracle/test.js가 깃발마다 지킨다)
        public static List<CardDef> CardsOfGroup(GameData D, string g)
        {
            var r = new List<CardDef>();
            foreach (var c in D.CARD_LIST) if (c.group == g) r.Add(c);
            return r;
        }

        // 679 itemClasses(itemCard): 아이템이 맞는 클래스(없으면 [공용])
        public static List<string> ItemClasses(CardDef itemCard)
        {
            return itemCard != null && itemCard.cls != null ? itemCard.cls : new List<string> { "공용" };
        }

        // 680 isAllClass(itemCard)
        public static bool IsAllClass(GameData D, CardDef itemCard)
        {
            var cs = ItemClasses(itemCard);
            return cs.Contains("공용") || D.T.CLASS_NAMES.TrueForAll(cs.Contains);   // ko-key: 아이템 cls 값 "공용" — 데이터가 한국어 열거값(cls · CLASS_NAMES)
        }

        // 681 classFits(itemCard, unitCard): 강화 카드(anyItem)는 어떤 아이템이든
        public static bool ClassFits(GameData D, CardDef itemCard, CardDef unitCard)
        {
            return itemCard != null && unitCard != null && (unitCard.anyItem || IsAllClass(D, itemCard) || ItemClasses(itemCard).Contains(unitCard.cl));
        }

        // 682 canEquip(itemCard, unitCard)
        public static bool CanEquip(GameData D, CardDef itemCard, CardDef unitCard) { return ClassFits(D, itemCard, unitCard); }

        // 684-688 classTagText(c): 유닛 [무도] · 아이템 [무장 전용] / [무장, 기도 전용] / [공용]
        public static string ClassTagText(GameData D, CardDef c)
        {
            if (c.type == "unit") return !string.IsNullOrEmpty(c.cl) ? "[" + c.cl + "]" : "";
            if (c.type == "item") return IsAllClass(D, c) ? "[공용]" : "[" + string.Join(", ", ItemClasses(c)) + " 전용]";
            return "";
        }
    }

    // 능력 칸 하나 { k: 데이터 열쇠, v: 값 } — JS의 raw("[가시 1]") 글은 화면용이라 싣지 않는다(필요하면 ItemAbilities로 만든다)
    public sealed class AbSlot
    {
        public string k;
        public object v;
    }

    public sealed class UnitSlots
    {
        public List<AbSlot> own, keep, cut;
    }

    // pinModes 결과 { a?, d?, h? } — "L" · "U" · "D", 없으면 null
    public sealed class PinModes
    {
        public string a, d, h;

        public string Get(string k)
        {
            switch (k) { case "a": return a; case "d": return d; case "h": return h; }
            return null;
        }

        public void Set(string k, string m)
        {
            switch (k)
            {
                case "a": a = m; break;
                case "d": d = m; break;
                case "h": h = m; break;
                default: throw new ArgumentException("pin stat " + k);
            }
        }

        public bool Any { get { return a != null || d != null || h != null; } }

        // Object.assign(this, o)
        public PinModes Assign(PinModes o)
        {
            var r = new PinModes { a = a, d = d, h = h };
            if (o.a != null) r.a = o.a;
            if (o.d != null) r.d = o.d;
            if (o.h != null) r.h = o.h;
            return r;
        }
    }

    // 능력 묶음 하나를 열쇠로 읽는다(JS의 gift · 아이템 객체 · t.gx · 임시 객체 { [k]: v }). 없는 열쇠는 null(= undefined).
    //   - 아이템은 잘린 능력 열쇠(itemKept — engine.js 57-69)를 뺀 모습으로도 본다(Cut).
    public sealed class AbSrc
    {
        readonly Gift _g;
        readonly ItemDef _im;
        readonly HashSet<string> _cut;
        readonly OrderedMap<string, object> _m;
        readonly OrderedMap<string, JsNumBool> _gx;

        AbSrc(Gift g, ItemDef im, HashSet<string> cut, OrderedMap<string, object> m, OrderedMap<string, JsNumBool> gx)
        {
            _g = g; _im = im; _cut = cut; _m = m; _gx = gx;
        }

        public static AbSrc Of(Gift g) { return g == null ? null : new AbSrc(g, null, null, null, null); }
        public static AbSrc Of(ItemDef im) { return im == null ? null : new AbSrc(null, im, null, null, null); }
        public static AbSrc Of(ItemDef im, HashSet<string> cut) { return im == null ? null : new AbSrc(null, im, cut, null, null); }
        public static AbSrc Of(OrderedMap<string, object> m) { return m == null ? null : new AbSrc(null, null, null, m, null); }
        public static AbSrc OfGx(OrderedMap<string, JsNumBool> gx) { return gx == null ? null : new AbSrc(null, null, null, null, gx); }

        public object this[string k]
        {
            get
            {
                if (_g != null) return GiftGet(_g, k);
                if (_im != null) return _cut != null && _cut.Contains(k) ? null : ItemGet(_im, k);
                if (_gx != null) { JsNumBool v; return _gx.TryGetValue(k, out v) ? JsV.Box(v) : null; }
                object o; return _m.TryGetValue(k, out o) ? o : null;
            }
        }

        static object GiftGet(Gift g, string k)
        {
            if (!g.Has(k)) return null;
            switch (k)
            {
                case "arcane": return (double)g.arcane;
                case "aura": return (double)g.aura;
                case "bleed": return (double)g.bleed;
                case "calm": return (double)g.calm;
                case "chain": return (double)g.chain;
                case "every": return (double)g.every;
                case "farmor": return (double)g.farmor;
                case "heal": return (double)g.heal;
                case "ignite": return (double)g.ignite;
                case "pact": return (double)g.pact;
                case "regen": return (double)g.regen;
                case "shield": return (double)g.shield;
                case "thorns": return (double)g.thorns;
                case "throw": return (double)g.@throw;
                case "tidal": return (double)g.tidal;
                case "ward": return (double)g.ward;
                case "bash": return g.bash;
                case "conduct": return g.conduct;
                case "firm": return g.firm;
                case "leech": return g.leech;
                case "purify": return g.purify;
                case "rob": return g.rob;
                case "swell": return g.swell;
                case "taunt": return g.taunt;
                case "veil": return g.veil;
                case "crit": return JsV.Box(g.crit);
                case "magic": return JsV.Box(g.magic);
                case "ranged": return JsV.Box(g.ranged);
                case "shred": return JsV.Box(g.shred);
                case "auraG": return g.auraG;
                case "evName": return g.evName;
                case "evText": return g.evText;
                case "evKind": return g.evKind;
                case "evN": return (double)g.evN;
                case "slotKeys": return g.slotKeys;
                case "u": return g.u;
            }
            throw new InvalidOperationException("gift key " + k + " has no reader");
        }

        static object ItemGet(ItemDef m, string k)
        {
            if (!m.Has(k)) return null;
            switch (k)
            {
                case "a": return (double)m.a;
                case "arcane": return (double)m.arcane;
                case "bleed": return (double)m.bleed;
                case "chain": return (double)m.chain;
                case "d": return (double)m.d;
                case "every": return (double)m.every;
                case "h": return (double)m.h;
                case "heal": return (double)m.heal;
                case "ignite": return (double)m.ignite;
                case "limit": return (double)m.limit;
                case "lv": return (double)m.lv;
                case "pact": return (double)m.pact;
                case "regen": return (double)m.regen;
                case "shield": return (double)m.shield;
                case "shock": return (double)m.shock;
                case "thorns": return (double)m.thorns;
                case "throw": return (double)m.@throw;
                case "ward": return (double)m.ward;
                case "bash": return m.bash;
                case "conduct": return m.conduct;
                case "devour": return m.devour;
                case "drain": return m.drain;
                case "firm": return m.firm;
                case "flow": return m.flow;
                case "huntfire": return m.huntfire;
                case "judge": return m.judge;
                case "leech": return m.leech;
                case "mark": return m.mark;
                case "mesmer": return m.mesmer;
                case "overload": return m.overload;
                case "riposte": return m.riposte;
                case "sentry": return m.sentry;
                case "special": return m.special;
                case "taunt": return m.taunt;
                case "veil": return m.veil;
                case "crit": return JsV.Box(m.crit);
                case "magic": return JsV.Box(m.magic);
                case "ranged": return JsV.Box(m.ranged);
                case "shred": return JsV.Box(m.shred);
                case "ev": return m.ev;
                case "ev9": return m.ev9;
                case "cat": return m.cat;
                case "desc": return m.desc;
                case "evName": return m.evName;
                case "evText": return m.evText;
                case "evKind": return m.evKind;
                case "evN": return (double)m.evN;
                case "slotKeys": return m.slotKeys;
                case "g": return m.g;
                case "icon": return m.icon;
                case "id": return m.id;
                case "n": return m.n;
                case "abOrder": return m.abOrder;
                case "cls": return m.cls;
                case "co": return m.co;
                case "lock": return m.@lock;
                case "set": return m.set;
                case "to": return m.to;
                case "pin": return m.pin;
                case "prev": return m.prev;
            }
            throw new InvalidOperationException("item key " + k + " has no reader");
        }
    }
}
