using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using Etherion.Core.Js;
using Etherion.Core.Meta;
using Etherion.Server.Core;
using Etherion.Server.Json;
using Etherion.Server.Store;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features
{
    // server/billing.js — 결제 대비 틀(config.json billing.enabled = false로 꺼져 있음). 주문 장부와 지킬 규칙만.
    //   db.orders { oid: { oid, uid, sku, title, amount, currency, state, at, paidAt, pg, tid, give, refundAt, refundWhy } } · db.paidTid · db.gone
    //   markPaid · refund는 PG 알림 처리에서만 부른다(기기가 부르는 길이 없다 — Node와 같음).
    public sealed class Billing
    {
        public const double KeepMs = 5 * 365 * 86400e3, UnpaidMs = 24 * 3600e3;

        public sealed class Env
        {
            public Func<JObject> Db;              // 맨 위 db
            public Func<JToken> BillingCfg;       // CFG.billing
            public Action MarkDirty;
            public Action<object[]> Log;
            public IClock Clock;
            public Action<JObject, JObject, string> Grant;      // (u, give, why)
            public Func<JObject, JObject, string, bool> TakeBack;
        }

        readonly Env _e;

        public Billing(Env e)
        {
            _e = e;
            foreach (var k in new[] { "orders", "paidTid", "gone" }) Box(k);
        }

        JObject Db { get { return _e.Db(); } }
        JObject Box(string k)
        {
            var t = Db[k];
            if (t == null || (t.Type != JTokenType.Object && t.Type != JTokenType.Array)) { var o = new JObject(); Db[k] = o; return o; }
            return t as JObject ?? new JObject();
        }
        JObject Orders { get { return Box("orders"); } }
        long Now { get { return _e.Clock.NowMs; } }
        void Log(params object[] a) { _e.Log(a); }
        static JObject Fail(string msg) { return new JObject { ["ok"] = false, ["msg"] = msg }; }
        static bool Own(JObject o, string k) { return JsValue.Own(o, k); }

        // cfg(): Object.assign({ enabled: false, catalog: {} }, CFG.billing || {})
        JObject Cfg()
        {
            var c = new JObject { ["enabled"] = false, ["catalog"] = new JObject() };
            if (_e.BillingCfg() is JObject b) foreach (var p in b.Properties()) c[p.Name] = p.Value;
            return c;
        }

        IEnumerable<JObject> Users()
        {
            var u = Db["users"] as JObject;
            if (u == null) yield break;
            foreach (var p in JsJson.KeyOrder(u)) if (p.Value is JObject o) yield return o;
        }

        JObject UserOf(JToken uid) { return Users().FirstOrDefault(u => StrictEq(u["uid"], uid)); }

        static bool StrictEq(JToken a, JToken b)
        {
            bool an = a == null || a.Type == JTokenType.Undefined, bn = b == null || b.Type == JTokenType.Undefined;
            if (an || bn) return an && bn;
            if (a.Type == JTokenType.Null || b.Type == JTokenType.Null) return a.Type == b.Type;
            bool na = a.Type == JTokenType.Integer || a.Type == JTokenType.Float, nb = b.Type == JTokenType.Integer || b.Type == JTokenType.Float;
            if (na && nb) return JsValue.Num(a) == JsValue.Num(b);
            if (a.Type != b.Type) return false;
            if (a is JValue va && b is JValue vb) return Equals(va.Value, vb.Value);
            return ReferenceEquals(a, b);
        }

        static void Copy(JObject to, JObject from, string k)
        {
            var t = from[k];
            if (t != null && t.Type != JTokenType.Undefined) to[k] = t.DeepClone();
        }

        // view(o)
        static JObject View(JObject o)
        {
            var v = new JObject();
            foreach (var k in new[] { "oid", "sku", "title", "amount", "currency", "state", "at" }) Copy(v, o, k);
            v["paidAt"] = JsValue.Truthy(o["paidAt"]) ? o["paidAt"].DeepClone() : JValue.CreateNull();
            v["refundAt"] = JsValue.Truthy(o["refundAt"]) ? o["refundAt"].DeepClone() : JValue.CreateNull();
            return v;
        }

        // 파는 물건 목록
        public JObject Catalog()
        {
            var c = Cfg();
            bool on = JsValue.Truthy(c["enabled"]);
            var items = new JArray();
            if (on && c["catalog"] is JObject cat)
                foreach (var p in JsJson.KeyOrder(cat))
                {
                    var it = new JObject { ["sku"] = p.Name };
                    Copy(it, p.Value as JObject ?? new JObject(), "title");
                    Copy(it, p.Value as JObject ?? new JObject(), "amount");
                    it["currency"] = "KRW";
                    items.Add(it);
                }
            return new JObject { ["ok"] = true, ["enabled"] = on, ["items"] = items };
        }

        // 주문 만들기 (로그인한 모험가)
        public JObject Create(JObject u, JToken sku)
        {
            var c = Cfg();
            if (!JsValue.Truthy(c["enabled"])) return Fail("지금은 결제를 받지 않습니다.");
            if (u == null || JsValue.Truthy(u["guest"]) || JsValue.Truthy(u["admin"]) || !JsValue.Truthy(u["uid"])) return Fail("모험가로 등록한 뒤에 살 수 있습니다.");
            if (!JsValue.Truthy(u["email"])) return Fail("결제하려면 먼저 이메일을 연결해 주세요. (영수증 · 환불 안내를 받을 곳)");
            if (!JsValue.Truthy(u["adult"])) return Fail("결제하려면 성인 확인이 필요합니다.");
            string s = JsValue.Str(sku);
            var cat = c["catalog"] as JObject;
            var item = cat != null && Own(cat, s) ? cat[s] as JObject : null;
            if (item == null || !(JsValue.Num(item["amount"]) > 0)) return Fail("없는 상품입니다.");
            var d = _e.Clock.Local();
            string oid = "O" + d.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture) + "-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(5));
            var o = new JObject { ["oid"] = oid, ["uid"] = u["uid"].DeepClone(), ["sku"] = s };
            Copy(o, item, "title"); Copy(o, item, "amount");
            o["currency"] = "KRW";
            o["give"] = item["give"] is JObject g ? g.DeepClone() : (JsValue.Truthy(item["give"]) ? item["give"].DeepClone() : new JObject());
            o["state"] = "created"; o["at"] = Now;
            Orders[oid] = o;
            _e.MarkDirty(); Log("주문", JsValue.Str(u["uid"]), oid, JsValue.Str(item["title"]), JsValue.Str(item["amount"]) + "원");
            return new JObject { ["ok"] = true, ["order"] = View(o) };
        }

        // 돈이 들어옴 — PG 서버의 알림을 확인한 뒤에만. 같은 거래는 한 번만
        public JObject MarkPaid(string oid, JObject pay)
        {
            var orders = Orders; var paid = Box("paidTid");
            var o = Own(orders, oid) ? orders[oid] as JObject : null;
            if (o == null) return Fail("없는 주문입니다.");
            string key = JsValue.Str(pay["pg"]) + ":" + JsValue.Str(pay["tid"]);
            if (Own(paid, key)) return JsValue.Str(paid[key]) == oid ? new JObject { ["ok"] = true, ["again"] = true, ["order"] = View(o) } : Fail("다른 주문에 쓰인 거래입니다.");
            if (JsValue.Str(o["state"]) != "created") return Fail("이미 처리한 주문입니다.");
            var cur = JsValue.Truthy(pay["currency"]) ? pay["currency"] : new JValue("KRW");
            if (!StrictEq(JsValue.NumToken(JsValue.Num(pay["amount"])), o["amount"]) || !StrictEq(cur, o["currency"]))
            {
                Log("주문", oid, "금액이 다름 — 주문 " + JsValue.Str(o["amount"]) + " · 낸 돈 " + JsValue.Str(pay["amount"]));
                return Fail("금액이 주문과 다릅니다.");
            }
            o["state"] = "paid"; o["paidAt"] = Now; o["pg"] = JsValue.Str(pay["pg"]); o["tid"] = JsValue.Str(pay["tid"]);
            paid[key] = oid;
            var u = UserOf(o["uid"]);
            if (u != null) { _e.Grant(u, o["give"] as JObject, "구매 " + oid); o["state"] = "granted"; }
            else Log("주문", oid, "돈은 들어왔으나 계정이 없음 — 환불해야 함");
            _e.MarkDirty(); Log("주문", JsValue.Str(o["uid"]), oid, "결제됨", JsValue.Str(o["state"]));
            return new JObject { ["ok"] = true, ["order"] = View(o) };
        }

        // 환불 — PG에서 환불한 뒤에
        public JObject Refund(string oid, string why)
        {
            var orders = Orders;
            var o = Own(orders, oid) ? orders[oid] as JObject : null;
            string st = o == null ? null : JsValue.Str(o["state"]);
            if (o == null || (st != "paid" && st != "granted")) return Fail("환불할 수 없는 주문입니다.");
            if (st == "granted")
            {
                var u = UserOf(o["uid"]);
                if (u != null && !_e.TakeBack(u, o["give"] as JObject, "환불 " + oid)) return Fail("이미 쓴 상품이라 거둘 수 없습니다.");
            }
            why = why ?? "";
            o["state"] = "refunded"; o["refundAt"] = Now; o["refundWhy"] = why.Length > 200 ? why.Substring(0, 200) : why;
            _e.MarkDirty(); Log("주문", JsValue.Str(o["uid"]), oid, "환불");
            return new JObject { ["ok"] = true, ["order"] = View(o) };
        }

        // 내 주문 (낸 것만, 최근 먼저)
        public JArray List(JToken uid)
        {
            var r = new JArray();
            if (!JsValue.Truthy(uid)) return r;
            var list = new List<JObject>();
            foreach (var p in JsJson.KeyOrder(Orders))
                if (p.Value is JObject o && StrictEq(o["uid"], uid) && JsValue.Str(o["state"]) != "created" && JsValue.Str(o["state"]) != "canceled") list.Add(o);
            JsSort.Stable(list, (a, b) => { double d = JsValue.Num(b["at"]) - JsValue.Num(a["at"]); return double.IsNaN(d) ? 0 : Math.Sign(d); });
            foreach (var o in list) r.Add(View(o));
            return r;
        }

        // 탈퇴할 때: 낸 주문이 있으면 계정 번호와 암호화한 이메일만 5년
        public bool Detach(JObject u)
        {
            if (!JsValue.Truthy(u["uid"])) return false;
            var uid = u["uid"];
            var all = JsJson.KeyOrder(Orders).Select(p => p.Value as JObject).Where(o => o != null).ToList();
            foreach (var o in all) if (StrictEq(o["uid"], uid) && JsValue.Str(o["state"]) == "created") o["state"] = "canceled";
            if (!all.Any(o => StrictEq(o["uid"], uid) && JsValue.Truthy(o["paidAt"]))) return false;
            long now = Now;
            Box("gone")[JsValue.Str(uid)] = new JObject
            {
                ["at"] = now, ["until"] = JsValue.NumToken(now + KeepMs),
                ["enc"] = JsValue.Truthy(u["email"]) && u["email"]["enc"] != null ? u["email"]["enc"].DeepClone() : JValue.CreateNull()
            };
            return true;
        }

        public void Prune()
        {
            long now = Now; int n = 0;
            var orders = Orders; var paid = Box("paidTid"); var gone = Box("gone");
            foreach (var o in JsJson.KeyOrder(orders).Select(p => p.Value as JObject).Where(o => o != null).ToList())
            {
                string st = JsValue.Str(o["state"]);
                if ((st == "created" || st == "canceled") && now - JsValue.Num(o["at"]) > UnpaidMs) { orders.Remove(JsValue.Str(o["oid"])); n++; }
                else if (JsValue.Truthy(o["paidAt"]) && now - JsValue.Num(o["paidAt"]) > KeepMs && UserOf(o["uid"]) == null)
                {
                    if (JsValue.Truthy(o["pg"])) paid.Remove(JsValue.Str(o["pg"]) + ":" + JsValue.Str(o["tid"]));
                    orders.Remove(JsValue.Str(o["oid"])); n++;
                }
            }
            foreach (var p in JsJson.KeyOrder(gone).ToList()) if (now > JsValue.Num(p.Value is JObject g ? g["until"] : null)) { gone.Remove(p.Name); n++; }
            if (n > 0) _e.MarkDirty();
        }
    }
}
