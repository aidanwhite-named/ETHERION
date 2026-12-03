using System.Text;
using System.Threading.Tasks;
using Etherion.Core.Meta;
using Microsoft.AspNetCore.Http;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Api
{
    // server.js 704–746 요청 처리 (Task 1: /api/hello만)
    public sealed class HttpApi
    {
        readonly EtherionServer _s;
        public HttpApi(EtherionServer s) { _s = s; }

        public async Task Handle(HttpContext ctx)
        {
            string route = (ctx.Request.Path.Value ?? "/");
            if (route == "/api/hello") { await Send(ctx, 200, _s.Hello()); return; }
            await Send(ctx, 404, new JObject { ["ok"] = false, ["msg"] = "없는 주소입니다." });
        }

        // send(res, code, obj)
        public static async Task Send(HttpContext ctx, int code, JToken obj)
        {
            var body = Encoding.UTF8.GetBytes(JsJson.Stringify(obj) ?? "");
            ctx.Response.StatusCode = code;
            ctx.Response.Headers["Content-Type"] = "application/json; charset=utf-8";
            ctx.Response.Headers["Cache-Control"] = "no-store";
            ctx.Response.ContentLength = body.Length;
            await ctx.Response.Body.WriteAsync(body, 0, body.Length);
        }
    }
}
