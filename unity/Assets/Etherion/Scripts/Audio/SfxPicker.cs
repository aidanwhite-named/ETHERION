using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Etherion.Client
{
    // 3단계 Task 11: 효과음 고르기(순수) — 웹 FEEL.SND_ALIAS(FJ:51) · FLOAT_SFX/floatSfx(GJ:1557-1579) · bannerSfx(GJ:1502) · chainRate(FJ:138).
    public static class SfxPicker
    {
        // 예전 이름 → 새 열쇠(null = 소리 없음: 같은 순간 다른 소리가 이미 남)
        public static readonly Dictionary<string, string> Alias = new Dictionary<string, string>
        {
            { "confirm", "confirm_ready" }, { "hitBig", "life_hit" }, { "suck", null },
            { "move", null }, { "pach_stop", null }, { "crystal", null }, { "banner_foe", null }, { "banner_combat", null }, { "sortie", null },
            { "imp_hit", null }, { "imp_life", null }, { "imp_kill", null }, { "imp_land", null }, { "imp_spell", null },
            { "imp_crit", "crit" }, { "imp_block", "block" }, { "imp_whoosh", "swing" },
            { "sp_buff", "buff" }, { "sp_debuff", "debuff" }, { "sp_shield", "shield" }, { "sp_heal", "heal" }, { "sp_block", "block" },
            { "sp_boom", null }, { "sp_zap", null }, { "sp_clang", null }, { "sp_rock", null }, { "sp_quake", null }, { "sp_thorn", null },
            { "sp_thunk", null }, { "sp_slash", null }, { "sp_smite", null }, { "sp_gust", null }, { "sp_splash", null },
        };

        public static string Resolve(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            string k; return Alias.TryGetValue(name, out k) ? k : name;
        }

        static Regex R(string p) { return new Regex(p, RegexOptions.CultureInvariant); }

        // 떠오르는 효과 글자 → 효과음(차례대로 처음 맞는 것)
        public static readonly (Regex re, string key)[] FloatTable =
        {
            (R("^빗나감"), "miss"), (R("^가시 −"), "thorns"), (R("^수호"), "guard"), (R("^(관통|꿰뚫기 −)"), "pierce"), (R("^연쇄"), "chain"),
            (R("^무효$"), "negate"), (R("^빼앗김"), "steal"), (R("^강화 해제"), "cleanse"), (R(@"^(충전|플라즈마) \d"), "charge"), (R("^♥1 ⚔"), "rage"), (R("^(다시 )?자람"), "regrow"),
            (R("^출혈 −"), "bleed"), (R(@"^출혈 \d"), "debuff"), (R("^제물 증표"), "mark"), (R("^흡혈"), "heal"), (R("^강탈 ·"), "ether_gain"),
            (R(@"^공포 \d"), "fear"), (R("^역병"), "plague"),
            (R("^화상 −"), "burn_burst"), (R("^불씨 −"), "burn_burst"), (R(@"^화상 \d"), "scorch"), (R("^불씨( 옮겨붙음)?$"), "scorch"), (R("^불길 · 재생 멈춤"), "burn"),
            (R("^재생"), "regen"), (R(@"^치유 \+"), "mend"), (R("^바다의 보호"), "sea_guard"), (R("^가호"), "ward"), (R("^정화"), "purify"), (R("^굳건"), "firm"), (R("^후퇴$"), "retreat"),
            (R(@"^마력 \d"), "charge"), (R("^오라"), "aura"),
            (R("^불꽃 사냥"), "huntfire"), (R("^되받기 −"), "riposte"), (R("^과부하"), "overload"), (R("^포식"), "devour"), (R("^뿌리 흡수"), "drain"), (R("^밀물"), "flow"), (R("^썰물"), "flow"), (R("^너울"), "retreat"), (R("^심판"), "judge"), (R("^경계의 화살 −"), "sentry"), (R("^표식"), "mark"),
        };

        static readonly Regex Life = R(@"^life\d$"), Heal = R(@"\bheal\b"), Shield = R("^보호막"), Block = R(@"\bblock\b"), Ignite = R(@"\bignite\b"), Farmor = R(@"\bfarmor\b"), Aim = R(@"\baim\b"), Judge = R("^심판");

        public static string ForFloat(string target, string text, string cls)
        {
            text = text ?? ""; cls = cls ?? "";
            if (Judge.IsMatch(text)) return "judge";
            if (Life.IsMatch(target ?? "") && Heal.IsMatch(cls)) return "life_heal";
            if (Shield.IsMatch(text) && Block.IsMatch(cls)) return "shield_break";
            if (Ignite.IsMatch(cls)) return "ignite";
            if (Farmor.IsMatch(cls)) return "flame_armor";
            if (Aim.IsMatch(cls)) return "snipe";
            foreach (var (re, key) in FloatTable) if (re.IsMatch(text)) return key;
            return null;
        }

        // 단계 띠 소리: 전투 · 상대 차례 · 공격 준비 · 방어 준비(앞 둘은 Alias가 끈다)
        public static string ForBanner(string phase, string kind)
        {
            return phase == "combat" ? "banner_combat" : kind == "foe" ? "banner_foe" : phase == "atkPrep" ? "banner_atk" : "banner_def";
        }

        // 마법이 잇달아 나갈 때 음 높이(n = 이 마법의 차례, 0 = 첫 마법)
        public static float ChainRate(int n) { return 1 + .03f * Math.Max(0, Math.Min(4, n)); }

        public static readonly Dictionary<string, float> Levels = new Dictionary<string, float> { { "off", 0 }, { "low", .45f }, { "mid", 1 } };
        public const float Master = .4f;

        // 실제 크기 = min(1.5, v) × 단계 × 전체
        public static float Volume(string level, float v)
        {
            float l; if (level == "user") l = SoundPrefs.SfxUser; else if (!Levels.TryGetValue(level ?? "mid", out l)) l = 1;
            return Math.Min(1.5f, Math.Max(0, v)) * l * Master;
        }
    }

    // 같은 열쇠가 45ms 안에 다시 오면 하나만(force면 거르지 않음)
    public sealed class SfxGate
    {
        public const double GapMs = 45;
        readonly Dictionary<string, double> last = new Dictionary<string, double>();
        public bool Allow(string key, double nowMs, bool force = false)
        {
            double t;
            if (!force && last.TryGetValue(key, out t) && nowMs - t < GapMs) return false;
            last[key] = nowMs;
            return true;
        }
    }

    // 배경음 고르기(순수) — bgm.js pick :93 · 끝나기 4초 전 교차 페이드 :110
    public static class BgmPicker
    {
        public const double CrossfadeAtSec = 4, CrossfadeMs = 4000, FadeMs = 1800;
        public static readonly Dictionary<string, float> Levels = new Dictionary<string, float> { { "off", 0 }, { "low", .22f }, { "mid", .5f } };
        public const float MaxV = .8f, Duck = .55f;

        public static string Pick(IReadOnlyList<string> all, List<string> recent, Func<double> rand)
        {
            if (all == null || all.Count == 0) return null;
            var pool = new List<string>(); foreach (var n in all) if (!recent.Contains(n)) pool.Add(n);
            var from = pool.Count > 0 ? pool : new List<string>(all);
            var pick = from[Math.Min(from.Count - 1, (int)Math.Floor(rand() * from.Count))];
            recent.Add(pick);
            while (recent.Count > Math.Min(3, all.Count - 1)) recent.RemoveAt(0);
            return pick;
        }

        public static bool ShouldAdvance(double durationSec, double timeSec) { return durationSec > 0 && durationSec - timeSec < CrossfadeAtSec; }
    }
}
