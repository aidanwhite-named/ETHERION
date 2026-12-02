using System;
using System.Collections.Generic;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Flow
{
    // game.js 24 · 92–380 · 983–988 · 1116–1134 (기준 커밋 b7deed93): 에테르 · 준비 단계의 행동 · 계략 마법(HAND_OPS의 run) · 준비 완료 ·
    // REPLAY_ACTS 감싸개(vlog) · replayPrep.
    //   - 행동(act*)은 둘 수 없으면 false이고 판은 그대로다(toast · log · FX · 소리는 옮기지 않는다).
    //   - HAND_OPS의 ai 값 · handSpellValue는 컴퓨터 판단이라 Task 14에서 옮긴다. run이 돌려주는 글(기록 · 알림)은 만들지 않는다.
    public static partial class MatchFlow
    {
        // 24 opp(p)
        public static Player Opp(Match m, Player p) { return m.players[1 - p.idx]; }

        // 92 upkeepOf(p): 지난 턴까지 나온 전장 유닛의 유지비 합
        public static int UpkeepOf(Match m, Player p)
        {
            int s = 0;
            foreach (var it in p.field) if (Engine.IsUnit(m.D, it) && it.summoned < m.turn) s += Engine.UUpkeepOf(m.D, it);
            return s;
        }

        // 93 etherTotal(p)
        public static int EtherTotal(Match m, Player p) { return m.D.RULES.essence + p.crystals.Count + (p.bonusNow ?? 0); }

        // 97–100 upkeepDue(p): 턴 시작에 센 유지비(upkeepNow) 가운데 사라진 유닛 몫은 낼 수 있는 만큼만
        public static int UpkeepDue(Match m, Player p)
        {
            int live = UpkeepOf(m, p), gone = Math.Max(0, (p.upkeepNow ?? 0) - live);
            return live + Math.Min(gone, Math.Max(0, EtherTotal(m, p) - P0(p.reloadNow) - P0(p.spent) - live));
        }

        // mkPlayer가 늘 넣는 수(reloadNow · spent · made · crysBank) — 판의 플레이어에서는 비지 않는다
        static int P0(int? v) { return v ?? 0; }

        // 101 ether(p): 이번 턴에 쓸 수 있는 에테르
        public static int Ether(Match m, Player p) { return EtherTotal(m, p) - P0(p.reloadNow) - UpkeepDue(m, p) - P0(p.spent); }

        // 105 role(p)
        public static string Role(Match m, Player p) { return p.idx == m.attacker ? "atk" : "def"; }

        // 106 prepIdx()
        public static int PrepIdx(Match m) { return m.phase == "atkPrep" ? m.attacker : m.phase == "defPrep" ? 1 - m.attacker : -1; }

        // 112 costOf(c): 레벨. 판 규칙 freeItem이면 아이템은 0
        public static int CostOf(Match m, CardDef c) { return c.type == "item" && m.rules != null && m.rules.freeItem == true ? 0 : CardFns.CardCost(c); }

        // 113 equipHosts(p, c): 아이템을 받을 수 있는 내 전장 유닛(칸 번호와 함께)
        public static List<(CardInst it, int s)> EquipHosts(Match m, Player p, CardDef c)
        {
            var r = new List<(CardInst, int)>();
            for (int s = 0; s < p.field.Count; s++)
            {
                var it = p.field[s];
                if (Engine.IsUnit(m.D, it) && !it.item.HasValue && CardFns.CanEquip(m.D, c, Engine.C(m.D, it))) r.Add((it, s));
            }
            return r;
        }

        // 114–129 canPlay(p, c): 낼 수 없으면 그 까닭(화면 알림 글), 낼 수 있으면 null
        public static string CanPlay(Match m, Player p, CardDef c)
        {
            if (PrepIdx(m) != p.idx) return "지금은 카드를 낼 수 없습니다.";
            var r = Role(m, p);
            if (c.type == "atk" && r != "atk") return "공격 마법은 내 공격 턴에만 쓸 수 있습니다.";
            if (c.type == "def" && r != "def") return "방어 마법은 내 방어 턴에만 쓸 수 있습니다.";
            if (m.rules != null && m.rules.noSpell == true && c.type != "unit" && c.type != "item") return "이 땅에서는 마법이 지워집니다. (판 규칙 · 오블리온)";
            int cost = CostOf(m, c), e = Ether(m, p);
            if (cost > e) return "에테르가 부족합니다. (필요 " + cost + ", 남은 에테르 " + Math.Max(0, e) + ")" + (CrysOpen(m, p) && p.hand.Count > 1 ? " 다른 카드 1장을 결정화하면 에테르 +1." : "");

            if (c.type == "item")
            {
                if (EquipHosts(m, p, c).Count == 0) return "장착할 유닛이 없습니다. (" + CardFns.ClassTagText(m.D, c).Replace("[", "").Replace("]", "") + " · 아이템이 없는 내 유닛)";
                return null;
            }
            if (c.cost != null && c.cost.life != 0 && p.life < c.cost.life) return "대가로 낼 생명이 부족합니다.";
            if (c.type == "hand") return null;   // 계략 마법: 칸 없이 바로 발동
            if (!p.field.Contains(null)) return "빈 전장이 없습니다.";
            if (c.cost != null && c.cost.life != 0 && p.life < c.cost.life) return "대가로 낼 생명이 부족합니다.";
            return null;
        }

        // 130–135 draw(p, n, free): 덱 맨 위(끝)부터 n장. free가 아니면 뽑은 장수만큼 생명 −
        public static int Draw(Match m, Player p, int n, bool free)
        {
            int k = 0;
            for (int i = 0; i < n; i++)
            {
                if (p.deck.Count == 0) break;
                var id = p.deck[p.deck.Count - 1]; p.deck.RemoveAt(p.deck.Count - 1);
                p.hand.Add(MkInst(m, id)); k++;
            }
            if (!free) p.life -= k;
            return k;
        }

        // 136–143 refill(p): 핸드를 handSize까지 채우고 생명 −max(1, 뽑은 장수)
        public static void Refill(Match m, Player p)
        {
            int size = m.rules != null && m.rules.handSize != null && m.rules.handSize != 0 ? m.rules.handSize.Value : m.D.RULES.handSize;
            int need = Math.Max(0, size - p.hand.Count);
            int k = Draw(m, p, need, true);
            p.life -= Math.Max(1, k);
        }

        // 146 prepAura(): 준비 단계에도 레어 오라를 지금 칸 그대로 센다(rareAuraSync({ P: G.players }, true))
        public static void PrepAura(Match m)
        {
            if (m == null || m.players == null) return;
            Engine.RareAuraSync(new CombatCtx { D = m.D, P = m.players, CRULES = Crules(m) }, true);
        }

        // 147–174 actPlace(p, uid, slot) — REPLAY_ACTS.actPlace(기록하지 않는 본디 함수). queueCurse(167)는 화면 연출
        static bool ActPlaceRaw(Match m, Player p, int uid, int? slot)
        {
            int i = p.hand.FindIndex(x => x.uid == uid); if (i < 0) return false;
            var it = p.hand[i]; var c = Engine.C(m.D, it);
            if (c.type == "item") return false;
            if (CanPlay(m, p, c) != null) return false;
            if (c.type == "hand") { bool r = CastHand(m, p, i); PrepAura(m); return r; }
            // 전장은 늘 왼쪽부터 빈틈없이 찬다: 새 카드는 맨 왼쪽 빈 칸에. slot이 그보다 앞이면 그 자리에 끼워 넣는다
            Engine.PackField(m.D, p);
            int free = p.field.IndexOf(null);
            if (free < 0) return false;
            p.hand.RemoveAt(i);
            p.spent = P0(p.spent) + CostOf(m, c);
            p.committed = true;   // 전장에 카드를 올렸으면 이번 턴 셔플은 막힌다
            it.summoned = m.turn;
            p.field[free] = it;
            if (slot != null && slot >= 0 && slot < free) p.field = MoveField(p.field, free, slot.Value);
            if (c.type == "unit") { it.item = JsNullable<ItemInst>.Null; Engine.ResetTurn(m.D, it, false, Crules(m)); }
            PrepAura(m);
            return true;
        }

        // 175–191 actEquip(p, uid, slot) — REPLAY_ACTS.actEquip. 아이템 장착: 유닛의 턴 값을 다시 세되 받은 피해는 그대로
        static bool ActEquipRaw(Match m, Player p, int uid, int slot)
        {
            int i = p.hand.FindIndex(x => x.uid == uid); if (i < 0) return false;
            var card = p.hand[i]; var c = Engine.C(m.D, card);
            if (CanPlay(m, p, c) != null) return false;
            var host = slot >= 0 && slot < p.field.Count ? p.field[slot] : null;   // p.field[slot] — 칸 밖이면 undefined
            if (!Engine.IsUnit(m.D, host) || host.item.HasValue || !CardFns.CanEquip(m.D, c, Engine.C(m.D, host))) return false;
            p.hand.RemoveAt(i); p.spent = P0(p.spent) + CostOf(m, c); p.committed = true;
            if (m.leave != null) m.leave[card.uid] = "uid:" + host.uid;
            host.item = JsNullable<ItemInst>.Of(new ItemInst { id = c.id, equipped = m.turn });
            int dmg = host.t != null ? host.t.dmg : 0;
            Engine.ResetTurn(m.D, host, p.idx == m.attacker, Crules(m)); host.t.dmg = dmg; PrepAura(m);
            // 189 c.item.evName — 아이템이 아닌 카드를 장착하면 JS는 여기서 TypeError(판은 이미 바뀜)
            if (c.item == null) throw new InvalidOperationException("game.js:189 actEquip: card " + c.id + " has no item (JS TypeError)");
            var ev = c.item.evName;
            if (!string.IsNullOrEmpty(ev) && ev.StartsWith("생명 +", StringComparison.Ordinal))
            {
                p.life = Math.Min(m.D.RULES.lifeCap, p.life + LifeDigits(ev));
            }
            return true;
        }

        // 189 parseInt(evName.replace(/\D/g, "")) || 0 — \D는 0–9가 아닌 글자
        static int LifeDigits(string s)
        {
            var digits = new System.Text.StringBuilder();
            foreach (var ch in s) if (ch >= '0' && ch <= '9') digits.Append(ch);
            if (digits.Length == 0) return 0;
            return JsV.Int(JsV.StrToNum(digits.ToString()), "game.js:189 evName life");
        }

        // 193 crysLeft(p): 이번에 더 결정화할 수 있는 장수
        public static int CrysLeft(Player p) { return p.crysBank ?? 0; }

        // 195 crysOpen(p): 지금 결정화할 수 있나
        public static bool CrysOpen(Match m, Player p) { return PrepIdx(m) == p.idx && CrysLeft(p) > 0 && p.crystals.Count < m.D.RULES.maxCrystals && p.hand.Count > 0; }

        // 196–209 actCrystal(p, uid) — REPLAY_ACTS.actCrystal. 결정은 남고 카드는 소각장으로
        static bool ActCrystalRaw(Match m, Player p, int uid)
        {
            if (PrepIdx(m) != p.idx) return false;
            if (CrysLeft(p) <= 0) return false;
            if (p.crystals.Count >= m.D.RULES.maxCrystals) return false;
            int i = p.hand.FindIndex(x => x.uid == uid); if (i < 0) return false;
            var it = p.hand[i]; p.hand.RemoveAt(i);
            p.crystals.Add(it.id); p.burn.Add(it.id); p.made = P0(p.made) + 1; p.crysBank = CrysLeft(p) - 1;
            if (m.leave != null) m.leave[it.uid] = "crys" + p.idx;
            return true;
        }

        // 210–217 actBurnHand(p, uid) — REPLAY_ACTS.actBurnHand
        static bool ActBurnHandRaw(Match m, Player p, int uid)
        {
            if (PrepIdx(m) != p.idx) return false;
            int i = p.hand.FindIndex(x => x.uid == uid); if (i < 0) return false;
            var it = p.hand[i]; p.hand.RemoveAt(i); p.burn.Add(it.id); p.committed = true;
            if (m.leave != null) m.leave[it.uid] = "burn" + p.idx;
            return true;
        }

        // 220–226 shuffleBlock(p): 셔플할 수 없는 까닭(없으면 null)
        public static string ShuffleBlock(Player p)
        {
            if (p.shuffled == true) return "셔플은 한 턴에 한 번만 할 수 있습니다.";
            if (p.committed == true) return "이번 턴에 카드를 전장에 올리거나 소각해서 셔플할 수 없습니다.";
            if (p.hand.Count == 0) return "핸드가 없습니다.";
            if (p.life <= 0) return "생명이 0이면 셔플할 수 없습니다.";
            return null;
        }

        // 227–243 actShuffle(p) — REPLAY_ACTS.actShuffle. 핸드를 덱에 넣고 섞어 같은 장수를 다시 뽑는다(생명 −1)
        static bool ActShuffleRaw(Match m, Player p)
        {
            if (PrepIdx(m) != p.idx) return false;
            if (p.shuffled == true) return false;
            if (p.committed == true) return false;
            if (p.hand.Count == 0) return false;
            if (p.life <= 0) return false;
            int n = p.hand.Count;
            foreach (var it in p.hand) { p.deck.Add(it.id); if (m.leave != null) m.leave[it.uid] = "deck" + p.idx; }
            p.hand = new List<CardInst>();
            ShuffleG(m, p.deck);
            Draw(m, p, n, true);
            p.life -= 1; p.shuffled = true;
            return true;
        }

        // 244–251 burnFieldAt(p, slot, why): 넘어온 유닛 · 빼앗은 아이템은 원래 주인의 소각장
        public static bool BurnFieldAt(Match m, Player p, int slot)
        {
            var it = slot >= 0 && slot < p.field.Count ? p.field[slot] : null; if (it == null) return false;
            p.field[slot] = null;
            if (!Engine.C(m.D, it).tok) (it.from.HasValue && Pl(m, it.from.Value) != null ? Pl(m, it.from.Value) : p).burn.Add(it.id);
            if (it.item.HasValue)
            {
                var im = it.item.Value;
                (im.from != null && Pl(m, im.from.Value) != null ? Pl(m, im.from.Value) : p).burn.Add(im.id);
            }
            Engine.PackField(m.D, p);   // 빈 칸은 남기지 않고 왼쪽으로 당긴다
            PrepAura(m);
            return true;
        }

        // G.players[i] — 없으면 undefined(null)
        static Player Pl(Match m, int i) { return i >= 0 && i < m.players.Length ? m.players[i] : null; }

        // 252 actBurnField(p, slot) — REPLAY_ACTS.actBurnField
        static bool ActBurnFieldRaw(Match m, Player p, int slot)
        {
            if (PrepIdx(m) != p.idx) return false;
            bool ok = BurnFieldAt(m, p, slot);
            if (ok) p.committed = true;
            return ok;
        }

        // 256–262 moveField(field, from, to): 카드가 있는 칸이면 끼워 넣고(사이가 밀림), 빈 칸이면 맨 뒤 카드 다음으로. 늘 왼쪽부터 채운 새 배열.
        //   JS 배열의 칸 밖 대입: to ≥ 길이면 f[to]에 들어가 맨 뒤로 모이고, to < 0이면 배열 원소가 아닌 속성이 되어 카드가 사라진다(QUIRKS).
        public static List<CardInst> MoveField(List<CardInst> field, int from, int to)
        {
            var f = new List<CardInst>(field);
            var at = to >= 0 && to < f.Count ? f[to] : null;
            if (at == null)
            {
                var it = f[from];
                bool past = to >= f.Count;
                if (!past && to >= 0) f[to] = it;
                f[from] = null;
                if (past) f.Add(it);   // f[to] = it — 길이 밖이면 배열이 늘고 사이 구멍은 filter가 건너뛴다
            }
            else { var it = f[from]; f.RemoveAt(from); f.Insert(to, it); }
            var xs = f.FindAll(x => x != null);
            while (xs.Count < field.Count) xs.Add(null);
            return xs;
        }

        // 263–268 actMove(p, from, to) — REPLAY_ACTS.actMove
        static bool ActMoveRaw(Match m, Player p, int from, int to)
        {
            if (PrepIdx(m) != p.idx || from == to || from < 0 || from >= p.field.Count || p.field[from] == null) return false;
            p.field = MoveField(p.field, from, to);
            PrepAura(m);
            return true;
        }

        // 270–278 settleUpkeep(p): 준비를 마칠 때 유지비를 낼 수 없으면 유지비가 큰 유닛부터 소각
        public static void SettleUpkeep(Match m, Player p)
        {
            while (Ether(m, p) < 0)
            {
                int best = -1, up = 0;
                for (int s = 0; s < p.field.Count; s++)
                {
                    var it = p.field[s];
                    if (Engine.IsUnit(m.D, it) && it.summoned < m.turn && Engine.UUpkeepOf(m.D, it) > up) { up = Engine.UUpkeepOf(m.D, it); best = s; }
                }
                if (best < 0) break;
                BurnFieldAt(m, p, best);
            }
        }

        // 283 lvOf(it)
        static int LvOf(Match m, CardInst it) { return Engine.C(m.D, it).lv; }

        // 284 handUnits(p)
        static List<CardInst> HandUnits(Match m, Player p) { return p.hand.FindAll(it => Engine.C(m.D, it).type == "unit"); }

        // 286–294 modCard(it, ch, src): 카드에 남는 스탯 변화(it.mod). 새겨진 표시(고정 · 버팀 · 눌림)가 막는 몫은 빼고, 바뀐 몫은 modBy에
        static void ModCard(Match m, CardInst it, OrderedMap<string, int> ch, string src)
        {
            var c = Engine.C(m.D, it);
            var got = new OrderedMap<string, int>();
            if (it.mod == null) it.mod = new OrderedMap<string, int>();
            var pm = CardFns.PinModesOf(c);
            foreach (var kv in ch)
            {
                var k = kv.Key; var mo = pm.Get(k);
                if (mo == "L" || (mo == "U" && kv.Value < 0) || (mo == "D" && kv.Value > 0)) continue;
                int had;
                it.mod[k] = (it.mod.TryGetValue(k, out had) ? had : 0) + kv.Value;
                got[k] = kv.Value;
            }
            if (got.Count > 0)
            {
                if (it.modBy == null) it.modBy = new List<ModBy>();
                it.modBy.Add(new ModBy { src = src ?? "", ch = got });
            }
        }

        // 296 backSlot(p): 마지막 카드 바로 다음 칸. 마지막 칸까지 차 있으면 가장 뒤의 빈 칸, 빈 칸이 없으면 −1
        static int BackSlot(Player p)
        {
            int s = -1;
            for (int i = 0; i < p.field.Count; i++) if (p.field[i] != null) s = i;
            s += 1;
            if (s >= p.field.Count) s = p.field.LastIndexOf(null);
            return s;
        }

        // 297–365 HAND_OPS[op.op].run(p, o, op, sp) — 있으면 true(돌려주는 글은 기록 · 알림이라 만들지 않는다)
        static bool HandOpRun(Match m, Player p, Player o, OpDef op, CardInst sp)
        {
            switch (op.op)
            {
                case "swapLowHigh":   // 299–308 내 핸드에서 가장 낮은 레벨 ↔ 상대 핸드에서 가장 높은 레벨
                    {
                        if (p.hand.Count == 0 || o.hand.Count == 0) return true;
                        int i = 0; for (int j = 0; j < p.hand.Count; j++) if (LvOf(m, p.hand[j]) < LvOf(m, p.hand[i])) i = j;
                        int k = 0; for (int j = 0; j < o.hand.Count; j++) if (LvOf(m, o.hand[j]) > LvOf(m, o.hand[k])) k = j;
                        var a = p.hand[i]; var b = o.hand[k]; p.hand[i] = b; o.hand[k] = a;
                        return true;
                    }
                case "swapLeft":   // 310–313 내 핸드 맨 왼쪽 ↔ 상대 핸드 맨 왼쪽
                    {
                        if (p.hand.Count == 0 || o.hand.Count == 0) return true;
                        var a = p.hand[0]; var b = o.hand[0]; p.hand[0] = b; o.hand[0] = a;
                        return true;
                    }
                case "draw":   // 315 카드 n장 뽑기(생명 소모 없음)
                    Draw(m, p, op.n != 0 ? op.n : 1, true);
                    return true;
                case "leftToBottom":   // 317 내 핸드 맨 왼쪽 카드 → 덱 맨 아래
                    {
                        if (p.hand.Count == 0) return true;
                        var it = p.hand[0]; p.hand.RemoveAt(0); p.deck.Insert(0, it.id);
                        return true;
                    }
                case "mirrorTwin":   // 319–332 상대 핸드에 이름이 같은 카드 2장 → 1장을 가져와 내 전장 맨 뒤에. 없으면 1장 뽑기
                    {
                        var it = MirrorPair(m, o);
                        if (it == null) { Draw(m, p, 1, true); return true; }
                        o.hand.RemoveAt(o.hand.IndexOf(it));
                        var c = Engine.C(m.D, it); int s = BackSlot(p);
                        if (c.type == "item" || c.type == "hand" || s < 0) { p.hand.Add(it); return true; }
                        it.summoned = m.turn; p.field[s] = it;
                        if (c.type == "unit") { it.item = JsNullable<ItemInst>.Null; Engine.ResetTurn(m.D, it, false, Crules(m)); }
                        return true;
                    }
                case "handMod":   // 334–348 상대 핸드 유닛의 스탯을 이 판 내내 바꾼다 { which: first|all, a, d, h }
                    {
                        var L = HandUnits(m, o); if (op.which != "all" && L.Count > 1) L = L.GetRange(0, 1);
                        if (L.Count == 0) return true;
                        var ch = new OrderedMap<string, int>();
                        if (op.a != 0) ch["a"] = op.a;
                        if (op.d != 0) ch["d"] = op.d;
                        if (op.h != 0) ch["h"] = op.h;
                        foreach (var it in L)
                        {
                            ModCard(m, it, ch, sp != null ? Engine.C(m.D, sp).name : "");
                            if (Engine.PrintedStats(m.D, it).h <= 0) { o.hand.RemoveAt(o.hand.IndexOf(it)); o.burn.Add(it.id); }
                        }
                        return true;
                    }
                case "handCurse":   // 350–359 상대 핸드 유닛에 [저주] { which: first|all, k, kind: fear|plague, n } — 전장에 오르면 resetTurn이 옮긴다
                    {
                        var all = HandUnits(m, o); var L = op.which == "all" ? all : all.GetRange(0, Math.Min(all.Count, op.k != 0 ? op.k : 1));
                        if (L.Count == 0) return true;
                        if (Engine.A1CurseOf(op.kind) == null) throw new InvalidOperationException("game.js:354 handCurse: unknown kind " + op.kind);
                        foreach (var it in L)
                        {
                            if (it.hc == null) it.hc = new OrderedMap<string, int>();
                            int had;
                            it.hc[op.kind] = (it.hc.TryGetValue(op.kind, out had) ? had : 0) + op.n;
                        }
                        return true;
                    }
                case "handBurn":   // 361–364 상대 핸드 무작위 n장 소각(판 난수)
                    {
                        int n = op.n != 0 ? op.n : 1;
                        for (int i = 0; i < n && o.hand.Count > 0; i++)
                        {
                            int j = JsMath.FloorInt(m.GRand() * o.hand.Count);
                            var it = o.hand[j]; o.hand.RemoveAt(j); o.burn.Add(it.id);
                        }
                        return true;
                    }
            }
            return false;
        }

        // 320 mirrorTwin.pair(o): 이름이 둘 이상인 상대 핸드 카드 가운데 레벨이 가장 높은 것(같으면 앞의 것)
        static CardInst MirrorPair(Match m, Player o)
        {
            var cnt = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var it in o.hand) { var nm = Engine.C(m.D, it).name; int had; cnt[nm] = (cnt.TryGetValue(nm, out had) ? had : 0) + 1; }
            var L = o.hand.FindAll(it => cnt[Engine.C(m.D, it).name] >= 2);
            JsSort.Stable(L, (a, b) => LvOf(m, b) - LvOf(m, a));
            return L.Count > 0 ? L[0] : null;
        }

        // 366–379 castHand(p, i): 계략 마법 — 내는 즉시 발동하고 소각장으로
        static bool CastHand(Match m, Player p, int i)
        {
            var it = p.hand[i]; var c = Engine.C(m.D, it); var o = Opp(m, p);
            p.hand.RemoveAt(i);
            p.spent = P0(p.spent) + CostOf(m, c); p.committed = true;
            if (c.cost != null && c.cost.life != 0) p.life -= c.cost.life;
            if (c.cost != null && c.cost.ether != 0) p.reload += c.cost.ether;
            if (c.ops == null) throw new InvalidOperationException("game.js:372 castHand: card " + c.id + " has no ops (JS TypeError)");
            foreach (var op in c.ops) HandOpRun(m, p, o, op, it);
            p.burn.Add(it.id);
            if (m.leave != null) m.leave[it.uid] = "burn" + p.idx;
            return true;
        }

        // 983–988 loop의 준비 완료: 사람 쪽은 vrec({ t: "ready" }) → settleUpkeep → 다음 단계(공격 준비 → 방어 준비 → 전투).
        //   그 플레이어의 준비 단계가 아니면 아무것도 하지 않는다. 화면(사람이 누름) · Headless가 같이 쓴다.
        public static void Ready(Match m, Player p)
        {
            if (m.phase == "over" || PrepIdx(m) != p.idx) return;
            if (p.isAI != true) Vrec(m, new VlogEntry { t = "ready", p = p.idx });
            SettleUpkeep(m, p);
            if (m.phase == "atkPrep") m.phase = "defPrep";
            else m.phase = "combat";
        }

        // 1116–1121 REPLAY_ACTS 감싸개: 둔 수가 되면 vlog에 { t: "act", fn, a } — JS는 0번 쪽만, C#은 사람 쪽 모두 p를 붙여(QUIRKS 의도한 차이)
        static bool ActLog(Match m, Player p, bool r, string fn, params object[] a)
        {
            if (r && m.vlog != null && p != null && (p.isAI != true || m.cfg.vlogAI == true))
                m.vlog.Add(new VlogEntry { t = "act", p = p.idx, fn = fn, a = new List<object>(a) });
            return r;
        }

        public static bool ActPlace(Match m, Player p, int uid, int? slot) { return ActLog(m, p, ActPlaceRaw(m, p, uid, slot), "actPlace", uid, slot); }
        public static bool ActEquip(Match m, Player p, int uid, int slot) { return ActLog(m, p, ActEquipRaw(m, p, uid, slot), "actEquip", uid, slot); }
        public static bool ActCrystal(Match m, Player p, int uid) { return ActLog(m, p, ActCrystalRaw(m, p, uid), "actCrystal", uid); }
        public static bool ActBurnHand(Match m, Player p, int uid) { return ActLog(m, p, ActBurnHandRaw(m, p, uid), "actBurnHand", uid); }
        public static bool ActBurnField(Match m, Player p, int slot) { return ActLog(m, p, ActBurnFieldRaw(m, p, slot), "actBurnField", slot); }
        public static bool ActMove(Match m, Player p, int from, int to) { return ActLog(m, p, ActMoveRaw(m, p, from, to), "actMove", from, to); }
        public static bool ActShuffle(Match m, Player p) { return ActLog(m, p, ActShuffleRaw(m, p), "actShuffle"); }

        // 1126–1134 replayPrep(p): 기록한 수를 준비 완료까지 그대로(REPLAY_ACTS — 다시 기록하지 않는다). 기록이 끝나면 false.
        //   C#은 { fn: "order" }(핸드 순서)도 둔다 — JS game.js는 모르는 fn이라 건너뛰고 server/matchwork.js가 둔다(QUIRKS 의도한 차이).
        public static bool ReplayPrep(Match m, Player p)
        {
            var L = m.cfg.replay;
            while (L != null && L.Count > 0)
            {
                var e = L[0]; L.RemoveAt(0);
                if (e == null) continue;
                if (e.t == "ready") return true;
                if (e.t != "act" || e.a == null) continue;
                if (e.fn == "order") { var hand = e.a.Count > 0 ? IntList(e.a[0]) : null; if (hand != null) ReorderRaw(m, p, hand); continue; }
                ReplayAct(m, p, e.fn, e.a);
            }
            return false;
        }

        // REPLAY_ACTS[fn](p, ...a.slice(0, 3)) — 정수가 아닌 값은 둘 수 없는 수로 본다(C#의 행동은 정수 · null만 받는다)
        static bool ReplayAct(Match m, Player p, string fn, List<object> a)
        {
            int?[] x = new int?[3]; bool[] ok = new bool[3];
            for (int i = 0; i < 3; i++) ok[i] = ArgOf(a, i, out x[i]);
            switch (fn)
            {
                case "actPlace": return ok[0] && ok[1] && x[0] != null && ActPlaceRaw(m, p, x[0].Value, x[1]);
                case "actEquip": return ok[0] && ok[1] && x[0] != null && x[1] != null && ActEquipRaw(m, p, x[0].Value, x[1].Value);
                case "actCrystal": return ok[0] && x[0] != null && ActCrystalRaw(m, p, x[0].Value);
                case "actBurnHand": return ok[0] && x[0] != null && ActBurnHandRaw(m, p, x[0].Value);
                case "actBurnField": return ok[0] && x[0] != null && ActBurnFieldRaw(m, p, x[0].Value);
                case "actMove": return ok[0] && ok[1] && x[0] != null && x[1] != null && ActMoveRaw(m, p, x[0].Value, x[1].Value);
                case "actShuffle": return ActShuffleRaw(m, p);
            }
            return false;   // REPLAY_ACTS에 없는 fn
        }

        // a[i]: 없으면 · null이면 null(참), 정수면 그 값(참), 그 밖은 거짓
        static bool ArgOf(List<object> a, int i, out int? v)
        {
            v = null;
            if (i >= a.Count || a[i] == null) return true;
            switch (a[i])
            {
                case int n: v = n; return true;
                case long l when l >= int.MinValue && l <= int.MaxValue: v = JsMath.ToInt32(l); return true;
                case double d when d == Math.Floor(d) && d >= int.MinValue && d <= int.MaxValue: v = JsMath.ToInt32(d); return true;
            }
            return false;
        }

        // 정수 목록(order의 a[0]) — 아니면 null
        static List<int> IntList(object o)
        {
            if (o is List<int> li) return new List<int>(li);
            if (!(o is System.Collections.IList xs)) return null;
            var r = new List<int>();
            foreach (var x in xs)
            {
                int? v;
                if (x == null || !ArgOf(new List<object> { x }, 0, out v) || v == null) return null;
                r.Add(v.Value);
            }
            return r;
        }
    }
}
