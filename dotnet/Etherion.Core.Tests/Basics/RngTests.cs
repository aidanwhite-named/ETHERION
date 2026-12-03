using System;
using System.IO;
using Etherion.Core.Rng;
using Etherion.Parity;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Core.Tests.Basics
{
    public class RngTests
    {
        static int SeedOf(JToken t) { return unchecked((int)(long)t); }   // JS의 |0

        [Fact]
        public void Mulberry32_Seed7_FirstThree()
        {
            var r = new Mulberry32(7);
            Assert.Equal(0.011704753153026104, r.Next());
            Assert.Equal(0.06195825757458806, r.Next());
            Assert.Equal(0.97690763277933, r.Next());
        }

        [Fact]
        public void Rng_MatchesGolden()
        {
            var path = Path.Combine(RepoPaths.Root, "tools", "oracle", "golden", "smoke", "rng.jsonl");
            int m32 = 0, reflip = 0, hmac = 0;
            foreach (var line in File.ReadLines(path))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                JObject o;
                using (var jr = new JsonTextReader(new StringReader(line)) { FloatParseHandling = FloatParseHandling.Double })
                    o = JObject.Load(jr);
                var kind = (string)o["kind"];
                if (kind == "m32")
                {
                    var r = new Mulberry32(SeedOf(o["seed"]));
                    foreach (var e in (JArray)o["out"]) Assert.Equal((double)e, r.Next());
                    m32++;
                }
                else if (kind == "reflip")
                {
                    var got = Reflip.Rand(SeedOf(o["seed"]), (int)o["turn"], (int)o["n"], (int)o["uid"], (int)o["idx"]);
                    Assert.Equal((double)o["out"], got);
                    reflip++;
                }
                else if (kind == "hmac")
                {
                    var hex = (string)o["key"];
                    var key = new byte[hex.Length / 2];
                    for (int i = 0; i < key.Length; i++) key[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
                    var s = new HmacStream(key);
                    foreach (var e in (JArray)o["out"]) Assert.Equal((double)e, s.Next());
                    hmac++;
                }
                else Assert.Fail("모르는 kind: " + kind);
            }
            Assert.True(m32 > 0 && reflip > 0 && hmac > 0);
            Assert.Equal(15, m32); Assert.Equal(24, reflip); Assert.Equal(6, hmac);
        }
    }
}
