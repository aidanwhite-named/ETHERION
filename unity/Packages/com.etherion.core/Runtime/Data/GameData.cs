using System;
using System.Collections.Generic;
using System.IO;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Data
{
    // manifest.json
    public sealed class Manifest : JsObj
    {
        public string baseline;
        public int activeCount, totalCount;
        public List<string> groups, functions, chainOnly;
        public OrderedMap<string, string> skipped;

        internal static Manifest Read(JToken t, string file)
        {
            var at = new At(file, "");
            var o = R.Obj(t, at); var r = new Manifest();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); r.Seen(k);
                switch (k)
                {
                    case "baseline": r.baseline = R.Str(v, a); break;
                    case "activeCount": r.activeCount = R.Int(v, a); break;
                    case "totalCount": r.totalCount = R.Int(v, a); break;
                    case "groups": r.groups = R.StrList(v, a); break;
                    case "functions": r.functions = R.StrList(v, a); break;
                    case "skipped": r.skipped = R.Map(v, a, R.Str); break;
                    case "chainOnly": r.chainOnly = R.StrList(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            foreach (var need in new[] { "baseline", "activeCount", "totalCount", "groups", "functions", "skipped", "chainOnly" })
                if (!r.Has(need)) throw at.Fail("missing key '" + need + "'");
            return r;
        }
    }

    // 게임 데이터(JS의 RULES · CARDS · CARD_LIST · STARTER_DECKS · HARD_DECKS · 키워드 · 표). 읽기 전용으로 쓴다.
    public sealed class GameData
    {
        public string Baseline;
        public Manifest Manifest;
        public RulesDef RULES;
        // 파일 차례: manifest.groups 차례의 깃발 파일, 그다음 _misc.json (JS의 전역 끼워 넣기 차례는 재현하지 않는다 — QUIRKS)
        public OrderedMap<string, CardDef> CARDS;
        // active:true 카드, CARDS와 같은 차례
        public IReadOnlyList<CardDef> CARD_LIST;
        public OrderedMap<string, OrderedMap<string, int>> STARTER_DECKS, HARD_DECKS;
        public Keywords KW;
        public Tables T;
        // 메타 규칙의 표(Data/meta.json, 서버 계획 Task 5). 파일이 없으면 null — 대전 규칙은 이것 없이 돈다
        public Etherion.Core.Meta.MetaTables Meta;

        // dataDir = Data/ 폴더
        public static GameData Load(string dataDir)
        {
            return Load(rel => File.ReadAllText(Path.Combine(dataDir, rel.Replace('/', Path.DirectorySeparatorChar))));
        }

        // readFile: Data/ 기준 상대 경로("manifest.json" · "cards/B1.json" …) → 글
        public static GameData Load(Func<string, string> readFile)
        {
            var d = new GameData();
            d.Manifest = Manifest.Read(R.Parse(readFile("manifest.json"), "manifest.json"), "manifest.json");
            if (d.Manifest.baseline != CoreInfo.BaselineCommit)
                throw new DataException("manifest.json: baseline '" + d.Manifest.baseline + "' differs from Core baseline '" + CoreInfo.BaselineCommit + "'");
            d.Baseline = d.Manifest.baseline;

            d.RULES = RulesDef.Read(R.Parse(readFile("rules.json"), "rules.json"), "rules.json");
            d.KW = Keywords.Read(R.Parse(readFile("keywords.json"), "keywords.json"), "keywords.json");
            d.T = Tables.Read(R.Parse(readFile("tables.json"), "tables.json"), "tables.json");

            d.CARDS = new OrderedMap<string, CardDef>();
            var list = new List<CardDef>();
            var files = new List<string>(d.Manifest.groups);
            files.Add("_misc");
            foreach (var g in files)
            {
                var rel = "cards/" + g + ".json";
                var root = R.Obj(R.Parse(readFile(rel), rel), new At(rel, ""));
                foreach (var prop in root.Properties())
                {
                    if (d.CARDS.ContainsKey(prop.Name)) throw new DataException(prop.Name + ": duplicate card id (in " + rel + ")");
                    var c = CardDef.Read(prop.Value, prop.Name);
                    CardFns.CheckSlotKeys(d, prop.Name + ".gift", AbSrc.Of(c.gift));
                    CardFns.CheckSlotKeys(d, prop.Name + ".item", AbSrc.Of(c.item));
                    d.CARDS[prop.Name] = c;
                    if (c.active) list.Add(c);
                }
            }
            d.CARD_LIST = list;
            if (d.CARDS.Count != d.Manifest.totalCount)
                throw new DataException("manifest.json: totalCount " + d.Manifest.totalCount + " but loaded " + d.CARDS.Count + " cards");
            if (list.Count != d.Manifest.activeCount)
                throw new DataException("manifest.json: activeCount " + d.Manifest.activeCount + " but loaded " + list.Count + " active cards");

            var decks = R.Obj(R.Parse(readFile("decks.json"), "decks.json"), new At("decks.json", ""));
            foreach (var prop in decks.Properties())
            {
                switch (prop.Name)
                {
                    case "STARTER_DECKS": d.STARTER_DECKS = ReadDecks(prop.Value, new At("decks.json", prop.Name), d.CARDS); break;   // js-ok: ReadDecks는 카드 id를 찾기만 한다(ContainsKey) — 돌지 않는다
                    case "HARD_DECKS": d.HARD_DECKS = ReadDecks(prop.Value, new At("decks.json", prop.Name), d.CARDS); break;   // js-ok: 위와 같음
                    default: throw new At("decks.json", "").Unknown(prop.Name);
                }
            }
            if (d.STARTER_DECKS == null) throw new DataException("decks.json: missing key 'STARTER_DECKS'");
            if (d.HARD_DECKS == null) throw new DataException("decks.json: missing key 'HARD_DECKS'");

            // meta.json은 있으면 읽는다(readFile이 null을 주거나 파일이 없다고 던지면 없음). 있는데 어긋나면 다른 파일처럼 DataException
            string meta = null;
            try { meta = readFile("meta.json"); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            if (meta != null) d.Meta = Etherion.Core.Meta.MetaTables.Read(meta, d.CARDS);   // js-ok: 카드 수 · id 확인만(차례에 기대는 규칙 아님)
            return d;
        }

        // 깃발 → [[카드 id, 장수], …] (JS 열쇠 차례)
        static OrderedMap<string, OrderedMap<string, int>> ReadDecks(JToken t, At at, OrderedMap<string, CardDef> cards)
        {
            return R.Map(t, at, (tok, a) =>
            {
                var arr = R.Arr(tok, a);
                var deck = new OrderedMap<string, int>();
                for (int i = 0; i < arr.Count; i++)
                {
                    var pa = a.Idx(i);
                    var pair = R.Arr(arr[i], pa);
                    if (pair.Count != 2) throw pa.Fail("'" + pa.Path + "' must be [id, count]");
                    var id = R.Str(pair[0], pa.Idx(0));
                    var n = R.Int(pair[1], pa.Idx(1));
                    if (!cards.ContainsKey(id)) throw pa.Fail("'" + pa.Path + "' unknown card '" + id + "'");
                    if (deck.ContainsKey(id)) throw pa.Fail("'" + pa.Path + "' duplicate card '" + id + "'");
                    deck[id] = n;
                }
                return deck;
            });
        }
    }
}
