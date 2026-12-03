using System;
using System.Text;
using System.Text.RegularExpressions;
using Etherion.Server.Json;

namespace Etherion.Server.Features.Bots
{
    // server/bots/names.js (2026-12-01) — 사람이 지은 것 같은 닉네임 · 방 제목 · 짧은 말.
    //   지킬 것: 눈에 띄는 규칙이 없게. 번호 · 같은 꼬리말 · 같은 길이 · 같은 틀이 되풀이되지 않도록 여러 틀에서 고르고 조각을 섞는다.
    //   r은 0~1 난수 함수. 판 결과와 상관없는 꾸밈이라 아무 난수나 써도 된다. 낱말 목록은 names.js와 글자 하나까지 같다.
    public static class BotNames
    {
        static string Pick(string[] a, Func<double> r) { return a[(int)Math.Floor(r() * a.Length)]; }
        static bool Chance(double p, Func<double> r) { return r() < p; }

        // ---------- 닉네임 ----------
        static readonly string[] KO_NOUN =
        {
            "고양이", "달빛", "새벽", "별빛", "겨울", "바람", "여우", "늑대", "감자", "고구마", "라떼", "모카", "초코", "딸기", "복숭아", "구름", "하늘", "은하", "단풍", "눈송이", "파도", "호랑이", "너구리", "펭귄", "수달", "곰돌이",
            "토끼", "부엉이", "까마귀", "참새", "고래", "해파리", "소금빵", "붕어빵", "호떡", "만두", "김밥", "떡볶이", "녹차", "레몬", "자몽", "귤", "체리", "망고", "보리", "콩떡", "연필", "지우개", "안개", "노을", "벚꽃", "장미", "민트",
            "솜사탕", "젤리", "마카롱", "도토리", "다람쥐", "고슴도치", "치즈", "버터", "꿀벌", "반딧불", "용", "기사", "마법사", "검객", "궁수", "방랑자", "나그네", "수호자", "그림자", "칼날", "불꽃", "번개", "얼음", "서리", "폭풍", "심연",
            "황혼", "여명"
        };
        static readonly string[] KO_ADJ =
        {
            "졸린", "배고픈", "작은", "푸른", "하얀", "검은", "붉은", "조용한", "느린", "빠른", "용감한", "수상한", "귀여운", "말랑한", "차가운", "따뜻한", "행복한", "심심한", "떠도는", "잠든", "외로운", "반짝이는", "어설픈", "엉뚱한", "소심한",
            "무서운", "착한", "신난", "멍때리는", "전설의", "초보", "늦잠자는"
        };
        static readonly string[] KO_GIVEN =
        {
            "민준", "서연", "지호", "하린", "도윤", "수아", "예준", "지유", "시우", "하윤", "주원", "서윤", "건우", "채원", "우진", "지민", "현우", "유나", "태윤", "다은", "승현", "소율", "재원", "나연", "준서", "윤아", "하준", "가은",
            "은우", "세아", "정우", "연우", "민서", "동현", "혜원", "성민", "지훈", "수빈", "태현", "아린"
        };
        static readonly string[] KO_SOLO =
        {
            "하루", "단비", "보람", "여름", "가을", "나비", "새솔", "누리", "한별", "소망", "다솜", "이슬", "봄비", "온새미", "미리내", "아라", "초롱", "라온", "해솔", "가람"
        };
        static readonly string[] EN_WORD =
        {
            "night", "moon", "sun", "star", "frost", "ash", "ember", "storm", "rain", "mint", "choco", "lemon", "pixel", "byte", "nova", "luna", "sora", "haru", "rin", "neko",
            "kuma", "fox", "wolf", "raven", "owl", "crow", "tiger", "panda", "otter", "mango", "peach", "zero", "echo", "drift", "rune", "sage", "knight", "rogue", "blade",
            "spark", "void", "dusk", "dawn", "frog", "toast", "bean", "kiwi", "plum", "salt", "ink", "wave", "cloud", "leaf", "pine", "maple", "ghost", "lazy", "sleepy", "tiny",
            "blue", "red", "grey", "silver", "lucky"
        };
        static readonly string[] EN_NAME =
        {
            "Kairos", "Lumen", "Aria", "Theo", "Nyx", "Orion", "Selene", "Rhea", "Felix", "Iris", "Juno", "Silas", "Mira", "Elio", "Vera", "Cyan", "Noel", "Asher", "Lyra", "Ezra",
            "Kai", "Remi", "Yuna", "Leon", "Ivy", "Hugo", "Nora", "Zane", "Cleo", "Arin"
        };
        static readonly string[] ROMAN =
        {
            "minjun", "seoyeon", "jiho", "harin", "doyun", "sua", "jimin", "hyun", "taeyun", "dain", "junseo", "yuna", "hajun", "seah", "jungwoo", "minseo", "donghyun", "sungmin",
            "jihoon", "subin"
        };
        static readonly string[] KO_SUFFIX_RARE =
        {
            "이", "쓰", "링", "짱", "냥", "몬", "군", "양"
        };
        static readonly string[] JAMO =
        {
            "ㅇㅅㅇ", "ㅎㅅㅎ", "ㅋㅋㅋ", "ㅇㅂㅇ", "ㅁㅅㅁ", "ㅇㅁㅇ"
        };
        static readonly string[] TITLE_BARE =
        {
            "한판 ㄱㄱ", "ㄱㄱ", "아무나", "아무나 와요", "빠른 대전", "한 판만", "드루와", "초보만", "초보 환영", "고수 환영", "심심하다", "덱 테스트", "연습 상대 구해요", "진지하게 한판", "가볍게 한판", "즐겜", "즐겜해요", "매너겜", "들어오세요", "1판",
            "놀아줘요", "새벽반", "점심 한판", "퇴근하고 한판", "자기 전에 한판", "오늘 첫판", "대전 구함", "상대 구합니다", "같이 해요", "덱 짰는데 봐주세요", "새 덱 시험", "연승중", "연패중 살려줘", "복수전", "하수입니다", "적당히 해요", "천천히 둬요",
            "빨리 둘게요", "누구든", "ㄱㄱㄱ", "레츠고", "gogo", "1v1", "gg", "come", "anyone?", "quick game", "아 심심해", "잠깐 한판", "한 판 더", "도전 받습니다", "실력 키우는 중", "등급 올리는 중", "점수 올려요",
            "아직 배우는 중", "룰 아직 헷갈림"
        };
        static readonly string[] TITLE_TAIL =
        {
            "", "", "", "", "", "~", "!", "!!", "ㅋㅋ", "ㅎㅎ", "..", "...", " ㄱ", "?", " 요", " ㅠ"
        };
        static readonly string[] HELLO =
        {
            "ㅎㅇ", "안녕하세요", "하이", "ㅎㅇㅎㅇ", "반가워요", "hi", "잘 부탁해요", "ㅇㅇ ㄱㄱ", "안녕하세요~"
        };
        static readonly string[] GG =
        {
            "gg", "ㅈㅈ", "GG", "gg~", "수고하셨어요", "잘했어요", "ㄱㅅ", "재밌었어요", "아깝다", "ㅋㅋ gg"
        };
        static readonly string[] AGAIN =
        {
            "한판 더?", "한판 더 ㄱ?", "또 해요?", "한번 더", "ㄱㄱ 한판더"
        };
        static readonly string[] BYE =
        {
            "가볼게요", "ㅂㅂ", "수고요", "이만", "다음에 또"
        };

