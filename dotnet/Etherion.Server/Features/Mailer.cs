using Etherion.Server.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features
{
    // server/mailer.js makeMailer — 보내기는 Task 13. 지금은 설정 읽기(real · provider)만 (/api/hello · 머리 글이 씀)
    public sealed class MailSettings
    {
        public JObject C;
        public bool Real;
        public string Provider;

        static bool Known(string p) { return p == "resend" || p == "brevo" || p == "smtp"; }

        // c = Object.assign({ provider: "console" }, cfg || {}); smtp면 { host, port: 465, from: c.user } 위에 c
        public static MailSettings Of(JToken mail)
        {
            var c = new JObject { ["provider"] = "console" };
            if (mail is JObject m) foreach (var p in m.Properties()) c[p.Name] = p.Value.DeepClone();
            string provider = JsValue.Str(c["provider"]);
            if (provider == "smtp")
            {
                var d = new JObject { ["host"] = "smtp.gmail.com", ["port"] = 465, ["from"] = c["user"] == null ? JValue.CreateUndefined() : c["user"].DeepClone() };
                foreach (var p in c.Properties()) d[p.Name] = p.Value.DeepClone();
                c = d;
            }
            bool real = Known(provider) && JsValue.Truthy(c["from"])
                && (provider == "smtp" ? JsValue.Truthy(c["user"]) && JsValue.Truthy(c["pass"]) : JsValue.Truthy(c["apiKey"]));
            return new MailSettings { C = c, Real = real, Provider = real ? provider : "console" };
        }
    }
}
