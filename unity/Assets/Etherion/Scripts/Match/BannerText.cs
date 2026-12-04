using Etherion.Core.State;

namespace Etherion.Client
{
    // 3단계 Task 8: 단계 띠 글(bannerFor GJ:1508, 순수). 컴퓨터 대전 기준(사람 = viewer).
    //   kind: "me"(내 준비) · "foe"(상대 차례) · "combat" · "coin"(선공/후공). icon: "atk" · "def" · null(칼 · 방패 그림)
    public struct Banner
    {
        public string title, sub, kind, icon;
        public float hold;   // 띠 길이 배수(준비 띠 3)
        public override string ToString() { return title + " | " + sub + " | " + kind + (icon != null ? " | " + icon : ""); }
    }

    public static class BannerText
    {
        public static int RoundOf(int turn) { return (turn + 1) / 2; }   // roundOf GJ:103 = ceil(turn/2)

        static string GroupName(Match m, Player p)
        {
            var G = m.D.T.GROUPS;
            return p.group != null && G != null && G.ContainsKey(p.group) ? G[p.group].name : null;
        }

        // 지금 단계의 띠. 띠가 없는 단계(over 등)는 null
        public static Banner? For(Match m, int viewer)
        {
            var A = m.players[m.attacker]; var D = m.players[1 - m.attacker];
            int pi = m.phase == "atkPrep" ? m.attacker : m.phase == "defPrep" ? 1 - m.attacker : -1;
            if (pi >= 0 && pi != viewer)
                return new Banner { title = m.phase == "atkPrep" ? "라운드 " + RoundOf(m.turn) + " · 상대 차례" : "상대 차례", sub = m.players[pi].name + "이(가) 준비하고 있습니다", kind = "foe", hold = 3 };
            if (m.phase == "atkPrep" || m.phase == "defPrep")
            {
                var p = m.phase == "atkPrep" ? A : D; var g = GroupName(m, p);
                return new Banner { title = "ROUND " + RoundOf(m.turn), sub = p.name + (g != null ? " · " + g : ""), kind = "me", icon = m.phase == "atkPrep" ? "atk" : "def", hold = 3 };
            }
            if (m.phase == "combat") return new Banner { title = "전투", sub = A.name + " → " + D.name, kind = "combat", hold = 1 };
            return null;
        }

        // 멀리건 뒤 선공/후공 띠(loop GJ:967-970)
        public static Banner First(Match m, int viewer)
        {
            return new Banner { title = m.attacker == viewer ? "선공" : "후공", sub = "동전 던지기 결과: " + m.players[m.attacker].name + "이(가) 먼저 공격합니다", kind = "coin", hold = 1 };
        }
    }
}
