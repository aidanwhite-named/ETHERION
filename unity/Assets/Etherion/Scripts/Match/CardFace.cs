using System;
using System.Collections.Generic;
using Regex = System.Text.RegularExpressions.Regex;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Combat;
using Etherion.Core.Flow;
using Etherion.Core.State;

namespace Etherion.Client
{
    // 3단계 Task 5: 카드에 보일 값(순수 — UnityEngine 없음). 웹 js/view.js cardHTML(VJ:337) · statCellHTML(VJ:306) · js/game.js fieldCardHTML(GJ:2286)을 옮긴다.
    //   그리는 일은 CardView. 규칙 값은 Core(Engine · CardFns · MatchFlow)에서만 읽는다.
    public enum CardSize { Field, Hand, Zoom, Mulligan }

    // statCellHTML의 뜻: 원래 값보다 높음 Up · 낮음 Down · 체력이 최대보다 적음 Hurt(체력만, Up/Down보다 앞) · 레어 오라가 올림 Aura(가장 앞)
    public enum StatState { Base, Up, Down, Hurt, Aura }

    public enum ChipKind { Ability, Plain, Equip, Grant, Aura, Bleed, Off }

    public struct CoinMark { public int v, n; }

    public sealed class StatCell
    {
        public string key;                 // "a" · "d" · "h"
        public string val;                 // 보일 글(아이템은 "+1" · 고정 값, 붙는 값 없으면 "+0")
        public int num;                    // 유닛의 지금 값(아이템은 0)
        public StatState state;
        public string pin;                 // "L" 고정 · "U" 버팀 · "D" 눌림 · null
        public bool empty;                 // 아이템: 붙는 값 없음(흐린 +0)
        public List<CoinMark> coins = new List<CoinMark>();
    }

    public sealed class Chip { public string text; public ChipKind kind; public Chip(string t, ChipKind k) { text = t; kind = k; } }

    // 마법 짧은 문구 한 줄: "{적 앞 1개} ♥−1" → target "적 앞 1개", text "♥−1"
    public sealed class BriefLine { public string target, text, tone; }   // tone = 대상 칩 색을 정할 한국어 대상(번역 문구일 때 — 웹 spellBriefHTML tones)

    public sealed class CardFace
    {
        public string id, name, type, group, faction, grade, gradeName, el, artId, kindWord, kindRest, flavor, text;
        public int level, upkeep;
        public bool hidden, framed, playable, special, legend;
        public StatCell[] stats;                       // 유닛 a · d · h, 아이템은 붙는 값이 있을 때만, 마법은 null
        public List<Chip> chips = new List<Chip>();
        public List<BriefLine> brief = new List<BriefLine>();
        public string equipId;                         // 전장 유닛이 장착한 아이템 카드 id
        // 전장 유닛 상태 배지
        public bool shield, shieldHalf, taunt, rest, dying, fresh, locked;
        public int ward, thorns, bleed;

        public static readonly HashSet<string> FrameGroups = new HashSet<string> { "B1", "B2", "B3", "G1", "G2", "G3", "A1", "A2", "A3" };   // view.js FRAME_GROUPS

        static readonly Dictionary<string, string> KindWords = new Dictionary<string, string>
        {
            { "unit", "유닛" }, { "item", "아이템" }, { "atk", "공격 마법" }, { "def", "방어 마법" }, { "any", "공용 마법" }, { "hand", "계략 마법" },
        };

        // 카드 정의만(덱 · 상점 · 크게 보기의 원본 카드)
        public static CardFace Of(GameData D, CardDef c)
        {
            if (c == null) throw new ArgumentNullException("c");
            var f = Base(D, c);
            if (c.type == "unit") f.stats = UnitStats(D, c, null);
            else if (c.type == "item") f.stats = ItemStats(D, c);
            f.chips.AddRange(OwnChips(D, c, null));
            f.text = ZoomText(D, c);
            return f;
        }

