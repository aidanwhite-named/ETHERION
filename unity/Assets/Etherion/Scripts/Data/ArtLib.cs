using System.Collections.Generic;
using UnityEngine;

namespace Etherion.Client
{
    // 그림 찾기(3단계 Task 4). sync.py가 옮긴 Imported/Resources/Art 아래 — 경로는 원본(img/…) 기준 그대로, 확장자 없이.
    //   없으면 null(화면이 대신할 것을 고른다 — 카드 그림이 없으면 깃발 문장). 메인 스레드에서만(Resources.Load).
    public static class ArtLib
    {
        // view.js FRAME_GROUPS(VJ:99) — img/ui/frames/frame_<ID>_unit.jpg가 있는 단체
        public static readonly HashSet<string> FrameGroups = new HashSet<string> { "B1", "B2", "B3", "G1", "G2", "G3", "A1", "A2", "A3" };

        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

        static Sprite Load(string path)
        {
            Sprite s;
            if (cache.TryGetValue(path, out s)) return s;
            s = Resources.Load<Sprite>(path);
            cache[path] = s;
            return s;
        }

        // img/cards/<id>.jpg|png
        public static Sprite CardArt(string id) { return string.IsNullOrEmpty(id) ? null : Load("Art/cards/" + id); }

        // img/ui/emblem/<group>.png — 그림 없는 카드의 대신
        public static Sprite Emblem(string group) { return string.IsNullOrEmpty(group) ? null : Load("Art/ui/emblem/" + group); }

        // img/ui/frames/frame_<group>_unit.jpg — 유닛 카드 틀(FRAME_GROUPS에 없으면 null)
        public static Sprite Frame(string group) { return group != null && FrameGroups.Contains(group) ? Load("Art/ui/frames/frame_" + group + "_unit") : null; }

        // img/title/title_art_m.jpg — 6단계 Task 3 타이틀 그림(1920×1080)
        // 6단계 Task 13: 판 이모티콘(img/ui/emote → sync.py가 PNG로) — 0부터
        public static Sprite Emote(int i) { return i < 0 ? null : Load("Art/emote/emote_" + (i + 1).ToString("00")); }
        public static Sprite Title() { return Load("Art/title/title_art_m"); }
        // 카드 종류 그림표(유닛 투구 · 공격 칼 · 방어 방패 · 공용 칼+방패 · 계략 눈 · 아이템 보석) — Resources/Icons/kind_<type>
        public static Sprite Kind(string type) { return string.IsNullOrEmpty(type) ? null : Load("Icons/kind_" + type); }

        // img/ui/ 기준 상대 경로(확장자 · ?v= 있어도 됨), 예 "pyre/pyre_back.png"
        public static Sprite Ui(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            int q = path.IndexOf('?'); if (q >= 0) path = path.Substring(0, q);
            if (path.EndsWith(".png") || path.EndsWith(".jpg")) path = path.Substring(0, path.Length - 4);
            return Load("Art/ui/" + path);
        }

        // view.js:1048 — 폰 · 앱은 500×700 판
        public static Sprite CardBack(bool phone) { return Ui(phone ? "deck/card_back_m" : "deck/card_back"); }

        // relic-art.css:72-78 — 기본 battle_bg · 세 쪽 판 battle_bg_war · 폰 battle_bg_v2
        public static Sprite BattleBg(bool phone, bool war = false) { return Ui(war ? "battle/battle_bg_war" : phone ? "battle/battle_bg_v2" : "battle/battle_bg"); }

        // 카드 그림, 없으면 그 단체 문장
        public static Sprite CardArtOrEmblem(string id, string group) { return CardArt(id) ?? Emblem(group); }
    }
}
