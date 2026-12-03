using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Etherion.Core.Meta;
using Etherion.Server.Config;
using Etherion.Server.Core;
using Etherion.Server.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Store
{
    // db.json 구현 (server.js 113–171): 읽기 · 300ms 미뤄 쓰기 · tmp + rename · 600 · 하루 한 번 backup/db-YYYY-MM-DD.json (최근 backupKeep개).
    //   맨 위 JObject 하나(Root)를 갖고 저장소 창들이 그 안을 본다. 글은 JsJson(= JSON.stringify)이라 Node가 그대로 읽는다(되돌리기 길).
    //   Root를 고치는 일 · 쓰기는 모두 단일 큐 안에서 — 300ms 시계도 run(큐)으로 들어간다.
    public sealed class JsonDb : IDbWriter, IUsers, ISessions, IAuthBox, ITradeStore, IOrders, INotices, IShop, IMatchStore, IBotStore, IMeta
    {
        public const int DebounceMs = 300;
        static readonly string[] EmptyKeys = { "v", "created", "users", "session", "chat", "stock", "shop", "trade", "sessions", "rev" };

        public readonly string DbPath, BackupDir;
        readonly IClock _clock;
        readonly ServerLog _log;
        readonly Func<double> _backupKeep;
        Action<Action> _run;
        JObject _root;
        bool _dirty;
        Timer _timer;
        readonly object _timerLock = new object();

        JsonDb(string path, IClock clock, ServerLog log, Func<double> backupKeep, JObject root)
        {
            DbPath = path; BackupDir = Path.Combine(Path.GetDirectoryName(path), "backup");
            _clock = clock; _log = log; _backupKeep = backupKeep; _root = root;
            var gate = new object();
            _run = a => { lock (gate) a(); };
        }

        // 300ms 시계의 쓰기를 어디서 돌릴지 (서버는 단일 큐)
        public void UseRunner(Action<Action> run) { _run = run; }

        // emptyDB(): { v: 1, created: Date.now(), users: {}, session: null, chat: [], stock: {}, shop: null, trade: null, sessions: {}, rev: 0 }
        public static JObject EmptyDb(long now)
        {
            return new JObject
            {
                ["v"] = 1, ["created"] = now, ["users"] = new JObject(), ["session"] = null, ["chat"] = new JArray(), ["stock"] = new JObject(),
                ["shop"] = null, ["trade"] = null, ["sessions"] = new JObject(), ["rev"] = 0
            };
        }

        // readDB(): 없으면 emptyDB, 있으면 Object.assign(emptyDB(), 읽은 것), 못 읽으면 켜기를 멈춤(StartupException — Node와 같은 글)
        public static JsonDb Open(string path, IClock clock, ServerLog log, Func<double> backupKeep)
        {
            path = Path.GetFullPath(path);
            JObject root = EmptyDb(clock.NowMs);
            byte[] bytes = null;
            try { bytes = File.ReadAllBytes(path); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception e) { throw Broken(path, e.Message); }
            if (bytes != null)
            {
                JToken t;
                try { t = JsJson.Parse(new UTF8Encoding(false, false).GetString(bytes)); }   // BOM도 그대로 글자로 (JSON.parse처럼 실패)
                catch (Exception e) { throw Broken(path, e.Message); }
                if (t is JObject o)
                    foreach (var p in o.Properties().ToList())
                    {
                        var v = p.Value;
                        p.Value = JValue.CreateNull();   // 값을 떼어 옮긴다(복사하지 않음 — 큰 db)
                        root[p.Name] = v;
                    }
            }
            return new JsonDb(path, clock, log, backupKeep, root);
        }

        static StartupException Broken(string path, string msg)
        {
            return new StartupException("\n!! " + path + " 를 읽지 못했습니다: " + msg + "\n   data/backup/ 의 최근 파일을 db.json으로 복사하면 되살릴 수 있습니다. 서버를 멈춥니다.");
        }

        public JObject Root { get { return _root; } }
        public bool Dirty { get { return _dirty; } }

        // ---------- 쓰기 ----------

        // markDirty(): dirty · rev++ · 300ms 시계 (이미 있으면 그대로 — 처음 표시에서 300ms)
        public void MarkDirty()
        {
            _dirty = true;
            _root["rev"] = JsValue.NumToken((JsValue.Truthy(_root["rev"]) ? JsValue.Num(_root["rev"]) : 0) + 1);
            lock (_timerLock)
            {
                if (_timer == null) _timer = new Timer(_ => _run(WriteNow), null, DebounceMs, Timeout.Infinite);
            }
        }

        // writeNow(): 시계를 지우고, 바뀐 것이 있으면 session = null · JSON.stringify(db)를 tmp에 600으로 쓰고 rename(안 되면 복사) · 하루 백업
        public void WriteNow()
        {
            lock (_timerLock) { if (_timer != null) { _timer.Dispose(); _timer = null; } }
            if (!_dirty) return;
            _dirty = false;
            _root["session"] = null;
            string json = JsJson.Stringify(_root);
            Directory.CreateDirectory(Path.GetDirectoryName(DbPath));
            string tmp = DbPath + ".tmp";
            ServerConfig.WriteFile(tmp, json);
            try { File.Move(tmp, DbPath, true); }
            catch (Exception)
            {
                File.Copy(tmp, DbPath, true);
                try { File.Delete(tmp); } catch (Exception) { }
            }
            BackupDaily();
        }

        // 끌 때: dirty = true; writeNow()
        public void ForceWrite() { _dirty = true; WriteNow(); }

        static readonly Regex BackupName = new Regex("^db-\\d{4}-\\d\\d-\\d\\d\\.json\\z");

        // backupDaily(): 오늘 파일이 없을 때만 복사하고 최근 backupKeep개만 남긴다 (날짜 = 이 컴퓨터의 지역 날짜)
        public void BackupDaily()
        {
            try
            {
                if (!File.Exists(DbPath)) return;
                Directory.CreateDirectory(BackupDir);
                var d = _clock.Local();
                string f = Path.Combine(BackupDir, "db-" + d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".json");
                if (File.Exists(f)) return;
                File.Copy(DbPath, f);
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(f, File.GetUnixFileMode(DbPath));   // copyFileSync는 원본 권한을 따른다
                var all = Directory.GetFiles(BackupDir).Select(Path.GetFileName).Where(x => BackupName.IsMatch(x)).ToList();
                all.Sort(string.CompareOrdinal);
                double cut = Math.Max(0, all.Count - _backupKeep());
                int n = double.IsNaN(cut) ? 0 : Convert.ToInt32(Math.Min(all.Count, Math.Truncate(cut)));
                for (int i = 0; i < n; i++) File.Delete(Path.Combine(BackupDir, all[i]));
            }
            catch (Exception e) { _log.Error("백업 실패: " + e.Message); }
        }

        // ---------- 창들 ----------

        JObject Obj(string k)
        {
            return _root[k] as JObject;
        }

        // `if (!db[k] || typeof db[k] !== "object") db[k] = {}` (배열도 객체로 보고 둔다 — 창은 JObject만 돌려줌)
        public JObject Ensure(string k)
        {
            var t = _root[k];
            if (t == null || (t.Type != JTokenType.Object && t.Type != JTokenType.Array)) { var o = new JObject(); _root[k] = o; return o; }
            return t as JObject;
        }

        static JObject OwnObj(JObject box, string id)
        {
            if (box == null || id == null) return null;
            var p = box.Property(id, StringComparison.Ordinal);
            return p == null ? null : p.Value as JObject;
        }

        static IEnumerable<KeyValuePair<string, JObject>> Entries(JObject box)
        {
            if (box == null) yield break;
            foreach (var p in JsJson.KeyOrder(box))
                if (p.Value is JObject o) yield return new KeyValuePair<string, JObject>(p.Name, o);
        }

        // IUsers
        JObject Users { get { return Ensure("users"); } }
        JObject IUsers.Get(string id) { return OwnObj(Users, id); }
        bool IUsers.Has(string id) { return id != null && Users.Property(id, StringComparison.Ordinal) != null; }
        void IUsers.Put(string id, JObject u) { Users[id] = u; }
        bool IUsers.Remove(string id) { return Users.Remove(id); }
        IEnumerable<KeyValuePair<string, JObject>> IUsers.All() { return Entries(Users).ToList(); }
        int IUsers.Count { get { return Users.Count; } }

        // ISessions
        JObject Sess { get { return Ensure("sessions"); } }
        JObject ISessions.Get(string key) { return OwnObj(Sess, key); }
        void ISessions.Put(string key, JObject s) { Sess[key] = s; }
        bool ISessions.Remove(string key) { return Sess.Remove(key); }
        IEnumerable<KeyValuePair<string, JObject>> ISessions.All() { return Entries(Sess).ToList(); }
        int ISessions.Count { get { return Sess.Count; } }

        public IUsers UsersStore { get { return this; } }
        public ISessions SessionStore { get { return this; } }

        // IAuthBox
        public JObject Emails { get { return Ensure("emails"); } }
        public JObject Codes { get { return Ensure("codes"); } }
        public JObject Tickets { get { return Ensure("tickets"); } }
        public JObject NameHold { get { return Ensure("nameHold"); } }

        // ITradeStore
        public JToken Trade { get { return _root["trade"]; } set { _root["trade"] = value ?? JValue.CreateNull(); } }

        // IOrders
        public JObject Orders { get { return Ensure("orders"); } }
        public JObject PaidTid { get { return Ensure("paidTid"); } }
        public JObject Gone { get { return Ensure("gone"); } }

        // INotices
        public JObject Notices
        {
            get
            {
                var n = _root["notices"] as JObject;
                if (n == null || !(n["list"] is JArray)) { n = new JObject { ["ver"] = 1, ["list"] = new JArray() }; _root["notices"] = n; }
                return n;
            }
        }

        // IShop
        public JObject Stock { get { return Ensure("stock"); } }
        public JToken Shop { get { return _root["shop"]; } set { _root["shop"] = value ?? JValue.CreateNull(); } }

        // IMatchStore · IBotStore
        public JObject Matches { get { return Ensure("matches"); } }
        public JObject Bots
        {
            get
            {
                var b = _root["bots"] as JObject;
                if (b == null) { b = new JObject { ["ids"] = new JArray() }; _root["bots"] = b; }
                return b;
            }
        }

        // IMeta
        public JToken V { get { return _root["v"]; } }
        public JToken Created { get { return _root["created"]; } }
        public double Rev { get { return JsValue.Num(_root["rev"]); } }
        public string AdminTag
        {
            get { var t = _root["adminTag"]; return t == null || t.Type == JTokenType.Null ? null : JsValue.Str(t); }
            set { _root["adminTag"] = value; }
        }

        static readonly HashSet<string> Known = new HashSet<string>(EmptyKeys.Concat(new[] { "emails", "codes", "tickets", "nameHold", "orders", "paidTid", "gone", "bots", "adminTag", "notices", "matches" }), StringComparer.Ordinal);
        public IEnumerable<string> UnknownKeys() { return _root.Properties().Select(p => p.Name).Where(k => !Known.Contains(k)).ToList(); }
    }
}