        // 판 위의 카드(핸드 · 전장). viewer = 보는 사람(숨은 상대 마법 · 낼 수 있음을 그 사람 기준으로)
        public static CardFace Of(Match m, CardInst it, int viewer, CardSize size)
        {
            if (it == null) throw new ArgumentNullException("it");
            var D = m.D;
            var c = Engine.C(D, it);
            Player owner; bool onField;
            Locate(m, it, out owner, out onField);
            if (onField && MatchFlow.SpellHidden(m, it, owner, viewer))
                return new CardFace { id = null, name = "", text = "", hidden = true, type = "spell", level = 0, kindWord = "", kindRest = "", flavor = "" };

            var f = Base(D, c);
            var t = c.type == "unit" ? it.t : null;
            if (c.type == "unit") f.stats = UnitStats(D, c, onField ? it : null);
            else if (c.type == "item") f.stats = ItemStats(D, c);
            var off = t != null && t.off.HasValue ? t.off.Value : null;
            f.chips.AddRange(OwnChips(D, c, off));
            if (onField && t != null)
            {
                var im = Engine.ItemOf(D, it);
                if (it.item.HasValue && it.item.Value != null)
                {
                    f.equipId = it.item.Value.id;
                    CardDef ic; D.CARDS.TryGetValue(f.equipId, out ic);
                    f.chips.Add(new Chip("◆ " + (ic != null ? ic.name : f.equipId), ChipKind.Equip));
                    if (im != null)
                    {
                        // 붙는 아이템 칸만(유닛 능력 상한 ABIL_CAP에 잘린 칸은 뺀다 — equipChipsHTML)
                        var slots = CardFns.UnitAbilSlots(D, c, im);
                        var cut = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var s in slots.cut) cut.Add(s.k);
                        foreach (var raw in CardFns.ItemAbilities(D, AbSrc.Of(im, cut)))
                            if (!OnEquip(D, raw) && !CardFns.IsPinAb(D, raw) && !ChipOff(raw, off)) f.chips.Add(new Chip(Bare(raw), ChipKind.Ability));
                    }
                }
                if (t.gx.HasValue && t.gx.Value != null)
                    foreach (var raw in CardFns.ItemAbilities(D, AbSrc.OfGx(t.gx.Value))) if (!CardFns.IsPinAb(D, raw) && !ChipOff(raw, off)) f.chips.Add(new Chip("✦ " + Bare(raw), ChipKind.Grant));
                if (t.au.HasValue && t.au.Value != null && t.au.Value.src != null && D.KW.RARE_AURA != null)
                    foreach (var g in t.au.Value.src) { RareAuraDef ra; if (g != null && D.KW.RARE_AURA.TryGetValue(g, out ra)) f.chips.Add(new Chip("◎ " + ra.n, ChipKind.Aura)); }
                if (t.bleed.HasValue && t.bleed.Value > 0) { f.bleed = t.bleed.Value; f.chips.Add(new Chip("출혈 " + t.bleed.Value, ChipKind.Bleed)); }
                f.shield = t.shield.Truthy; f.shieldHalf = t.shield.IsString && t.shield.Str == "half";
                f.ward = t.ward > 0 && !t.wardUsed ? t.ward : 0;
                f.taunt = t.taunt; f.rest = t.rest; f.thorns = t.thorns; f.locked = t.@lock;
                f.dying = !t.alive;
                f.fresh = it.summoned.HasValue && it.summoned.Value == m.turn && m.phase != "combat";
            }
            if (!onField && owner != null && owner.idx == viewer && size == CardSize.Hand)
                f.playable = MatchFlow.CanPlay(m, owner, c) == null;   // handHTML GJ:2727: canPlay가 null이면 낼 수 있음(에테르 · 칸 · 단계 모두 canPlay 안)
            f.text = size == CardSize.Zoom ? ZoomText(D, c) : "";
            return f;
        }

        static CardFace Base(GameData D, CardDef c)
        {
            var f = new CardFace
            {
                id = c.id, name = c.name ?? "", type = c.type, group = c.group, faction = c.faction, el = c.el, artId = c.id,
                level = c.lv, upkeep = c.type == "unit" ? c.up : 0, flavor = c.flavor ?? "", special = c.special, legend = c.legend,
                framed = c.group != null && FrameGroups.Contains(c.group),
            };
            f.grade = Grades.GradeOf(D, c);
            GradeDef gd;
            f.gradeName = f.grade != null && D.T.GRADES != null && D.T.GRADES.TryGetValue(f.grade, out gd) ? gd.name : "";
            string w; f.kindWord = KindWords.TryGetValue(c.type ?? "", out w) ? w : "마법";
            f.kindRest = c.type == "unit" ? (c.special ? "" : c.kin ?? "") : c.type == "item" ? (CardFns.IsAllClass(D, c) ? "공용" : string.Join("·", CardFns.ItemClasses(c))) : "";
            if (c.type != "unit" && c.type != "item") f.brief = Brief(D, c);
            return f;
        }

        static void Locate(Match m, CardInst it, out Player owner, out bool onField)
        {
            foreach (var p in m.players)
            {
                if (p.field.Contains(it)) { owner = p; onField = true; return; }
                if (p.hand.Contains(it)) { owner = p; onField = false; return; }
            }
            owner = null; onField = false;
        }

