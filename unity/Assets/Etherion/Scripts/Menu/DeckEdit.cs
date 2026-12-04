using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Client
{
    // 6단계 Task 4: 덱 조정실의 화면 없는 일(웹 showEditor의 E 상태 · setCount · 거르기 · 계기판 글 · 덱 점수 평가 · deckcode.js).
    //   카드 장수 규칙(같은 카드 최대 · 유니크 종 수 · 덱 장수)은 Core(CardFns · Grades)를 쓰고, 저장이 바른지는 서버가 다시 본다(saveDeck → validateDeck).
    //   보유 장수는 서버가 준 me 사본(collection · admin/guest = 모든 카드)에서 읽기만 한다.
    public sealed class DeckEdit
    {
        public readonly GameData D;
        public readonly string F;
        public JObject Me;
        public OrderedMap<string, int> Cards = new OrderedMap<string, int>();
        public string Name = "";
        // 보관함 거르기(type · kind · lv · grade · q · hideOut · own) · 내 덱 거르기(dType · dKind · dGrade) · 보이는 쪽(scope)
        public string Type = "all", Kind = "all", Grade = "", Q = "", Own = "have", Scope = "pool", DType = "all", DKind = "all", DGrade = "";
        public int Lv;
        public bool HideOut;

        public static readonly (string key, string label)[] PoolTypes = { ("all", "전체"), ("unit", "유닛"), ("spell", "마법"), ("item", "아이템"), ("upgrade", "업그레이드") };
        public static readonly (string key, string label, string tip)[] SpellKinds = { ("atk", "공격", "내 공격 턴에만"), ("def", "방어", "내 방어 턴에만"), ("any", "공용", "어느 턴에든"), ("hand", "계략", "칸 없이 바로 발동") };
        public static readonly Dictionary<string, (string t, string sub)> PoolSecs = new Dictionary<string, (string, string)>
        {
            { "unit", ("유닛", "") }, { "atk", ("공격 마법", "내 공격 턴 · 뒷면으로 칸에") }, { "def", ("방어 마법", "내 방어 턴 · 뒷면으로 칸에") },
            { "any", ("공용 마법", "어느 턴이든 · 뒷면으로 칸에") }, { "hand", ("계략 마법", "칸 없이 내는 즉시 발동") }, { "item", ("아이템", "") },
        };
        static readonly Dictionary<string, int> TypeOrder = new Dictionary<string, int> { { "unit", 0 }, { "atk", 1 }, { "def", 2 }, { "any", 3 }, { "hand", 4 }, { "item", 5 } };
        static readonly (double r, string t)[] Tiers = { (1.25, "S"), (1.12, "A"), (0.95, "B"), (0.8, "C"), (0, "D") };

        public DeckEdit(GameData d, JObject me, string f)
        {
            D = d; Me = me; F = f;
            FromStore();
        }

        public int N { get { return D.RULES.deckSize; } }
        public bool All { get { return LobbyData.AllCards(Me); } }
        public int Count { get { return LobbyData.Count(Cards); } }
        public int In(string id) { int n; return Cards.TryGetValue(id, out n) ? n : 0; }
        public int Max(string id) { return CardFns.MaxCopiesOf(D, D.CARDS[id]); }

        // Store.ownedCount: 관리자 · 손님은 최대 장수, 아니면 min(최대, collection)
        public int Owned(string id)
        {
            if (!D.CARDS.ContainsKey(id)) return 0;
            if (All) return Max(id);
            var col = Me == null ? null : Me["collection"] as JObject;
            int have = col != null && col[id] != null && col[id].Type == JTokenType.Integer ? (int)col[id] : 0;
            return Math.Min(Max(id), have);
        }
        public int Bought(string id) { var col = Me == null ? null : Me["collection"] as JObject; return col != null && col[id] != null && col[id].Type == JTokenType.Integer ? (int)col[id] : 0; }
        // u.fresh[id]가 참(JS 참 값)인가
        public bool Fresh(string id)
        {
            var fr = Me == null ? null : Me["fresh"] as JObject; var t = fr == null ? null : fr[id];
            if (t == null) return false;
            switch (t.Type)
            {
                case JTokenType.Null: case JTokenType.Undefined: return false;
                case JTokenType.Boolean: return (bool)t;
                case JTokenType.Integer: case JTokenType.Float: return (double)t != 0;
                case JTokenType.String: return ((string)t).Length > 0;
                default: return true;
            }
        }
        public int Cap(string id) { return Math.Min(Max(id), Owned(id)); }

        // ── 저장된 덱 · 초안 ──
        public JObject SavedDeck() { var ds = Me == null ? null : Me["decks"] as JObject; return ds == null ? null : ds[F] as JObject; }
        public JObject Draft() { var ds = Me == null ? null : Me["drafts"] as JObject; return ds == null ? null : ds[F] as JObject; }
        public OrderedMap<string, int> SavedCards() { return LobbyData.Cards(D, Me, F); }
        public string SavedName() { var d = SavedDeck(); var n = d == null ? null : d.Value<string>("name"); return string.IsNullOrEmpty(n) ? StarterName : n; }
        public string StarterName { get { return D.T.GROUPS[F].name + " 기본 덱"; } }

        // fromStore: 초안이 있으면 초안, 없으면 저장된 덱
        public void FromStore()
        {
            var dr = Draft();
            var src = dr != null && dr["cards"] is JObject ? Map((JObject)dr["cards"]) : SavedCards();
            Cards = new OrderedMap<string, int>(); foreach (var kv in src) Cards[kv.Key] = kv.Value;
            var nm = dr != null ? dr.Value<string>("name") : null;
            Name = !string.IsNullOrEmpty(nm) ? nm : SavedName();
        }

        static OrderedMap<string, int> Map(JObject o)
        {
            var m = new OrderedMap<string, int>();
            foreach (var p in o.Properties()) if (p.Value.Type == JTokenType.Integer && (int)p.Value > 0) m[p.Name] = (int)p.Value;
            return m;
        }
        public static JObject Json(OrderedMap<string, int> m) { var o = new JObject(); foreach (var kv in m) if (kv.Value > 0) o[kv.Key] = kv.Value; return o; }

        // Store.setDraft의 same: 이름과 카드(정렬해 견줌)가 저장된 덱과 같으면 초안이 없다
        public bool SameAsSaved()
        {
            var sv = SavedCards();
            string nm = Name.Length > 40 ? Name.Substring(0, 40) : Name;
            var d = SavedDeck(); string sn = d == null ? StarterName : d.Value<string>("name") ?? "";
            if (nm != sn) return false;
            string K(OrderedMap<string, int> m) { return string.Join(",", m.Where(kv => kv.Value > 0).Select(kv => kv.Key + "*" + kv.Value).OrderBy(x => x, StringComparer.Ordinal)); }
            return K(Cards) == K(sv);
        }
        public bool Dirty { get { return !SameAsSaved(); } }

        // 기기 사본의 drafts를 고침(서버에는 setDraft로 따로) — 같으면 지움
        public void PutDraftLocal()
        {
            if (Me == null) return;
            var ds = Me["drafts"] as JObject;
            if (SameAsSaved()) { if (ds != null) ds.Remove(F); return; }
            if (ds == null) { ds = new JObject(); Me["drafts"] = ds; }
            ds[F] = new JObject { ["cards"] = Json(Cards), ["name"] = Name.Length > 40 ? Name.Substring(0, 40) : Name, ["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
        }

        // ── 넣고 빼기(setCount) ── 돌려주는 값: 바뀌었나. alarm = 경보 글(warn이면 노란 경보), later = 넣은 뒤 띄울 경보
        public bool SetCount(string id, int k, out string alarm, out bool warn, out string later)
        {
            alarm = null; later = null; warn = false;
            if (!D.CARDS.ContainsKey(id)) return false;
            var c = D.CARDS[id]; int inDeck = In(id), own = Owned(id), cap = Cap(id), max = Max(id);
            k = Math.Max(0, k);
            if (k > inDeck)
            {
                if (inDeck >= own) { warn = true; alarm = All ? "이 카드는 더 넣을 수 없습니다." : "덱 밖에 남은 “" + c.name + "”가 없습니다. 상점에서 더 사세요."; return false; }
                if (inDeck >= max) { warn = true; alarm = max < D.RULES.maxCopies ? "“" + c.name + "”는 덱에 " + max + "장만 넣을 수 있습니다." : "같은 카드는 " + D.RULES.maxCopies + "장까지입니다."; return false; }
                var ub = CardFns.UniqueBlock(D, Cards, id);
                if (ub != null) { warn = true; alarm = ub + " 다른 유니크를 빼고 넣으세요."; return false; }
                int room = N - Count;
                if (room <= 0) { alarm = "<b>덱이 가득 찼습니다 (" + N + " / " + N + ")</b> — " + N + "장을 넘길 수 없습니다. 다른 카드를 빼고 넣으세요."; return false; }
                int want = k;
                k = Math.Min(k, Math.Min(cap, inDeck + room));
                if (want > k && inDeck + room < want) later = N + "장까지만 넣었습니다. 더 넣으려면 다른 카드를 빼세요.";
            }
            if (k == inDeck) return false;
            if (k > 0) Cards[id] = k; else Cards.Remove(id);
            if (k > inDeck && Me != null && Me["fresh"] is JObject fr && fr[id] != null) fr.Remove(id);   // 넣으면 NEW 표시가 지워진다(soft freshDrop으로 서버에)
            return true;
        }
        public bool Add(string id, int n, out string alarm, out bool warn, out string later) { return SetCount(id, In(id) + n, out alarm, out warn, out later); }
        public bool Remove(string id, out string alarm, out bool warn, out string later) { return SetCount(id, In(id) - 1, out alarm, out warn, out later); }
        public bool Fill(string id, out string alarm, out bool warn, out string later) { return SetCount(id, Cap(id), out alarm, out warn, out later); }
        // 더블클릭: 없으면 가득, 가득이면 모두 빼기, 그 사이면 아무 일 없음
        public bool DoubleTap(string id, out string alarm, out bool warn, out string later)
        {
            alarm = later = null; warn = false;
            int inDeck = In(id);
            if (inDeck == 0) return Fill(id, out alarm, out warn, out later);
            if (inDeck >= Cap(id)) return SetCount(id, 0, out alarm, out warn, out later);
            return false;
        }
        // 마름모: 같은 칸을 다시 누르면 하나 내림
        public bool Pip(string id, int k, out string alarm, out bool warn, out string later) { return SetCount(id, k == In(id) ? k - 1 : k, out alarm, out warn, out later); }

        public void Clear() { Cards = new OrderedMap<string, int>(); }
        public void Starter()
        {
            var own = new OrderedMap<string, int>();
            foreach (var kv in D.STARTER_DECKS[F]) { int k = Math.Min(kv.Value, Owned(kv.Key)); if (k > 0) own[kv.Key] = k; }
            Cards = own; Name = StarterName;
        }
        public void Revert() { Cards = new OrderedMap<string, int>(); foreach (var kv in SavedCards()) Cards[kv.Key] = kv.Value; Name = SavedName(); }

        // ── 계기판 ──
        public (string cls, string text) Status()
        {
            int n = Count;
            if (n > N) return ("bad", (n - N) + "장 초과 — 빼야 저장할 수 있습니다");
            if (n < N) return ("need", (N - n) + "장 더 넣어야 저장할 수 있습니다");
            return Dirty ? ("ready", N + "장 완성 — 저장할 수 있습니다") : ("ok", "저장됨 · 출전 준비 완료");
        }
        public bool CanSave { get { return Count == N && Dirty; } }
        public string SaveLabel { get { int n = Count; return n != N ? "저장 <size=70%>" + (n < N ? (N - n) + "장 부족" : (n - N) + "장 초과") + "</size>" : Dirty ? "저장" : "저장됨"; } }
        public bool CanPlay { get { return !Dirty && LobbyData.Playable(D, Me, F); } }

        public static string KindOf(CardDef c) { return LobbyData.KindOf(c); }
        public int GradeRank(CardDef c) { var g = Grades.GradeOf(D, c); return D.T.GRADES.ContainsKey(g) ? (int)D.T.GRADES[g].rank : 0; }
        int Order(CardDef c) { int o; return TypeOrder.TryGetValue(c.type, out o) ? o : 9; }
        public List<CardDef> Sort(IEnumerable<CardDef> cs) { return cs.OrderBy(Order).ThenBy(c => c.lv).ThenBy(GradeRank).ThenBy(c => c.id, StringComparer.Ordinal).ToList(); }

        // 덱 차례(sortDeckCards)의 카드 · 칸마다 종류(계기판)
        public List<CardDef> DeckCards() { return Sort(Cards.Where(kv => kv.Value > 0 && D.CARDS.ContainsKey(kv.Key)).Select(kv => D.CARDS[kv.Key])); }
        public List<string> GaugeKinds() { var l = new List<string>(); foreach (var c in DeckCards()) for (int i = 0; i < In(c.id); i++) l.Add(KindOf(c)); return l; }
        public (int unit, int spell, int item) Mix()
        {
            int u = 0, s = 0, it = 0;
            foreach (var c in DeckCards()) { int k = In(c.id); if (c.type == "unit") u += k; else if (c.type == "item") it += k; else s += k; }
            return (u, s, it);
        }
        public int[] Curve() { var r = new int[8]; foreach (var c in DeckCards()) if (c.lv >= 1 && c.lv <= 8) r[c.lv - 1] += In(c.id); return r; }

        // ── 거르기 ──
        public static bool TypeMatch(CardDef c, string type, string kind)
        {
            if (type == "upgrade") return !string.IsNullOrEmpty(c.@base);
            if (type == "unit") return c.type == "unit";
            if (type == "item") return c.type == "item";
            if (type == "spell") return c.type != "unit" && c.type != "item" && (kind == "all" || c.type == kind);
            return true;
        }
        public List<CardDef> GroupCards() { return CardFns.CardsOfGroup(D, F).Where(c => !c.retired).ToList(); }

        // 종류 · 등급 칸을 뺀 거르기(보유 · 레벨 · 검색 · 남은 카드)를 거친 보관함 카드
        public List<CardDef> PoolPre()
        {
            return GroupCards().Where(c => (Lv == 0 || c.lv == Lv) && (Q.Length == 0 || c.name.Contains(Q)))
                .Where(c => (Type == "upgrade" && !string.IsNullOrEmpty(c.@base)) || Own == "every" ? true : Own == "bought" ? Bought(c.id) > 0 : Own == "fresh" ? Fresh(c.id) : Owned(c.id) > 0)
                .Where(c => !HideOut || Owned(c.id) - In(c.id) > 0).ToList();
        }

        public sealed class Rows
        {
            public List<(string type, string kind, string label, int n, bool on)> kinds = new List<(string, string, string, int, bool)>();
            public List<(string grade, int n, bool on)> grades = new List<(string, int, bool)>();
            public int all;
            public List<CardDef> sel;
        }
        // filterRows: 종류 칸(다른 거르기 + 등급을 거친 수) · 등급 칸(종류를 거친 수) · 고른 카드. 고른 등급이 사라지면 '모든 등급'
        Rows FilterRows(List<CardDef> list, Func<CardDef, int> cnt, string type, string kind, ref string grade)
        {
            var R = new Rows();
            string gsel = grade;
            int Sum(IEnumerable<CardDef> a) { return a.Sum(cnt); }
            var bas = list.Where(c => TypeMatch(c, type, kind)).ToList();
            var preG = list.Where(c => gsel == "" || Grades.GradeOf(D, c) == gsel).ToList();
            void K(string t, string k, string label) { R.kinds.Add((t, k, label, Sum(preG.Where(c => TypeMatch(c, t, k ?? "all"))), type == t && (t != "spell" || kind == (k ?? "all")))); }
            K("all", null, "전체"); K("unit", null, "유닛"); K("spell", null, "마법");
            foreach (var sk in SpellKinds) K("spell", sk.key, sk.label);
            K("item", null, "아이템"); K("upgrade", null, "업그레이드");
            var gN = new Dictionary<string, int>();
            foreach (var c in bas) { var g = Grades.GradeOf(D, c); gN[g] = (gN.ContainsKey(g) ? gN[g] : 0) + cnt(c); }
            if (grade != "" && !gN.ContainsKey(grade)) grade = "";
            R.all = Sum(bas);
            foreach (var kv in D.T.GRADES) if (gN.ContainsKey(kv.Key)) R.grades.Add((kv.Key, gN[kv.Key], grade == kv.Key));
            string gg = grade;
            R.sel = bas.Where(c => gg == "" || Grades.GradeOf(D, c) == gg).ToList();
            return R;
        }
        public Rows PoolRows() { return FilterRows(PoolPre(), c => 1, Type, Kind, ref Grade); }
        public Rows DeckRows()
        {
            var list = DeckCards().Where(c => Q.Length == 0 || c.name.Contains(Q)).ToList();
            return FilterRows(list, c => In(c.id), DType, DKind, ref DGrade);
        }
        // 보이는 카드(보관함 또는 내 덱) — 종류 · 레벨 · 등급 · id 차례
        public List<CardDef> Visible() { var p = PoolRows(); var d = DeckRows(); return Sort(Scope == "deck" ? d.sel : p.sel); }

        // 종류 칸 누르기: 같은 마법 종류를 다시 누르면 모든 마법
        public void PickKind(bool deck, string t, string k)
        {
            if (!deck) { bool again = Scope == "pool" && t == "spell" && k != null && Type == "spell" && Kind == k; Type = t; Kind = t == "spell" && k != null && !again ? k : "all"; Scope = "pool"; }
            else { bool again = Scope == "deck" && t == "spell" && k != null && DType == "spell" && DKind == k; DType = t; DKind = t == "spell" && k != null && !again ? k : "all"; Scope = "deck"; }
        }
        public void PickGrade(bool deck, string g)
        {
            if (!deck) { Grade = Scope == "pool" && Grade == g ? "" : g; Scope = "pool"; }
            else { DGrade = Scope == "deck" && DGrade == g ? "" : g; Scope = "deck"; }
        }
        public void PickLv(int lv) { Scope = "pool"; Lv = Lv == lv && lv != 0 ? 0 : lv; }

        public List<(string key, string label)> OwnChips()
        {
            var cs = GroupCards();
            int fresh = cs.Count(c => Fresh(c.id)), bought = cs.Count(c => Bought(c.id) > 0);
            return All ? new List<(string, string)> { ("have", "모든 카드"), ("bought", "상점에서 산 카드 " + bought), ("fresh", "새로 산 카드 " + fresh) }
                       : new List<(string, string)> { ("have", "가진 카드"), ("fresh", "새로 산 카드 " + fresh), ("every", "모든 카드 (못 가진 것도)") };
        }
        public string EmptyText()
        {
            if (Scope == "deck") return Count > 0 ? "내 덱에 이 조건의 카드가 없습니다." : "운명의 서가 비어 있습니다. 카드 보관함에서 카드를 넣으세요.";
            return Own == "fresh" ? "새로 산 카드가 없습니다. 상점에서 카드를 사면 여기 NEW로 나옵니다." : Own == "bought" ? "상점에서 산 이 단체의 카드가 없습니다." : "조건에 맞는 카드가 없습니다.";
        }

        // ── 덱 점수 · 평가(deckScoreHTML) ── 기본 덱 점수에 견준 비율(장수가 모자라면 같은 평균으로 채웠다고 봄)
        public (string tier, int total, int grade, int lv, int n, int starter, int diff) Score()
        {
            var sc = Grades.DeckScore(D, Cards); var st = Grades.DeckScore(D, D.STARTER_DECKS[F]);
            double ratio = st.total != 0 ? sc.total * ((double)N / Math.Max(1, sc.n)) / st.total : 1;
            string tier = sc.n == 0 ? "–" : Tiers.First(t => ratio >= t.r).t;
            return (tier, sc.total, sc.grade, sc.lv, sc.n, st.total, (int)Math.Round((ratio - 1) * 100, MidpointRounding.AwayFromZero));
        }

        // ── 덱 코드(js/deckcode.js) ── E1:<깃발>:<카드>[*장수],… (깃발- 머리는 떼고, 1장은 장수를 적지 않음)
        public static string Encode(GameData D, string g, OrderedMap<string, int> cards)
        {
            var ids = cards.Where(kv => kv.Value > 0 && D.CARDS.ContainsKey(kv.Key)).Select(kv => kv.Key).OrderBy(x => x, StringComparer.Ordinal);
            return "E1:" + g + ":" + string.Join(",", ids.Select(id => (id.StartsWith(g + "-", StringComparison.Ordinal) ? id.Substring(g.Length + 1) : id) + (cards[id] > 1 ? "*" + cards[id] : "")));
        }
        public sealed class Decoded { public bool ok; public string msg, g; public OrderedMap<string, int> cards = new OrderedMap<string, int>(); public List<string> skipped = new List<string>(); }
        public static Decoded Decode(GameData D, string text)
        {
            var m = Regex.Match(Regex.Replace(text ?? "", @"\s+", ""), @"E1:([A-Z]\d):([A-Za-z0-9\-*,]*)");
            if (!m.Success || !D.T.GROUPS.ContainsKey(m.Groups[1].Value)) return new Decoded { ok = false, msg = "덱 코드가 아닙니다. E1: 로 시작하는 글을 붙여 넣어 주세요." };
            var r = new Decoded { ok = true, g = m.Groups[1].Value };
            foreach (var part in m.Groups[2].Value.Split(',').Where(x => x.Length > 0))
            {
                var sp = part.Split('*'); string raw = sp[0];
                string id = Regex.IsMatch(raw, @"^\d+$") ? r.g + "-" + raw : raw;
                double kd; int n = sp.Length > 1 && double.TryParse(sp[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out kd) && kd >= 1 ? (int)Math.Floor(kd) : 1;
                n = Math.Max(1, Math.Min(9, n));
                CardDef c;
                if (!D.CARDS.TryGetValue(id, out c) || c.group != r.g || c.retired) { r.skipped.Add(raw); continue; }
                int have; r.cards.TryGetValue(id, out have);
                r.cards[id] = Math.Min(CardFns.MaxCopiesOf(D, c), have + n);
            }
            return r;
        }
        // 받은 코드 넣기: 가진 장수까지만. 돌려주는 값 = 끝난 글(빠진 카드 · 건너뛴 수) 또는 막힌 까닭(ok=false)
        public (bool ok, string msg, int got, List<string> shortList, int skipped) ApplyCode(string text)
        {
            var r = Decode(D, text);
            if (!r.ok) return (false, r.msg, 0, null, 0);
            if (r.g != F) return (false, "“" + D.T.GROUPS[r.g].name + "” 깃발의 덱입니다. 그 깃발의 덱 조정실에서 넣어 주세요.", 0, null, 0);
            var own = new OrderedMap<string, int>(); var sh = new List<string>();
            foreach (var kv in r.cards)
            {
                int have = Owned(kv.Key), k = Math.Min(kv.Value, have);
                if (k > 0) own[kv.Key] = k;
                if (have < kv.Value) sh.Add(D.CARDS[kv.Key].name + " " + (kv.Value - have) + "장");
            }
            Cards = own;
            return (true, null, LobbyData.Count(own), sh, r.skipped.Count);
        }
    }
}
