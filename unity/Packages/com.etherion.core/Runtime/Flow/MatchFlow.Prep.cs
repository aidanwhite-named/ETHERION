using System;
using System.Collections.Generic;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Flow
{
    // game.js 24 · 92–278 · 983–988 · 1116–1121 (기준 커밋 b7deed93): 에테르 · 준비 단계의 행동 · 준비 완료 · REPLAY_ACTS 감싸개(vlog).
    //   - 행동(act*)은 둘 수 없으면 false이고 판은 그대로다(toast · log · FX · 소리는 옮기지 않는다).
    //   - 계략 마법(280–380)은 MatchFlow.HandOps.cs, 기록 다시 두기(replayMull · replayPrep · replayCoins)는 MatchFlow.Replay.cs.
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
            int loss = Math.Max(1, k);
            p.life -= loss;
            if (m.mlog != null) Log(m, p.name + ": " + k + "장 보충 · 생명 −" + loss, "sys");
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
            if (m.mlog != null)
            {   // 168 · 170 (slot = 놓인 칸)
                int at = p.field.IndexOf(it);
                if (c.type == "unit") Log(m, p.name + ": " + c.name + " 소환 (" + (at + 1) + "번 전장)" + (c.co != null && c.co.Count > 0 ? " · 코인 " + CoinList(m, c.co) + " (맞붙을 때 던짐 · 방어할 때는 전투마다 한 번)" : ""));
                else Log(m, p.name + ": 마법 카드를 " + (at + 1) + "번 전장에 뒷면으로 놓음");
            }
            PrepAura(m);
            return true;
        }

        // cards.js 192 coinList(co): "공+1×2 방−1" 꼴
        static string CoinList(Match m, List<CoinDef> co)
        {
            var parts = new List<string>(co.Count);
            foreach (var x in co) parts.Add(m.D.T.STAT_KO[x.stat].Substring(0, 1) + CardFns.SgnNum(x.v) + (x.n > 1 ? "×" + x.n : ""));
            return string.Join(" ", parts);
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
            if (m.mlog != null) Log(m, p.name + ": " + Engine.C(m.D, host).name + "에게 「" + c.name + "」 장착");
            // 189 c.item.evName — 아이템이 아닌 카드를 장착하면 JS는 여기서 TypeError(판은 이미 바뀜)
            if (c.item == null) throw new InvalidOperationException("game.js:189 actEquip: card " + c.id + " has no item (JS TypeError)");
            // 장착할 때 한 번 생명을 얻는 아이템: evKind "life"(내보낼 때 evName /^생명 \+/로 가른 것), evN = 그 글의 숫자를 이어 붙인 값(설계 6.2)
            if (c.item.evKind == "life")
            {
                int b = p.life;
                p.life = Math.Min(m.D.RULES.lifeCap, p.life + c.item.evN);
                if (p.life > b && m.mlog != null) Log(m, "[" + c.item.evName + "] " + p.name + " 생명 +" + (p.life - b), "good");
            }
            return true;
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
            if (m.mlog != null) Log(m, p.name + ": 「" + Engine.C(m.D, it).name + "」 결정화 (결정 " + p.crystals.Count + ") — 카드는 소각장으로");
            return true;
        }

        // 210–217 actBurnHand(p, uid) — REPLAY_ACTS.actBurnHand
        static bool ActBurnHandRaw(Match m, Player p, int uid)
        {
            if (PrepIdx(m) != p.idx) return false;
            int i = p.hand.FindIndex(x => x.uid == uid); if (i < 0) return false;
            var it = p.hand[i]; p.hand.RemoveAt(i); p.burn.Add(it.id); p.committed = true;
            if (m.leave != null) m.leave[it.uid] = "burn" + p.idx;
            if (m.mlog != null) Log(m, p.name + ": 핸드 「" + Engine.C(m.D, it).name + "」 소각");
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
            if (m.mlog != null) Log(m, p.name + ": 셔플 — 핸드 " + n + "장을 덱에 섞고 " + p.hand.Count + "장 다시 뽑음 · 생명 −1", "sys");
            return true;
        }

        // 244–251 burnFieldAt(p, slot, why): 넘어온 유닛 · 빼앗은 아이템은 원래 주인의 소각장
        public static bool BurnFieldAt(Match m, Player p, int slot) { return BurnFieldAt(m, p, slot, null); }

        public static bool BurnFieldAt(Match m, Player p, int slot, string why)
        {
            var it = slot >= 0 && slot < p.field.Count ? p.field[slot] : null; if (it == null) return false;
            p.field[slot] = null;
            if (!Engine.C(m.D, it).tok) (it.from.HasValue && Pl(m, it.from.Value) != null ? Pl(m, it.from.Value) : p).burn.Add(it.id);
            if (it.item.HasValue)
            {
                var im = it.item.Value;
                (im.from != null && Pl(m, im.from.Value) != null ? Pl(m, im.from.Value) : p).burn.Add(im.id);
            }
            if (m.mlog != null) Log(m, p.name + ": 전장의 「" + (Engine.IsUnit(m.D, it) ? Engine.C(m.D, it).name : "마법 카드") + "」 소각" + (!string.IsNullOrEmpty(why) ? " — " + why : ""));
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
            if (m.actTap != null) m.actTap(p, "settleUpkeep", null, null);   // 정산 전 전장 순서를 받는 곳(서버 봇 생각 — brain.js settleUpkeep 감싸개)
            while (Ether(m, p) < 0)
            {
                int best = -1, up = 0;
                for (int s = 0; s < p.field.Count; s++)
                {
                    var it = p.field[s];
                    if (Engine.IsUnit(m.D, it) && it.summoned < m.turn && Engine.UUpkeepOf(m.D, it) > up) { up = Engine.UUpkeepOf(m.D, it); best = s; }
                }
                if (best < 0) break;
                BurnFieldAt(m, p, best, m.mlog != null ? "유지비 " + up + "를 낼 에테르가 없음" : null);
            }
        }

        // 983–988 loop의 준비 완료: 사람 쪽은 vrec({ t: "ready" }) → settleUpkeep → 다음 단계(공격 준비 → 방어 준비 → 전투).
        //   그 플레이어의 준비 단계가 아니면 아무것도 하지 않는다. 화면(사람이 누름) · Headless가 같이 쓴다.
        public static void Ready(Match m, Player p)
        {
            if (m.phase == "over" || PrepIdx(m) != p.idx) return;
            if (p.isAI != true) Vrec(m, new VlogEntry { t = "ready", p = p.idx });
            SettleUpkeep(m, p);
            if (m.phase == "atkPrep") { if (m.mlog != null) Log(m, p.name + " 공격 준비 완료", "sys"); m.phase = "defPrep"; }   // 987–988 기록을 먼저
            else { if (m.mlog != null) Log(m, p.name + " 방어 준비 완료", "sys"); m.phase = "combat"; }
        }

        // 1116–1121 REPLAY_ACTS 감싸개: 둔 수가 되면 vlog에 { t: "act", fn, a } — JS는 0번 쪽만, C#은 사람 쪽 모두 p를 붙여(QUIRKS 의도한 차이)
        static bool ActLog(Match m, Player p, bool r, string fn, params object[] a) { return ActLogAt(m, p, r, null, fn, a); }
        //   host: 장착 · 전장 소각의 대상 칸에 있던 카드 uid(행동 전) — 둔 수를 받는 곳(Match.actTap — 서버 봇 생각)에 넘긴다
        static bool ActLogAt(Match m, Player p, bool r, int? host, string fn, params object[] a)
        {
            if (r && p != null && VlogOf(m, p)) m.vlog.Add(new VlogEntry { t = "act", p = p.idx, fn = fn, a = new List<object>(a) });
            if (r && p != null && m.actTap != null) m.actTap(p, fn, a, host);
            return r;
        }
        static int? HostAt(Match m, Player p, int slot) { return m.actTap != null && slot >= 0 && slot < p.field.Count && p.field[slot] != null ? p.field[slot].uid : (int?)null; }

        public static bool ActPlace(Match m, Player p, int uid, int? slot) { return ActLog(m, p, ActPlaceRaw(m, p, uid, slot), "actPlace", uid, slot); }
        public static bool ActEquip(Match m, Player p, int uid, int slot) { var h = HostAt(m, p, slot); return ActLogAt(m, p, ActEquipRaw(m, p, uid, slot), h, "actEquip", uid, slot); }
        public static bool ActCrystal(Match m, Player p, int uid) { return ActLog(m, p, ActCrystalRaw(m, p, uid), "actCrystal", uid); }
        public static bool ActBurnHand(Match m, Player p, int uid) { return ActLog(m, p, ActBurnHandRaw(m, p, uid), "actBurnHand", uid); }
        public static bool ActBurnField(Match m, Player p, int slot) { var h = HostAt(m, p, slot); return ActLogAt(m, p, ActBurnFieldRaw(m, p, slot), h, "actBurnField", slot); }
        public static bool ActMove(Match m, Player p, int from, int to) { return ActLog(m, p, ActMoveRaw(m, p, from, to), "actMove", from, to); }
        public static bool ActShuffle(Match m, Player p) { return ActLog(m, p, ActShuffleRaw(m, p), "actShuffle"); }
    }
}