        static string Digits(Func<double> r)
        {
            double k = r();
            if (k < 0.30) return ((int)Math.Floor(r() * 10)).ToString();
            if (k < 0.62) return (10 + (int)Math.Floor(r() * 90)).ToString();
            if (k < 0.82) { var s = (80 + (int)Math.Floor(r() * 26)).ToString(); return s.Substring(s.Length - 2); }   // 태어난 해 같은 두 자리
            if (k < 0.92) { int a = (int)Math.Floor(r() * 12) + 1; int b = (int)Math.Floor(r() * 28) + 1; return a.ToString().PadLeft(2, '0') + b.ToString().PadLeft(2, '0'); }
            return (100 + (int)Math.Floor(r() * 900)).ToString();
        }
        static string Cap(string s) { return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }

        static readonly (int w, Func<Func<double>, string> f)[] NickForms =
        {
            (6, r => Pick(KO_ADJ, r) + Pick(KO_NOUN, r)),
            (5, r => Pick(KO_NOUN, r) + Pick(KO_NOUN, r)),
            (4, r => Pick(KO_NOUN, r)),
            (3, r => Pick(KO_NOUN, r) + Digits(r)),
            (3, r => Pick(KO_SOLO, r)),
            (2, r => Pick(KO_GIVEN, r) + (Chance(0.5, r) ? Pick(KO_SUFFIX_RARE, r) : Digits(r))),
            (2, r => Pick(KO_NOUN, r) + Pick(KO_SUFFIX_RARE, r)),
            (2, r => Pick(KO_NOUN, r) + " " + Pick(KO_NOUN, r)),
            (1, r => Pick(KO_NOUN, r) + "의 " + Pick(KO_NOUN, r)),
            (4, r => Pick(EN_WORD, r) + Pick(EN_WORD, r)),
            (3, r => Pick(EN_WORD, r) + (Chance(0.5, r) ? "_" : "") + Digits(r)),
            (3, r => Pick(EN_NAME, r)),
            (2, r => Pick(EN_NAME, r) + Digits(r)),
            (2, r => Cap(Pick(EN_WORD, r)) + Cap(Pick(EN_WORD, r))),
            (2, r => Pick(ROMAN, r) + (Chance(0.6, r) ? Digits(r) : "")),
            (1, r => Pick(ROMAN, r) + "_" + Pick(EN_WORD, r)),
            (1, r => Pick(EN_WORD, r) + "." + Pick(EN_WORD, r)),
            (1, r => Pick(EN_WORD, r).ToUpperInvariant()),
            (1, r => Pick(JAMO, r)),
            (1, r => Pick(KO_GIVEN, r).Substring(0, 1) + Pick(EN_WORD, r)),
        };

