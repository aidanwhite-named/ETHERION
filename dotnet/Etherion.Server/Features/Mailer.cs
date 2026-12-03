using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Etherion.Core.Meta;
using Etherion.Server.Core;
using Etherion.Server.Crypto;
using Etherion.Server.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features
{
    // server/mailer.js makeMailer의 설정 읽기 (real · provider)
    public sealed class MailSettings
    {
        public JObject C;
        public bool Real;
        public string Provider;

        public static bool Known(string p) { return p == "resend" || p == "brevo" || p == "smtp"; }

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

    // server/mailer.js — 인증 코드 메일 한 가지만. console(서버 창에 코드) · resend · brevo · smtp(465, 처음부터 TLS · AUTH PLAIN).
    //   지킬 것: 메일에 링크를 넣지 않는다 · 서버 기록에 주소 원문을 남기지 않는다(가린 주소만).
    public sealed class Mailer
    {
        static readonly Dictionary<string, string> Subject = new Dictionary<string, string>
        {
            ["login"] = "ETHERION 인증 코드", ["link"] = "ETHERION 이메일 확인 코드", ["confirm"] = "ETHERION 본인 확인 코드"
        };
        static readonly Dictionary<string, string> Lead = new Dictionary<string, string>
        {
            ["login"] = "ETHERION에 들어가려면 아래 코드를 입력하세요.", ["link"] = "이 주소를 ETHERION 모험가에 연결하려면 아래 코드를 입력하세요.",
            ["confirm"] = "계정 설정을 바꾸려면 아래 코드를 입력하세요."
        };

        public readonly MailSettings S;
        readonly ServerLog _log;
        readonly IClock _clock;
        static readonly HttpClient Http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };

        // 시험이 바꿔 끼우는 보내기 (null이면 진짜로 보냄)
        public Func<string, Mail, Task> SendOverride;

        public sealed class Mail { public string To, Subject, Text, Html; }

        public Mailer(MailSettings s, ServerLog log, IClock clock)
        {
            S = s; _log = log; _clock = clock;
            if (JsValue.Str(s.C["provider"]) != "console" && !s.Real) log.Log("메일", "설정이 모자랍니다(resend · brevo는 apiKey · from, smtp는 user · pass) — 코드를 서버 창에 찍습니다");
        }

        public bool Real { get { return S.Real; } }
        public string Provider { get { return S.Provider; } }
        public static string Mask(string e) { return EmailCrypto.Mask(e); }

        public static (string text, string html) BodyOf(string purpose, string code, int minutes)
        {
            string lead = Lead.TryGetValue(purpose ?? "", out var l) ? l : Lead["login"];
            string text = lead + "\n\n    " + code + "\n\n이 코드는 " + minutes + "분 동안 한 번만 쓸 수 있습니다.\n요청한 적이 없다면 이 메일을 무시하세요. 코드를 누구에게도 알려 주지 마세요.\nETHERION은 메일로 링크를 보내지 않습니다.";
            string html = "<div style=\"font-family:sans-serif;font-size:15px;line-height:1.6;color:#222\"><p>" + lead + "</p><p style=\"font-size:30px;letter-spacing:.3em;font-weight:700;margin:18px 0\">" + code + "</p><p>이 코드는 " + minutes + "분 동안 한 번만 쓸 수 있습니다.<br>요청한 적이 없다면 이 메일을 무시하세요. 코드를 누구에게도 알려 주지 마세요.<br>ETHERION은 메일로 링크를 보내지 않습니다.</p></div>";
            return (text, html);
        }

        // 코드 메일 한 통. 실패하면 던진다(부른 쪽이 "메일을 보내지 못했습니다"로 답함).
        //   console이면 그 자리에서 기록만 찍고 끝난 Task를 돌려준다(큐 안에서 바로 이어 감).
        public Task SendCode(string to, string code, string purpose, int minutes)
        {
            var b = BodyOf(purpose, code, minutes);
            if (!Real)
            {
                _log.Log("메일(시험)", Mask(to), "코드 " + code, "(" + purpose + " · " + minutes + "분) — 진짜 메일은 config.json의 mail을 채우면 나갑니다");
                return Task.CompletedTask;
            }
            var m = new Mail { To = to, Subject = Subject.TryGetValue(purpose ?? "", out var sj) ? sj : Subject["login"], Text = b.text, Html = b.html };
            return SendReal(m, purpose);
        }

        async Task SendReal(Mail m, string purpose)
        {
            if (SendOverride != null) await SendOverride(Provider, m);
            else if (Provider == "resend") await Resend(m);
            else if (Provider == "brevo") await Brevo(m);
            else await SmtpSend(m.To, MimeOf(m));
            _log.Log("메일", Mask(m.To), purpose);
        }

        string C(string k) { var t = S.C[k]; return JsValue.Truthy(t) ? JsValue.Str(t) : null; }

        static async Task Post(string url, IDictionary<string, string> headers, JObject json)
        {
            using (var cts = new CancellationTokenSource(10000))
            using (var req = new HttpRequestMessage(HttpMethod.Post, url))
            {
                foreach (var kv in headers) req.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
                req.Content = new StringContent(JsJson.Stringify(json), new UTF8Encoding(false), "application/json");
                using (var r = await Http.SendAsync(req, cts.Token))
                    if (!r.IsSuccessStatusCode) throw new Exception("메일 서비스 응답 " + (int)r.StatusCode);
            }
        }

        Task Resend(Mail m)
        {
            string from = C("fromName") != null ? C("fromName") + " <" + C("from") + ">" : C("from");
            return Post("https://api.resend.com/emails", new Dictionary<string, string> { ["Authorization"] = "Bearer " + JsValue.Str(S.C["apiKey"]) },
                new JObject { ["from"] = from, ["to"] = new JArray(m.To), ["subject"] = m.Subject, ["text"] = m.Text, ["html"] = m.Html });
        }

        Task Brevo(Mail m)
        {
            return Post("https://api.brevo.com/v3/smtp/email", new Dictionary<string, string> { ["api-key"] = JsValue.Str(S.C["apiKey"]) },
                new JObject
                {
                    ["sender"] = new JObject { ["email"] = C("from"), ["name"] = C("fromName") ?? "ETHERION" },
                    ["to"] = new JArray(new JObject { ["email"] = m.To }), ["subject"] = m.Subject, ["textContent"] = m.Text, ["htmlContent"] = m.Html
                });
        }

        // ---------- SMTP (465, 처음부터 TLS · AUTH PLAIN) ----------
        static string B64(string s) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(s)); }
        static string Word(string s) { return "=?UTF-8?B?" + B64(s) + "?="; }

        public string MimeOf(Mail m)
        {
            string Wrap(string s) { return Regex.Replace(B64(s), ".{1,76}", "$0\r\n"); }
            string bd = "etherion-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(9));
            string from = C("from") ?? "";
            int at = from.IndexOf('@');
            string domain = at >= 0 ? from.Substring(at + 1).Split('@')[0] : "undefined";
            var date = DateTimeOffset.FromUnixTimeMilliseconds(_clock.NowMs).UtcDateTime.ToString("ddd, dd MMM yyyy HH:mm:ss 'GMT'", System.Globalization.CultureInfo.InvariantCulture);
            var lines = new[]
            {
                "From: " + (C("fromName") != null ? Word(C("fromName")) + " " : "") + "<" + from + ">", "To: <" + m.To + ">", "Subject: " + Word(m.Subject),
                "Date: " + date, "Message-ID: <" + Guid.NewGuid().ToString("D") + "@" + domain + ">",
                "MIME-Version: 1.0", "Content-Type: multipart/alternative; boundary=\"" + bd + "\"", "",
                "--" + bd, "Content-Type: text/plain; charset=UTF-8", "Content-Transfer-Encoding: base64", "", Wrap(m.Text),
                "--" + bd, "Content-Type: text/html; charset=UTF-8", "Content-Transfer-Encoding: base64", "", Wrap(m.Html),
                "--" + bd + "--", ""
            };
            return string.Join("\r\n", lines);
        }

        async Task SmtpSend(string to, string data)
        {
            if (Regex.IsMatch(to, "[\r\n<>]")) throw new Exception("받는 주소가 이상합니다");   // SMTP 명령 끼워 넣기 막기
            string host = JsValue.Str(S.C["host"]);
            int port = (int)JsValue.Num(S.C["port"]);
            using (var cts = new CancellationTokenSource(15000))
            using (var tcp = new TcpClient())
            {
                try
                {
                    await tcp.ConnectAsync(host, port, cts.Token);
                    using (var ssl = new SslStream(tcp.GetStream(), false))
                    {
                        await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host }, cts.Token);
                        var reader = new StreamReader(ssl, new UTF8Encoding(false));
                        async Task Step(string cmd, string ok)
                        {
                            if (cmd != null)
                            {
                                var b = Encoding.UTF8.GetBytes(cmd + "\r\n");
                                await ssl.WriteAsync(b, 0, b.Length, cts.Token);
                                await ssl.FlushAsync(cts.Token);
                            }
                            string line;
                            do
                            {
                                line = await reader.ReadLineAsync(cts.Token);
                                if (line == null) throw new Exception("SMTP 연결이 끊겼습니다");
                            } while (line.Length > 3 && line[3] == '-');   // "250-…"는 이어짐, "250 …"이 끝
                            if (!line.StartsWith(ok, StringComparison.Ordinal)) throw new Exception("SMTP 응답 " + (line.Length >= 3 ? line.Substring(0, 3) : line));   // 응답 원문은 기록하지 않는다
                        }
                        await Step(null, "220");
                        await Step("EHLO etherion", "250");
                        await Step("AUTH PLAIN " + B64("\0" + JsValue.Str(S.C["user"]) + "\0" + JsValue.Str(S.C["pass"])), "235");
                        await Step("MAIL FROM:<" + JsValue.Str(S.C["from"]) + ">", "250");
                        await Step("RCPT TO:<" + to + ">", "25");
                        await Step("DATA", "354");
                        await Step(Regex.Replace(data, "^\\.", "..", RegexOptions.Multiline) + ".", "250");
                        try { await Step("QUIT", "221"); } catch (Exception) { }
                    }
                }
                catch (OperationCanceledException) { throw new Exception("SMTP 시간 초과"); }
            }
        }
    }
}
