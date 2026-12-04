using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Etherion.Data
{
    [Serializable]
    public class RulesConfig
    {
        public int deckSize = 50;
        public int maxCopies = 4;
        public int startLife = 50;
        public int lifeCap = 50;
        public int handSize = 6;
        public int slots = 5;
        public int essence = 0;
        public int maxCrystals = 13;
        public int crystalsPerTurn = 1;
        public float coinP = 0.5f;
    }

    [Serializable]
    public class FactionDef
    {
        public string id;
        public string camp;
        public string name;
        public string en;
        public string motto;
        public string color;
        public List<string> groups = new();

        public Color UnityColor => EtherionColors.Parse(color, Color.white);
    }

    [Serializable]
    public class GroupDef
    {
        public string id;
        public string name;
        public string @short;
        public string en;
        public string faction;
        public string role;
        public string el;
        public string glyph;
        public string color;
        public string ai;
        public string motto;
        public string blurb;

        public Color UnityColor => EtherionColors.Parse(color, Color.white);
    }

    [Serializable]
    public class ElementDef
    {
        public string name;
        public string icon;
        public string color;
        public Color UnityColor => EtherionColors.Parse(color, Color.white);
    }

    [Serializable]
    public class GradeDef
    {
        public string id;
        public float rank;
        public string name;
        public string en;
        public string color;
        public Color UnityColor => EtherionColors.Parse(color, Color.white);
    }

    [Serializable]
    public class CoinDef
    {
        public string st = "a"; // "a" | "d" | "h"
        public int n = 1;       // 개수
        public int v = 1;       // 앞면 값
    }

    [Serializable]
    public class CardDef
    {
        public string id;
        public string type; // unit | atk | def | any | hand | item
        public string name;
        public string group;
        public string faction;
        public string el;
        public string grade;
        public int lv = 1;
        public int up;
        public int a;
        public int d;
        public int h;
        public List<CoinDef> co = new();
        public string cl = "";
        public List<string> cls = new();
        public bool anyItem;
        public string kin = "";
        public bool special;
        public bool unique;
        public bool retired;
        public bool token;
        public bool inPool;
        public bool still;
        public string baseId = "";
        public int limit = 4;
        public int score = 6;
        public int shopPrice = 100;
        public int sellPrice = 60;
        public int combatValue = 100;
        public bool tradable = true;
        public JObject lockObj;
        [JsonProperty("lock")] public JToken rawLock { set => lockObj = value as JObject; }
        public JObject pin;
        public JObject gift;
        public JObject item;
        public JArray ops;
        public JObject hc;
        public JObject cost;
        public JObject gain;
        public bool comeback;
        public bool opening;
        public string text = "";
        public string flavor = "";
        public string art = "";
        public List<string> sfx = new();

        public bool IsUnit => type == "unit";
        public bool IsItem => type == "item";
        public bool IsSpell => type == "atk" || type == "def" || type == "any" || type == "hand";
        public bool IsFieldSpell => type == "atk" || type == "def" || type == "any";
    }

    [Serializable]
    public class LevelConfig
    {
        public int max = 99;
        public List<int> table = new();

        public int LevelOf(long xp)
        {
            if (table == null || table.Count == 0) return 1;
            int lv = 1;
            for (int i = 1; i < table.Count; i++)
            {
                if (xp >= table[i]) lv = i;
                else break;
            }
            return Mathf.Clamp(lv, 1, max);
        }

        public (long cur, long need) ProgressOf(long xp)
        {
            int lv = LevelOf(xp);
            if (lv >= max || table == null || lv + 1 >= table.Count) return (0, 0);
            long baseXp = table[lv];
            long nextXp = table[lv + 1];
            return (Math.Max(0, xp - baseXp), Math.Max(1, nextXp - baseXp));
        }
    }

    [Serializable]
    public class KailanPlaceDef
    {
        public string id;
        public string type;
        public string factionColorKey;
        public float x;
        public float y;
        public float rot;
        public JArray labelOffset;
        public string name;
        public string kind;
        public string desc;
        public List<List<string>> facts = new();
        public string group;
        public string faction;
        public List<string> keywords = new();
        public string element;
    }

    [Serializable]
    public class ChronicleChapterDef
    {
        public string id;
        public string num;
        public string en;
        public string title;
        public string richText;
        public string richTextEighth;
    }

    [Serializable]
    public class ChronicleSealedDef
    {
        public string id;
        public string num;
        public string en;
        public string tease;
    }

    [Serializable]
    public class QuestItemDef
    {
        public string id;
        public int weight = 1;
        public int goal = 1;
        public int gold = 100;
        public bool needsFlag;
        public bool disabled;
        public string sampleText;
    }

    [Serializable]
    public class AchievementDef
    {
        public string id;
        public string cat;
        public int tier;
        public string name;
        public string text;
        public int goal;
        public int gold;
        public string title;
    }

    public static class EtherionColors
    {
        private static readonly Dictionary<string, Color> Cache = new();

        public static Color Parse(string hex, Color fallback)
        {
            if (string.IsNullOrEmpty(hex)) return fallback;
            if (Cache.TryGetValue(hex, out var c)) return c;
            if (ColorUtility.TryParseHtmlString(hex, out c))
            {
                Cache[hex] = c;
                return c;
            }
            return fallback;
        }

        // STYLE_GUIDE.md 기본 테마 팔레트 (밤하늘과 금빛 룬)
        public static readonly Color NightBg = Parse("#07080e", new Color(0.027f, 0.031f, 0.055f));
        public static readonly Color PanelBg = Parse("#0e111d", new Color(0.055f, 0.067f, 0.114f));
        public static readonly Color Gold = Parse("#d9b46a", new Color(0.85f, 0.71f, 0.42f));
        public static readonly Color GoldHi = Parse("#f6e2a8", new Color(0.96f, 0.89f, 0.66f));
        public static readonly Color Ether = Parse("#7ee0ff", new Color(0.49f, 0.88f, 1.0f));
        public static readonly Color Crimson = Parse("#ff4d73", new Color(1.0f, 0.30f, 0.45f));
        public static readonly Color UpgradeCyan = Parse("#3fe0c0", new Color(0.25f, 0.88f, 0.75f));
        public static readonly Color BadRed = Parse("#ff6b6b", new Color(1.0f, 0.42f, 0.42f));
        public static readonly Color HealGreen = Parse("#6fe89b", new Color(0.44f, 0.91f, 0.61f));
        public static readonly Color TextCream = Parse("#f4efe4", new Color(0.96f, 0.94f, 0.89f));
        public static readonly Color TextMuted = Parse("#9b968b", new Color(0.61f, 0.59f, 0.55f));
    }

    public static class EtherionDB
    {
        public static bool IsLoaded { get; private set; }
        public static RulesConfig Rules { get; private set; } = new();
        public static Dictionary<string, FactionDef> Factions { get; private set; } = new();
        public static Dictionary<string, GroupDef> Groups { get; private set; } = new();
        public static List<string> GroupIds { get; private set; } = new();
        public static Dictionary<string, ElementDef> Elements { get; private set; } = new();
        public static Dictionary<string, GradeDef> Grades { get; private set; } = new();
        public static Dictionary<string, int> DeckGradePoints { get; private set; } = new();
        public static Dictionary<string, string> ItemKeywords { get; private set; } = new();
        public static Dictionary<string, CardDef> Cards { get; private set; } = new();
        public static List<CardDef> AllCards { get; private set; } = new();
        public static List<CardDef> PoolCards { get; private set; } = new();
        public static Dictionary<string, Dictionary<string, int>> StarterDecks { get; private set; } = new();
        public static Dictionary<string, Dictionary<string, int>> HardDecks { get; private set; } = new();
        public static JObject RareAura { get; private set; } = new();
        public static HashSet<string> ElfBowUnits { get; private set; } = new();
        public static JArray Dragons { get; private set; } = new();
        public static JObject EconRaw { get; private set; } = new();
        public static JObject PilgrimConfig { get; private set; } = new();
        public static JObject PilgrimText { get; private set; } = new();
        public static LevelConfig Level { get; private set; } = new();
        public static List<KailanPlaceDef> KailanPlaces { get; private set; } = new();
        public static List<ChronicleChapterDef> ChronicleChapters { get; private set; } = new();
        public static List<ChronicleSealedDef> ChronicleSealed { get; private set; } = new();
        public static JObject QuestConfig { get; private set; } = new();
        public static List<QuestItemDef> DailyQuests { get; private set; } = new();
        public static List<QuestItemDef> WeeklyQuests { get; private set; } = new();
        public static List<AchievementDef> Achievements { get; private set; } = new();
        public static Dictionary<string, string> Titles { get; private set; } = new();
        public static Dictionary<string, List<string>> BgmTracks { get; private set; } = new();
        public static HashSet<string> SfxKeys { get; private set; } = new();

        public static string DataDir => Path.Combine(Application.streamingAssetsPath, "Data");

        public static void EnsureLoaded()
        {
            if (IsLoaded) return;
            LoadAll();
        }

        public static void LoadAll()
        {
            string rulesJson = ReadDataFile("rules.json");
            var rRoot = JObject.Parse(rulesJson);
            Rules = rRoot["rules"]?.ToObject<RulesConfig>() ?? new RulesConfig();
            Factions = rRoot["factions"]?.ToObject<Dictionary<string, FactionDef>>() ?? new();
            Groups = rRoot["groups"]?.ToObject<Dictionary<string, GroupDef>>() ?? new();
            GroupIds = rRoot["groupIds"]?.ToObject<List<string>>() ?? Groups.Keys.ToList();
            Elements = rRoot["elements"]?.ToObject<Dictionary<string, ElementDef>>() ?? new();
            Grades = rRoot["grades"]?.ToObject<Dictionary<string, GradeDef>>() ?? new();
            DeckGradePoints = rRoot["deckGradePt"]?.ToObject<Dictionary<string, int>>() ?? new();
            ItemKeywords = rRoot["itemKeywords"]?.ToObject<Dictionary<string, string>>() ?? new();
            EconRaw = rRoot["econ"] as JObject ?? new JObject();
            PilgrimConfig = rRoot["pilgrim"] as JObject ?? new JObject();
            RareAura = rRoot["rareAura"] as JObject ?? new JObject();
            var bowObj = rRoot["elfBowUnits"] as JObject;
            ElfBowUnits = bowObj != null ? new HashSet<string>(bowObj.Properties().Select(p => p.Name)) : new HashSet<string>();
            Level = rRoot["level"]?.ToObject<LevelConfig>() ?? new LevelConfig();

            string cardsJson = ReadDataFile("cards.json");
            var cRoot = JObject.Parse(cardsJson);
            AllCards = cRoot["cards"]?.ToObject<List<CardDef>>() ?? new();
            Cards.Clear();
            PoolCards.Clear();
            foreach (var c in AllCards)
            {
                Cards[c.id] = c;
                if (c.inPool) PoolCards.Add(c);
            }

            string decksJson = ReadDataFile("decks.json");
            var dRoot = JObject.Parse(decksJson);
            StarterDecks = dRoot["starterDecks"]?.ToObject<Dictionary<string, Dictionary<string, int>>>() ?? new();
            HardDecks = dRoot["hardDecks"]?.ToObject<Dictionary<string, Dictionary<string, int>>>() ?? new();
            Dragons = dRoot["dragons"] as JArray ?? new JArray();

            string questsJson = ReadDataFile("quests.json");
            var qRoot = JObject.Parse(questsJson);
            QuestConfig = qRoot["config"] as JObject ?? new JObject();
            DailyQuests = qRoot["daily"]?.ToObject<List<QuestItemDef>>() ?? new();
            WeeklyQuests = qRoot["weekly"]?.ToObject<List<QuestItemDef>>() ?? new();
            Achievements = qRoot["achievements"]?.ToObject<List<AchievementDef>>() ?? new();
            Titles = qRoot["titles"]?.ToObject<Dictionary<string, string>>() ?? new();

            string worldJson = ReadDataFile("world.json");
            var wRoot = JObject.Parse(worldJson);
            PilgrimText = wRoot["pilgrimText"] as JObject ?? new JObject();
            KailanPlaces = wRoot["kailan"]?["places"]?.ToObject<List<KailanPlaceDef>>() ?? new();
            ChronicleChapters = wRoot["chronicle"]?["chapters"]?.ToObject<List<ChronicleChapterDef>>() ?? new();
            ChronicleSealed = wRoot["chronicle"]?["sealed"]?.ToObject<List<ChronicleSealedDef>>() ?? new();

            string audioJson = ReadDataFile("audio_manifest.json");
            var aRoot = JObject.Parse(audioJson);
            BgmTracks = aRoot["bgm"]?.ToObject<Dictionary<string, List<string>>>() ?? new();
            var sfxArr = aRoot["sfxKeys"]?.ToObject<List<string>>() ?? new();
            SfxKeys = new HashSet<string>(sfxArr);

            IsLoaded = true;
            Debug.Log($"[EtherionDB] 데이터 로드 완료 — 전체 카드 {AllCards.Count}장 (수집 풀 {PoolCards.Count}장), 단체 {Groups.Count}개, 지명 {KailanPlaces.Count}곳");
        }

        public static CardDef Get(string id) => !string.IsNullOrEmpty(id) && Cards.TryGetValue(id, out var c) ? c : null;

        public static List<CardDef> CardsOfGroup(string groupId, bool includeUpgrades = false)
        {
            return PoolCards
                .Where(c => c.group == groupId && (includeUpgrades || string.IsNullOrEmpty(c.baseId)))
                .OrderBy(c => c.lv)
                .ThenBy(c => c.type)
                .ThenBy(c => c.id)
                .ToList();
        }

        public static Color GradeColor(string gradeId)
        {
            return !string.IsNullOrEmpty(gradeId) && Grades.TryGetValue(gradeId, out var g)
                ? g.UnityColor
                : EtherionColors.TextCream;
        }

        public static Color GroupColor(string groupId)
        {
            return !string.IsNullOrEmpty(groupId) && Groups.TryGetValue(groupId, out var g)
                ? g.UnityColor
                : EtherionColors.Gold;
        }

        public static int CalcDeckScore(Dictionary<string, int> cards)
        {
            if (cards == null) return 0;
            int sum = 0;
            foreach (var kv in cards)
            {
                if (kv.Value <= 0) continue;
                var c = Get(kv.Key);
                if (c != null) sum += kv.Value * c.score;
            }
            return sum;
        }

        public static string ReadDataFile(string fileName)
        {
            string full = Path.Combine(DataDir, fileName);
            if (!File.Exists(full))
                throw new FileNotFoundException($"ETHERION 데이터 파일을 찾을 수 없습니다: {full}");
            return File.ReadAllText(full);
        }
    }
}
