using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Etherion.Client
{
    // 3단계 Task 9: 떠오르는 글(엔진 floats [대상, 글, cls]) 읽기 — 웹 normFloats GJ:633 · harmStages GJ:610 그대로(순수).
    public struct FloatItem
    {
        public string target, text, cls;
        public int? row;     // 해로운 효과 차례 · 나뉜 줄(앞에서 0, 1, 2)
        public FloatItem(string target, string text, string cls, int? row) { this.target = target; this.text = text; this.cls = cls ?? ""; this.row = row; }
        public override string ToString() { return target + "|" + text + "|" + cls + "|" + (row.HasValue ? row.Value.ToString() : "-"); }
    }

    public enum FloatKind { Damage, Heal, Buff, Debuff, CoinUp, CoinDown, Plate, Plain }

    public static class FloatText
    {
        static readonly Regex BuffDebuff = new Regex(@"\b(buff|debuff)\b"), Skip = new Regex(@"\b(aim|cpop|aura|lightmote|plasma)\b");
        static readonly Regex HeartPm = new Regex(@"♥[+−-]\d"), StatEach = new Regex(@"^[⚔⛨♥][+−-]\d+$"), Heart = new Regex(@"^♥([+−-])(\d+)$");

        // "♥−N"(debuff) → "−N" dmg, "♥+N"(buff) → heal, "⚔+2 ♥+1"처럼 묶인 글은 스탯마다 나눔(둘째부터 다음 줄)
        public static List<FloatItem> Norm(IEnumerable<FloatItem> floats)
        {
            var o = new List<FloatItem>();
            foreach (var f in floats ?? Enumerable.Empty<FloatItem>())
            {
                string cls = f.cls ?? "", t = (f.text ?? "").Trim();
                if (!BuffDebuff.IsMatch(cls) || Skip.IsMatch(cls) || !HeartPm.IsMatch(t)) { o.Add(f); continue; }
                var parts = Regex.Split(t, @"\s+");
                if (!parts.All(x => StatEach.IsMatch(x))) { o.Add(f); continue; }
                for (int i = 0; i < parts.Length; i++)
                {
                    var x = parts[i]; var m = Heart.Match(x); int? row = parts.Length > 1 ? i : f.row;
                    if (!m.Success) o.Add(new FloatItem(f.target, x, cls, row));
                    else if (m.Groups[1].Value == "+") o.Add(new FloatItem(f.target, x, Regex.Replace(cls, @"\bbuff\b", "heal"), row));
                    else o.Add(new FloatItem(f.target, "−" + m.Groups[2].Value, Regex.Replace(cls, @"\bdebuff\b", "dmg"), row));
                }
            }
            return o;
        }

        public const int HarmGap = 280;   // ms(× 1/속도)

        static int HarmStage(string text, string cls)
        {
            var t = (text ?? "").Trim();
            if (t.StartsWith("⚔", System.StringComparison.Ordinal) || t.StartsWith("공격", System.StringComparison.Ordinal)) return 0;
            if (t.StartsWith("⛨", System.StringComparison.Ordinal) || t.StartsWith("방어", System.StringComparison.Ordinal) || t.StartsWith("관통", System.StringComparison.Ordinal)) return 1;
            if (t.StartsWith("♥", System.StringComparison.Ordinal) || Regex.IsMatch(cls ?? "", @"\bdmg\b")) return 2;
            return -1;
        }

        // 마법 한 수의 해로운 글을 공격 → 방어 → 체력 차례로(대상마다 있는 차례 안의 순번). 이로운 글은 제 줄 그대로
        public static List<FloatItem> HarmStages(IEnumerable<FloatItem> floats)
        {
            var o = new List<(FloatItem f, bool pass)>();
            var seen = new Dictionary<string, SortedSet<int>>();
            foreach (var f in floats)
            {
                var cls = f.cls ?? "";
                if (!Regex.IsMatch(cls, @"\b(debuff|dmg)\b") || Regex.IsMatch(cls, @"\b(aim|cpop)\b")) { o.Add((f, true)); continue; }
                var parts = Regex.Split((f.text ?? "").Trim(), @"\s+");
                bool split = parts.Length > 1 && parts.All(x => Regex.IsMatch(x, "^[⚔⛨♥]"));
                foreach (var x in split ? parts : new[] { f.text })
                {
                    int st = HarmStage(x, cls);
                    o.Add((new FloatItem(f.target, x, cls, st < 0 ? (int?)null : st), false));
                    if (st >= 0) { SortedSet<int> s; if (!seen.TryGetValue(f.target, out s)) seen[f.target] = s = new SortedSet<int>(); s.Add(st); }
                }
            }
            return o.Select(z =>
            {
                if (z.pass || !z.f.row.HasValue) return z.f;
                var ranks = seen[z.f.target].ToList();
                return new FloatItem(z.f.target, z.f.text, z.f.cls, ranks.IndexOf(z.f.row.Value));
            }).ToList();
        }

        // 그리는 모양(설계 6.4): 체력 감소 = 붉은 큰 숫자, 회복 = 초록, 공 · 방 상승 = 금, 한국어 글 = 명판, cpop = 코인 증감
        public static FloatKind KindOf(FloatItem f)
        {
            var c = f.cls ?? ""; var t = (f.text ?? "").Trim();
            if (Regex.IsMatch(c, @"\bcpop\b")) return t.Contains("−") || t.Contains("-") ? FloatKind.CoinDown : FloatKind.CoinUp;
            if (Regex.IsMatch(c, @"\bdmg\b")) return FloatKind.Damage;
            if (Regex.IsMatch(c, @"\bheal\b")) return FloatKind.Heal;
            if (Regex.IsMatch(t, "[가-힣]")) return FloatKind.Plate;
            if (Regex.IsMatch(c, @"\bdebuff\b")) return FloatKind.Debuff;
            if (Regex.IsMatch(c, @"\bbuff\b")) return FloatKind.Buff;
            return FloatKind.Plain;
        }

        // 피해량(큰 숫자 크기용): 글 끝의 수
        public static int Amount(string text)
        {
            var m = Regex.Match(text ?? "", @"(\d+)\s*$");
            return m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }
    }
}