        static string Weighted((int w, Func<Func<double>, string> f)[] forms, Func<double> r)
        {
            int sum = 0; foreach (var f in forms) sum += f.w;
            double x = r() * sum;
            foreach (var f in forms) { x -= f.w; if (x <= 0) return f.f(r); }
            return forms[forms.Length - 1].f(r);
        }

        static readonly Regex Reserved = new Regex("^(손님|필멸자|admin)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // nickname(taken, rnd): taken(이름) → 이미 있으면 true. 2~16자 · 쓸 수 있는 글자(server.js NAME_RE) · 겹치지 않음. 200번 안에 못 찾으면 null
        public static string Nickname(Func<string, bool> taken, Func<double> r)
        {
            for (int k = 0; k < 200; k++)
            {
                string s = JsValue.Trim(Weighted(NickForms, r));
                if (s.Length < 2 || s.Length > 16 || !Etherion.Server.Features.Names.NameOk(s) || Reserved.IsMatch(s)) continue;
                if (taken(s)) continue;
                return s;
            }
            return null;
        }

        // ---------- 방 제목 ----------
        static readonly string[] AsciiTail = { "", "!", "?", "~", " :)", "!!" };
        static readonly Func<Func<double>, string, string>[] FlagForms =
        {
            (r, f) => f + " 덱 " + Pick(new[] { "테스트", "연습", "시험중", "써봄", "처음 써봐요" }, r),
            (r, f) => f + Pick(new[] { "로 한판", " 하실분", " 상대 구함", " 쓰는 중" }, r),
            (r, f) => Pick(new[] { "오늘은", "요즘", "이번엔" }, r) + " " + f,
        };
        static readonly Regex Printable = new Regex("^[\\x20-\\x7e]+\\z", RegexOptions.CultureInvariant);
        static readonly Regex Spaces = new Regex("[\\t\\n\\v\\f\\r \\u00a0\\u1680\\u2000-\\u200a\\u2028\\u2029\\u202f\\u205f\\u3000\\ufeff]+", RegexOptions.CultureInvariant);

        // roomTitle(flagName, rnd): flagName = 내 깃발 이름(가끔 제목에 쓴다). 빈 글("")이면 서버가 "이름의 방"으로 붙인다 — 사람도 비워 두는 일이 많다
        public static string RoomTitle(string flagName, Func<double> r)
        {
            double k = r();
            if (k < 0.14) return "";
            string s;
            if (k < 0.24 && !string.IsNullOrEmpty(flagName)) s = FlagForms[(int)Math.Floor(r() * FlagForms.Length)](r, flagName);
            else { string b = Pick(TITLE_BARE, r); s = b + (Chance(0.35, r) ? Pick(Printable.IsMatch(b) ? AsciiTail : TITLE_TAIL, r) : ""); }
            if (Chance(0.06, r)) s = Spaces.Replace(s, "");
            return s.Length > 24 ? s.Substring(0, 24) : s;
        }

        // ---------- 짧은 말 (드물게) ----------
        public static string Say(string kind, Func<double> r)
        {
            var a = kind == "gg" ? GG : kind == "again" ? AGAIN : kind == "bye" ? BYE : HELLO;
            return Pick(a, r);
        }
    }
}