        // 유닛 a · d · h. it(전장 유닛)이 있으면 지금 값 · 표시 · 오라(fieldCardHTML의 live)
        static StatCell[] UnitStats(GameData D, CardDef c, CardInst it)
        {
            var t = it != null ? it.t : null;
            var pm = CardFns.PinModesOf(c);
            var o = new StatCell[3];
            int i = 0;
            foreach (var k in new[] { "a", "d", "h" })
            {
                int bas = k == "a" ? c.a : k == "d" ? c.d : c.h;
                var s = new StatCell { key = k, num = bas, state = StatState.Base, pin = pm.Get(k) };
                if (t != null)
                {
                    int val = k == "a" ? t.a : k == "d" ? t.d : Math.Max(0, Engine.HpLeft(it));
                    s.num = val;
                    if (val > bas) s.state = StatState.Up; else if (val < bas) s.state = StatState.Down;
                    if (k == "h" && Engine.HpLeft(it) < t.h) s.state = StatState.Hurt;
                    var au = t.au.HasValue ? t.au.Value : null;
                    int? auk = au == null ? null : k == "a" ? au.a : k == "d" ? au.d : null;
                    if (auk.HasValue && auk.Value != 0) s.state = StatState.Aura;
                    var fl = t.floor == null ? null : k == "a" ? t.floor.a : k == "d" ? t.floor.d : t.floor.h;
                    s.pin = fl != null && !string.IsNullOrEmpty(fl.m) ? fl.m : null;   // livePins(GJ:2377): 이번 턴 표시만
                }
                s.val = s.num.ToString(System.Globalization.CultureInfo.InvariantCulture);
                s.coins = Marks(c.co, k);
                o[i++] = s;
            }
            return o;
        }

        // itemVstatsHTML(VJ:287): 붙는 값 · 고정 · 표시 · 코인 — 하나도 없으면 null(능력만 있는 아이템은 숫자 열이 없다)
        static StatCell[] ItemStats(GameData D, CardDef c)
        {
            var it = c.item; if (it == null) return null;
            var pm = CardFns.PinModesOf(it);
            bool any = it.set != null || it.a != 0 || it.d != 0 || it.h != 0 || (it.co != null && it.co.Count > 0) || pm.a != null || pm.d != null || pm.h != null;
            if (!any) return null;
            var o = new StatCell[3]; int i = 0;
            foreach (var k in new[] { "a", "d", "h" })
            {
                var s = new StatCell { key = k, state = StatState.Base, pin = pm.Get(k), coins = Marks(it.co, k) };
                int add = k == "a" ? it.a : k == "d" ? it.d : it.h;
                int? to = it.to != null && it.to.Has(k) ? CardFns.StatOf(it.to, k) : (int?)null;
                if (it.set != null) s.val = CardFns.StatOf(it.set, k).ToString(System.Globalization.CultureInfo.InvariantCulture);
                else if (to.HasValue) s.val = to.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                else if (add != 0) s.val = CardFns.SgnNum(add);
                else s.val = "";
                if (s.val == "" && s.coins.Count == 0 && s.pin == null) { s.val = "+0"; s.empty = true; }
                o[i++] = s;
            }
            return o;
        }

        // coinMarks(co, stat)(cards.js:200): 같은 앞면 값끼리 묶어 큰 값부터
        public static List<CoinMark> Marks(List<CoinDef> co, string stat)
        {
            var by = new SortedDictionary<int, int>(Comparer<int>.Create((x, y) => y.CompareTo(x)));
            if (co != null) foreach (var x in co) if (x.stat == stat) { int n; by.TryGetValue(x.v, out n); by[x.v] = n + x.n; }
            var o = new List<CoinMark>();
            foreach (var kv in by) o.Add(new CoinMark { v = kv.Key, n = kv.Value });
            return o;
        }

        // 카드 자신의 능력 칩: 유닛 = gift 능력(없으면 "일반공격"), 아이템 = 아이템 능력(표시 능력 빼고), 마법 = 없음(짧은 문구가 맡음)
        static List<Chip> OwnChips(GameData D, CardDef c, List<string> off)
        {
            var o = new List<Chip>();
            if (c.type == "unit")
            {
                if (c.gift != null)
                    foreach (var raw in CardFns.ItemAbilities(D, AbSrc.Of(c.gift)))
                        if (!OnEquip(D, raw) && !CardFns.IsPinAb(D, raw)) o.Add(new Chip(Bare(raw), ChipOff(raw, off) ? ChipKind.Off : ChipKind.Ability));
                if (o.Count == 0) o.Add(new Chip("일반공격", ChipKind.Plain));
            }
            else if (c.type == "item" && c.item != null)
                foreach (var raw in CardFns.ItemAbilities(D, AbSrc.Of(c.item))) if (!CardFns.IsPinAb(D, raw)) o.Add(new Chip(Bare(raw), ChipKind.Ability));
            return o;
        }

        static bool OnEquip(GameData D, string raw) { return raw.StartsWith("[생명 +", StringComparison.Ordinal); }   // ON_EQUIP_KW /^\[생명 \+/

