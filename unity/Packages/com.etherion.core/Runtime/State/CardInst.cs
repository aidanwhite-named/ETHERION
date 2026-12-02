using System.Collections.Generic;
using Etherion.Core.Canonical;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.State
{
    // 카드 인스턴스(game.js mkInst — 핸드 · 전장의 카드). mkInst는 { uid, id }만 만들고 나머지는 전장에 오르며 붙는다.
    // 필드 = tools/oracle/golden/fields.json "inst" 열쇠 전부 + phantom(engine.js 1058 거울 환영) · echo(944 마법이 바로 발동시키는 작은 마법 —
    // 전장에 오르지 않음) · conj(955 소환 영역에서 칸에 내려앉은 작은 마법 — 발동 뒤 바로 칸에서 빠짐). 이 셋은 정답 묶음에는 나오지 않는다.
    public sealed class CardInst : ICanon
    {
        public int uid;
        public string id;
        public JsNullable<ItemInst> item;           // 핸드: 열쇠 없음 · 전장 유닛: null 또는 장착한 아이템
        public int? summoned;                       // 전장에 오른 턴
        public UnitTurn t;
        public OrderedMap<string, int> mod;         // 카드에 남는 스탯 변화(for…in으로 더함)
        public List<ModBy> modBy;
        public OrderedMap<string, int> hc;          // 핸드에서 걸린 저주 { fear: n, plague: n } — for…in 차례로 keep.curse에 옮긴다
        public JsNullable<int> from;                // 빼앗아 온 카드의 원래 주인 idx(돌려보낼 때 null)
        public bool? tokTemp, phantom;
        public bool? echo, conj;

        public CardInst Clone()
        {
            var c = (CardInst)MemberwiseClone();
            c.item = JsonCopy.Opt(item, x => x.Clone());
            c.t = t == null ? null : t.Clone();
            c.mod = JsonCopy.IntMap(mod);
            c.modBy = JsonCopy.List(modBy, x => x.Clone());
            c.hc = JsonCopy.IntMap(hc);
            return c;
        }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("conj", conj); w.Prop("echo", echo);
            w.Prop("from", from); w.Prop("hc", hc); w.Prop("id", id); w.Prop("item", item); w.Prop("mod", mod);
            w.Prop("modBy", modBy); w.Prop("phantom", phantom); w.Prop("summoned", summoned); w.Prop("t", t); w.Prop("tokTemp", tokTemp);
            w.Prop("uid", uid);
            w.EndObject();
        }

        internal static CardInst Read(JToken tok, At at)
        {
            var o = R.Obj(tok, at); SR.Need(o, at, "uid"); var r = new CardInst();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "conj": r.conj = R.Bool(v, x); break;
                    case "echo": r.echo = R.Bool(v, x); break;
                    case "from": r.from = SR.Opt(v, x, R.Int); break;
                    case "hc": r.hc = R.Map(v, x, R.Int); break;
                    case "id": r.id = R.Str(v, x); break;
                    case "item": r.item = SR.Opt(v, x, ItemInst.Read); break;
                    case "mod": r.mod = R.Map(v, x, R.Int); break;
                    case "modBy": r.modBy = R.List(v, x, ModBy.Read); break;
                    case "phantom": r.phantom = R.Bool(v, x); break;
                    case "summoned": r.summoned = R.Int(v, x); break;
                    case "t": r.t = UnitTurn.Read(v, x); break;
                    case "tokTemp": r.tokTemp = R.Bool(v, x); break;
                    case "uid": r.uid = R.Int(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // 장착한 아이템(game.js actEquip: { id, equipped: 턴 }). coins: 시험 도구의 아이템 { id, coins: [] } · 엔진이 읽는 아이템 코인.
    // from: 빼앗아 온 아이템의 원래 주인 idx(engine.js 1504 — 정답 묶음에는 나오지 않음).
    public sealed class ItemInst : ICanon
    {
        public string id;
        public int? equipped, from;
        public List<CoinState> coins;

        public ItemInst Clone()
        {
            var c = (ItemInst)MemberwiseClone();
            c.coins = JsonCopy.List(coins, x => x.Clone());
            return c;
        }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject(); w.Prop("coins", coins); w.Prop("equipped", equipped); w.Prop("from", from); w.Prop("id", id); w.EndObject();
        }

        internal static ItemInst Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new ItemInst();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "coins": r.coins = R.List(v, x, CoinState.Read); break;
                    case "equipped": r.equipped = R.Int(v, x); break;
                    case "from": r.from = R.Int(v, x); break;
                    case "id": r.id = R.Str(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // inst.modBy[] — 스탯 변화의 출처 { src: 글, ch: { 스탯: 변화 } }
    public sealed class ModBy : ICanon
    {
        public string src;
        public OrderedMap<string, int> ch;

        public ModBy Clone()
        {
            var c = (ModBy)MemberwiseClone();
            c.ch = JsonCopy.IntMap(ch);
            return c;
        }

        public void WriteCanon(CanonWriter w) { w.BeginObject(); w.Prop("ch", ch); w.Prop("src", src); w.EndObject(); }

        internal static ModBy Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new ModBy();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "ch": r.ch = R.Map(v, x, R.Int); break;
                    case "src": r.src = R.Str(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }
}
