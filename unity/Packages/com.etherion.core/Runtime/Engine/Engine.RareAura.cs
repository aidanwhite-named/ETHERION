using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 1904–1985 (기준 커밋 b7deed93): v3.69 레어 오라 — rareAuraSync · AURA_FL_KO · auraNote · auraFloatText.
    //   레어 유닛(gift.aura = 범위)이 양옆 N칸 안의 아군 유닛에게 깃발마다 정한 것(RARE_AURA[깃발].eff)을 준다. 인어 레어 gift.calm도 여기서 센다.
    //   t.au(Aura)는 정해진 열쇠만 가진 꼴이라 JS 객체의 열쇠 차례가 없다 — 셈 동안의 w는 OrderedMap으로 두고 끝에 Aura로 옮긴다.
    //   지난 t.au의 열쇠 차례는 w 뒤쪽에 붙는 열쇠의 차례만 바꾸고, 그런 열쇠는 auraNote의 d에 들지 않으므로(지난 값과 같다) 보이는 것은 같다.
    public static partial class Engine
    {
        // t.au의 수 · 참 열쇠(src · by 빼고)를 Aura 필드 차례로 — JS for…in keep의 자리(차례는 위 머리말대로 보이지 않는다)
        static OrderedMap<string, JsNumBool> AuraVals(Aura au)
        {
            var o = new OrderedMap<string, JsNumBool>();
            if (au == null) return o;
            if (au.a.HasValue) o["a"] = JsNumBool.FromNumber(au.a.Value);
            if (au.d.HasValue) o["d"] = JsNumBool.FromNumber(au.d.Value);
            if (au.amp.HasValue) o["amp"] = JsNumBool.FromNumber(au.amp.Value);
            if (au.calm.HasValue) o["calm"] = JsNumBool.FromNumber(au.calm.Value);
            if (au.magic.HasValue) o["magic"] = JsNumBool.FromNumber(au.magic.Value);
            if (au.thorns.HasValue) o["thorns"] = JsNumBool.FromNumber(au.thorns.Value);
            if (au.ward.HasValue) o["ward"] = JsNumBool.FromNumber(au.ward.Value);
            if (au.leech.HasValue) o["leech"] = JsNumBool.FromBool(au.leech.Value);
            return o;
        }

        // RARE_AURA[깃발].eff → 열쇠 차례대로(데이터의 열쇠만)
        static OrderedMap<string, JsNumBool> EffVals(RareAuraEff e)
        {
            var o = new OrderedMap<string, JsNumBool>();
            foreach (var k in e.KeyOrder)
            {
                switch (k)
                {
                    case "a": o[k] = JsNumBool.FromNumber(e.a); break;
                    case "d": o[k] = JsNumBool.FromNumber(e.d); break;
                    case "amp": o[k] = JsNumBool.FromNumber(e.amp); break;
                    case "thorns": o[k] = JsNumBool.FromNumber(e.thorns); break;
                    case "ward": o[k] = JsNumBool.FromNumber(e.ward); break;
                    case "magic": o[k] = JsNumBool.FromNumber(e.magic); break;
                    case "leech": o[k] = JsNumBool.FromBool(e.leech); break;
                    default: throw new InvalidOperationException("RARE_AURA eff key " + k);
                }
            }
            return o;
        }

        // by[].e — RARE_AURA eff의 사본(또는 { calm: 1 })
        static AuraEff EffCopy(OrderedMap<string, JsNumBool> e)
        {
            var r = new AuraEff();
            foreach (var kv in e)
            {
                int v = kv.Value.IsBool ? 0 : JsV.Int(kv.Value.Number, "aura eff " + kv.Key);
                switch (kv.Key)
                {
                    case "a": r.a = v; break; case "d": r.d = v; break; case "amp": r.amp = v; break; case "calm": r.calm = v; break;
                    case "magic": r.magic = v; break; case "thorns": r.thorns = v; break; case "ward": r.ward = v; break;
                    case "leech": r.leech = kv.Value.Bool; break;
                    default: throw new InvalidOperationException("aura eff key " + kv.Key);
                }
            }
            return r;
        }

        // w(수 · 참 열쇠 + src · by) → t.au
        static Aura AuraOf(OrderedMap<string, JsNumBool> w, List<string> src, List<AuraBy> by)
        {
            var r = new Aura { src = src, by = by };
            foreach (var kv in w)
            {
                if (kv.Key == "leech") { r.leech = kv.Value.IsBool ? kv.Value.Bool : throw new InvalidOperationException("t.au.leech is not a boolean"); continue; }
                int v = JsV.Int(kv.Value.ToNumber(), "t.au." + kv.Key);
                switch (kv.Key)
                {
                    case "a": r.a = v; break; case "d": r.d = v; break; case "amp": r.amp = v; break; case "calm": r.calm = v; break;
                    case "magic": r.magic = v; break; case "thorns": r.thorns = v; break; case "ward": r.ward = v; break;
                    default: throw new InvalidOperationException("t.au key " + kv.Key);
                }
            }
            return r;
        }

        static double NumOr0(OrderedMap<string, JsNumBool> m, string k) { JsNumBool v; return m.TryGetValue(k, out v) ? JsV.NumOr0(JsV.Box(v)) : 0; }

        // ---------- 1904–1985 ----------

        // 1911–1955 rareAuraSync(X, live): 레어 오라를 다시 센다. live: 준비 단계(game.js prepAura) — 지금 칸 그대로(남기지 않음).
        //   전투(엔진)는 늘 live 없이 부른다
        public static void RareAuraSync(CombatCtx X, bool live = false)
        {
            if (X == null || X.P == null || X.D.KW.RARE_AURA == null) return;
            var D = X.D; var RA = D.KW.RARE_AURA;
            foreach (var p in X.P)
            {
                // 빠른 길: 오라 유닛도, 지난번에 받은 몫(t.au)도 없으면 셀 것이 없다
                bool need = false;
                foreach (var it in p.field)
                    if (it != null && it.t != null && IsUnit(D, it) && ((it.t.au.HasValue && it.t.au.Value != null) || (C(D, it).gift != null && (C(D, it).gift.aura > 0 || C(D, it).gift.calm > 0)))) { need = true; break; }
                if (!need) continue;
                var us = p.field.FindAll(it => IsUnit(D, it) && it.t != null && it.t.alive);
                var want = new List<OrderedMap<string, JsNumBool>>(); var srcs = new List<List<string>>(); var bys = new List<List<AuraBy>>();
                foreach (var _ in us) { want.Add(new OrderedMap<string, JsNumBool>()); srcs.Add(new List<string>()); bys.Add(new List<AuraBy>()); }
                bool? critOn = null;
                for (int i = 0; i < us.Count; i++)
                {
                    var r = us[i]; var g = C(D, r).gift;
                    int gcalm = g != null ? g.calm : 0;
                    if (gcalm > 0)
                        for (int j = 0; j < us.Count; j++)
                        {
                            var v = us[j]; if (v == r || Math.Abs(i - j) > gcalm) continue;
                            want[j]["calm"] = JsNumBool.FromNumber(NumOr0(want[j], "calm") + 1); srcs[j].Add("calm");
                            bys[j].Add(new AuraBy { u = r.uid, g = "calm", n = C(D, r).name, e = new AuraEff { calm = 1 } });
                        }
                    int n = g != null ? g.aura : 0; if (!(n > 0)) continue;
                    RareAuraDef A; var grp = C(D, r).group;
                    if (grp == null || !RA.TryGetValue(grp, out A) || A == null) continue;
                    if (A.need == "crit")
                    {
                        if (critOn == null) critOn = us.Exists(v => { var b = AbilOf(D, v); return b.crit || b.shred; });
                        if (critOn != true) continue;
                    }
                    var eff = EffVals(A.eff);
                    for (int j = 0; j < us.Count; j++)
                    {
                        var v = us[j]; if (v == r || Math.Abs(i - j) > n) continue;
                        var w = want[j];
                        foreach (var e in eff)
                        {
                            if (e.Value.IsBool && e.Value.Bool) w[e.Key] = JsNumBool.FromBool(true);
                            else w[e.Key] = JsNumBool.FromNumber(NumOr0(w, e.Key) + e.Value.ToNumber());   // (w[k] || 0) + e
                        }
                        srcs[j].Add(grp); bys[j].Add(new AuraBy { u = r.uid, g = grp, n = C(D, r).name, e = EffCopy(eff) });
                    }
                }
                // 한 번 받은 오라는 그 턴이 끝날 때까지 남는다(더 커지면 커진 만큼) — live(준비 단계)면 지금 칸 그대로
                for (int j = 0; j < us.Count; j++)
                {
                    var u = us[j];
                    var oldAu = u.t.au.HasValue ? u.t.au.Value : null;
                    var old = AuraVals(oldAu); var w = want[j]; var pm = PinModesOf(D, u);
                    var keep = live ? new OrderedMap<string, JsNumBool>() : old; var keepAu = live ? null : oldAu;
                    var tv = new OrderedMap<string, int>();
                    foreach (var kv in keep) if (kv.Value.Truthy && !w.ContainsKey(kv.Key)) w[kv.Key] = kv.Value;
                    foreach (var key in new List<string>(KeysOf(w)))
                    {
                        JsNumBool kv;
                        if (key != "a" && key != "d" && !w[key].IsBool && keep.TryGetValue(key, out kv) && !kv.IsBool) w[key] = JsNumBool.FromNumber(Math.Max(w[key].Number, kv.Number));
                    }
                    foreach (var key in new[] { "a", "d" })
                    {
                        string m = pm.Get(key);
                        double nv = m == "L" || m == "D" ? 0 : Math.Max(NumOr0(w, key), NumOr0(keep, key)), dv = nv - NumOr0(old, key);
                        if (dv != 0) { int di = JsV.Int(dv, "rareAuraSync " + key); SetSt(u.t, key, St(u.t, key) + di); tv[key] = di; }
                        if (nv != 0) w[key] = JsNumBool.FromNumber(nv); else w.Remove(key);
                    }
                    foreach (var key in new[] { "ward", "thorns" })
                    {
                        double dv = NumOr0(w, key) - NumOr0(old, key);
                        if (dv != 0) { int b = St(u.t, key); SetSt(u.t, key, Math.Max(0, b + JsV.Int(dv, "rareAuraSync " + key))); if (St(u.t, key) != b) tv[key] = St(u.t, key) - b; }
                    }
                    var src = keepAu != null && keepAu.src != null ? new List<string>(keepAu.src) : new List<string>();
                    foreach (var g in srcs[j]) if (!src.Contains(g)) src.Add(g);
                    var by = keepAu != null && keepAu.by != null ? new List<AuraBy>(keepAu.by) : new List<AuraBy>();
                    foreach (var b in bys[j]) if (!by.Exists(x => x.u == b.u && x.g == b.g)) by.Add(b);
                    if (w.Count > 0) u.t.au = AuraOf(w, src.Count > 0 ? src : null, by.Count > 0 ? by : null);
                    else u.t.au = JsNullable<Aura>.Null;
                    if (!live && X.rec != null) AuraNote(X, u, oldAu, old, w, tv, bys[j]);
                }
            }
        }

        static IEnumerable<string> KeysOf(OrderedMap<string, JsNumBool> m) { foreach (var kv in m) yield return kv.Key; }

        // 1959 AURA_FL_KO
        public static readonly IReadOnlyDictionary<string, string> AURA_FL_KO = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "ward", "가호" }, { "thorns", "가시" }, { "snipe", "사격" }, { "amp", "증폭" }, { "magic", "방어무시" }, { "leech", "흡혈" }, { "calm", "바다의 보호" },
        };

        // 1960–1976 auraNote(X, u, old, w, tv, by): 전투 중 새로 켜지거나 커진 오라를 연출로 남긴다(X.auraFx — 판 상태는 건드리지 않는다).
        //   oldAu: 바뀌기 전 t.au(prev로 남긴다) · old: 그 수 · 참 열쇠
        static void AuraNote(CombatCtx X, CardInst u, Aura oldAu, OrderedMap<string, JsNumBool> old, OrderedMap<string, JsNumBool> w, OrderedMap<string, int> tv, List<AuraBy> by)
        {
            var D = X.D;
            var d = new OrderedMap<string, JsNumBool>();
            foreach (var kv in w)
            {
                JsNumBool ov; bool has = old.TryGetValue(kv.Key, out ov);
                if (!kv.Value.IsBool) { double dv = kv.Value.Number - (has && !ov.IsBool ? ov.Number : 0); if (dv > 0) d[kv.Key] = JsNumBool.FromNumber(dv); }
                else if (kv.Value.Bool && !(has && ov.Truthy)) d[kv.Key] = JsNumBool.FromBool(true);
            }
            if (d.Count == 0 && tv.Count == 0) return;
            var bl = new List<AuraNoteBy>();
            foreach (var b in by)
            {
                RareAuraDef A;
                bl.Add(new AuraNoteBy { u = b.u, nm = b.g == "calm" ? "바다의 보호" : (b.g != null && D.KW.RARE_AURA.TryGetValue(b.g, out A) && A != null ? A.n : "오라") });
            }
            X.auraFx = X.auraFx ?? new List<AuraNote>();
            var n = X.auraFx.Find(z => z.uid == u.uid);
            if (n == null)
            {
                var tv2 = new OrderedMap<string, int>(); foreach (var kv in tv) tv2[kv.Key] = kv.Value;
                X.auraFx.Add(new AuraNote { uid = u.uid, name = C(D, u).name, d = d, tv = tv2, prev = oldAu != null ? oldAu.Clone() : null, by = bl });
                return;
            }
            foreach (var kv in d)
            {
                JsNumBool nd; bool has = n.d.TryGetValue(kv.Key, out nd);
                n.d[kv.Key] = kv.Value.IsBool && kv.Value.Bool ? JsNumBool.FromBool(true) : JsNumBool.FromNumber((has && !nd.IsBool ? nd.Number : 0) + kv.Value.Number);
            }
            foreach (var kv in tv) { int nt; n.tv.TryGetValue(kv.Key, out nt); n.tv[kv.Key] = nt + kv.Value; }
            foreach (var b in bl) if (!n.by.Exists(x => x.u == b.u)) n.by.Add(b);
        }

        // 1978–1984 auraFloatText(d): "오라 ⚔+2" · "오라 ⛨+1" · "오라 · 흡혈" · "오라 · 가시 +1"
        public static string AuraFloatText(OrderedMap<string, JsNumBool> d)
        {
            var st = new List<string>();
            foreach (var k in new[] { "a", "d" }) { JsNumBool v; if (d.TryGetValue(k, out v) && !v.IsBool) st.Add((k == "a" ? "⚔" : "⛨") + "+" + JsV.Str(v.Number)); }
            if (st.Count > 0) return "오라 " + string.Join(" ", st);
            string key = null; foreach (var kv in d) if (AURA_FL_KO.ContainsKey(kv.Key)) { key = kv.Key; break; }   // ko-display 오라 떠오르는 글자 만들기 — 열쇠는 영어 데이터 열쇠고 한글은 값(AURA_FL_KO)
            if (key == null) return "오라";
            var dv = d[key];
            return "오라 · " + AURA_FL_KO[key] + (dv.IsBool && dv.Bool || key == "magic" ? "" : " +" + JsV.Str(JsV.Box(dv)));
        }
    }
}