        // chipOff(VJ:332): "[가시 2]"도 꺼진 이름 "가시"와 같은 능력
        static bool ChipOff(string raw, List<string> off)
        {
            if (off == null || off.Count == 0) return false;
            var k = Bare(raw);
            foreach (var n in off) if (k == n || k.StartsWith(n + " ", StringComparison.Ordinal)) return true;
            return false;
        }

        static string Bare(string raw) { return raw.StartsWith("[") && raw.EndsWith("]") ? raw.Substring(1, raw.Length - 2) : raw; }

        static readonly Regex BriefTarget = new Regex(@"^\{([^}]*)\}\s*");

        // SPELL_BRIEF(keywords.json): 줄은 "|", 줄 앞 "{대상}"
        static List<BriefLine> Brief(GameData D, CardDef c)
        {
            var o = new List<BriefLine>();
            string b;
            if (D.KW.SPELL_BRIEF == null || c.id == null || !D.KW.SPELL_BRIEF.TryGetValue(c.id, out b) || string.IsNullOrEmpty(b)) return o;
            var ko = b.Split('|');
            var loc = Lang.Brief(c.id);   // 7단계: 카드 ID 번역 문구(cards.<말>.js b) — 대상 칩 색은 한국어 문구의 같은 줄에서
            var lines = loc != null ? loc.Split('|') : ko;
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                var mt = BriefTarget.Match(line);
                string tone = null;
                if (loc != null && i < ko.Length) { var mk = BriefTarget.Match(ko[i]); if (mk.Success) tone = mk.Groups[1].Value; }
                o.Add(mt.Success ? new BriefLine { target = mt.Groups[1].Value, text = line.Substring(mt.Length), tone = tone } : new BriefLine { target = null, text = line });
            }
            return o;
        }

        // 크게 보기 글: 능력마다 "[이름] 뜻"(ITEM_KW의 {n}을 채움), 마법은 카드 글
        static string ZoomText(GameData D, CardDef c)
        {
            if (c.type != "unit" && c.type != "item") return c.text ?? "";
            var src = c.type == "unit" ? AbSrc.Of(c.gift) : AbSrc.Of(c.item);
            if (src == null) return c.text ?? "";
            var lines = new List<string>();
            foreach (var raw in CardFns.ItemAbilities(D, src))
            {
                if (CardFns.IsPinAb(D, raw)) continue;
                lines.Add(Lang.On ? Lang.Tr(raw) + " " + Lang.Tr(KwDesc(D, raw, c)) : raw + " " + KwDesc(D, raw, c));   // 말을 바꿀 때는 이름 · 뜻을 따로(웹은 칩 · 뜻이 다른 글 마디)
            }
            if (!string.IsNullOrEmpty(c.text)) lines.Add(c.text);
            return string.Join("\n", lines);
        }

        static readonly Regex NumTail = new Regex(@"^(.*?)\s+([+−-]?\d+)$");

        static string KwDesc(GameData D, string raw, CardDef c)
        {
            var k = Bare(raw); string n = null;
            var mt = NumTail.Match(k);
            if (mt.Success) { k = mt.Groups[1].Value; n = mt.Groups[2].Value; }
            string d = null;
            if (D.KW.ITEM_KW != null) D.KW.ITEM_KW.TryGetValue(k, out d);
            if (d == null && D.KW.SPELL_KW != null) D.KW.SPELL_KW.TryGetValue(k, out d);
            if (d == null && D.KW.UNIQUE_ABIL != null) foreach (var kv in D.KW.UNIQUE_ABIL) if (kv.Value.n == k) { d = kv.Value.text; break; }
            if (d == null && c.gift != null && c.gift.evName == k) d = c.gift.evText;
            if (d == null && c.item != null && c.item.evName == k) d = c.item.evText;
            if (d == null) return "";
            d = d.Replace("{spread}", BurnSpread(n));
            return n != null ? d.Replace("{n}", n) : d;
        }

        // [점화] · [화염 갑주]의 번짐 글 {spread}(js/cards.js burnSpreadText 긴 뜻) — 그 카드의 숫자로, 화상 1은 번지지 않으니 뺀다
        public static string BurnSpread(string n)
        {
            int v;
            if (string.IsNullOrEmpty(n) || !int.TryParse(n.Replace("−", "-"), out v)) return " 수치가 2 이상이면 꺼질 때 양옆 유닛에게 1 적은 화상으로 번짐.";
            if (v < 2) return "";
            int m = v - 1; var ms = m.ToString(); char last = ms[ms.Length - 1];
            return " 꺼질 때 양옆 유닛에게 [화상 " + ms + "]" + (last == '0' || last == '3' || last == '6' ? "으로" : "로") + " 번짐.";
        }
    }
}
