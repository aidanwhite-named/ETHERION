using System;
using System.Collections.Generic;
using Etherion.Core.Canonical;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.State
{
    // 플레이어(game.js mkPlayer 81-82의 열쇠 전부 + fields.json "player" · "combatPlayer" 열쇠).
    // 판의 플레이어와 전투 복제본(cloneForCombat · cloneSide · 시험 도구 side — 열쇠가 적다)이 같은 클래스다.
    // 그래서 두 꼴 모두에 늘 있는 열쇠(idx · life · reload · bonus)만 값형이고, 나머지는 null = 열쇠 없음.
    public sealed class Player : ICanon
    {
        public int idx, life, reload, bonus;
        public string name, group, faction;
        public bool? isAI, committed, shuffled;
        public JsNullable<string> ai;               // 컴퓨터면 "normal" · "hard", 아니면 null
        public List<string> deck;                   // 카드 id(맨 뒤가 맨 위)
        public List<CardInst> hand;
        public List<CardInst> field;                // 칸 RULES.slots개, 빈 칸은 null
        public List<string> burn, fell, crystals;   // 소각장 · 쓰러진 유닛 기록 · 결정(카드 id)
        public List<string> back, gain;             // 전투 복제본에만: 덱으로 · 핸드로 돌아갈 카드(engine.js 1454 · 1539)
        public int? made, crysBank, spent, reloadNow, bonusNow, upkeepNow, light;
        public JsNullable<PlayerRec> rec;           // 깃발 명판 전적(화면용) — 정답 묶음에서는 늘 null

        // 살아 있는 복제(MatchDriver.Snapshot): Clone과 같되 핸드 · 전장의 카드는 map이 준 것 — 판 안에서 같은 카드를 가리키던 곳이 복제본에서도 같은 카드를 가리킨다
        internal Player CloneMapped(Func<CardInst, CardInst> map)
        {
            var c = Clone();
            c.hand = hand == null ? null : hand.ConvertAll(x => x == null ? null : map(x));
            c.field = field == null ? null : field.ConvertAll(x => x == null ? null : map(x));
            return c;
        }

        public Player Clone()
        {
            var c = (Player)MemberwiseClone();
            c.deck = JsonCopy.Strs(deck);
            c.hand = JsonCopy.List(hand, x => x.Clone());
            c.field = JsonCopy.List(field, x => x.Clone());
            c.burn = JsonCopy.Strs(burn);
            c.fell = JsonCopy.Strs(fell);
            c.crystals = JsonCopy.Strs(crystals);
            c.back = JsonCopy.Strs(back);
            c.gain = JsonCopy.Strs(gain);
            c.rec = JsonCopy.Opt(rec, x => x.Clone());
            return c;
        }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            WriteProps(w);
            w.EndObject();
        }

        // 열쇠들만(객체 괄호 없이) — 서버가 보여 줄 판(Online.ServerPlayerView)이 deck · hand · field를 비운 복사본에 열쇠를 더해 같은 객체로 쓴다
        internal void WriteProps(CanonWriter w)
        {
            w.Prop("ai", ai); w.Prop("back", back); w.Prop("bonus", bonus); w.Prop("bonusNow", bonusNow); w.Prop("burn", burn);
            w.Prop("committed", committed); w.Prop("crysBank", crysBank); w.Prop("crystals", crystals); w.Prop("deck", deck); w.Prop("faction", faction);
            w.Prop("fell", fell); w.Prop("field", field); w.Prop("gain", gain); w.Prop("group", group); w.Prop("hand", hand);
            w.Prop("idx", idx); w.Prop("isAI", isAI); w.Prop("life", life); w.Prop("light", light); w.Prop("made", made);
            w.Prop("name", name); w.Prop("rec", rec); w.Prop("reload", reload); w.Prop("reloadNow", reloadNow); w.Prop("shuffled", shuffled);
            w.Prop("spent", spent); w.Prop("upkeepNow", upkeepNow);
        }

        internal static Player Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "idx", "life", "reload", "bonus"); var r = new Player();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "ai": r.ai = SR.Opt(v, x, R.Str); break;
                    case "back": r.back = R.StrList(v, x); break;
                    case "bonus": r.bonus = R.Int(v, x); break;
                    case "bonusNow": r.bonusNow = R.Int(v, x); break;
                    case "burn": r.burn = R.StrList(v, x); break;
                    case "committed": r.committed = R.Bool(v, x); break;
                    case "crysBank": r.crysBank = R.Int(v, x); break;
                    case "crystals": r.crystals = R.StrList(v, x); break;
                    case "deck": r.deck = R.StrList(v, x); break;
                    case "faction": r.faction = R.Str(v, x); break;
                    case "fell": r.fell = R.StrList(v, x); break;
                    case "field": r.field = R.List(v, x, (y, ya) => y.Type == JTokenType.Null ? null : CardInst.Read(y, ya)); break;
                    case "gain": r.gain = R.StrList(v, x); break;
                    case "group": r.group = R.Str(v, x); break;
                    case "hand": r.hand = R.List(v, x, CardInst.Read); break;
                    case "idx": r.idx = R.Int(v, x); break;
                    case "isAI": r.isAI = R.Bool(v, x); break;
                    case "life": r.life = R.Int(v, x); break;
                    case "light": r.light = R.Int(v, x); break;
                    case "made": r.made = R.Int(v, x); break;
                    case "name": r.name = R.Str(v, x); break;
                    case "rec": r.rec = SR.Opt(v, x, PlayerRec.Read); break;
                    case "reload": r.reload = R.Int(v, x); break;
                    case "reloadNow": r.reloadNow = R.Int(v, x); break;
                    case "shuffled": r.shuffled = R.Bool(v, x); break;
                    case "spent": r.spent = R.Int(v, x); break;
                    case "upkeepNow": r.upkeepNow = R.Int(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // 깃발 명판 전적 { w, l } (game.js recOf)
    public sealed class PlayerRec : ICanon
    {
        public int w, l;

        public PlayerRec Clone() { return (PlayerRec)MemberwiseClone(); }

        public void WriteCanon(CanonWriter cw) { cw.BeginObject(); cw.Prop("l", l); cw.Prop("w", w); cw.EndObject(); }

        internal static PlayerRec Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "w", "l"); var r = new PlayerRec();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "w": r.w = R.Int(v, x); break;
                    case "l": r.l = R.Int(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }
}
