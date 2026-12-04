using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 3단계 Task 9: 전투 기본 연출(combatFx 표의 줄마다 하나, 단순한 모양) — 카드 자리(왼쪽 위 좌표)를 BoardView에서 받아 움직인다.
    //   카드 위치는 매 프레임 Offset으로 겹쳐 놓는다(BoardView.Render가 제자리로 돌려도 다음 Tick에 다시).
    public sealed class Motions
    {
        readonly BoardView board;
        readonly RectTransform layer;
        readonly Tweens tw;
        // 카드 uid → 이번 프레임의 밀림 · 크기 · 흔들림
        readonly Dictionary<int, (Vector2 off, float scale)> pose = new Dictionary<int, (Vector2, float)>();
        readonly List<GameObject> spawned = new List<GameObject>();

        public Motions(BoardView board, Tweens tw)
        {
            this.board = board; this.tw = tw;
            layer = Gfx.Fill(Gfx.Node(board.OverLayer, "CombatFx"));
        }

        public void Clear()
        {
            pose.Clear();
            foreach (var g in spawned) if (g != null) Kill(g);
            spawned.Clear();
        }

        static void Kill(GameObject g) { if (Application.isPlaying) Object.Destroy(g); else Object.DestroyImmediate(g); }

        void Pose(int uid, Vector2 off, float scale) { pose[uid] = (off, scale); }

        // 매 프레임: 움직이는 카드를 제자리 + 밀림으로
        public void Apply()
        {
            foreach (var kv in pose)
            {
                Rect home;
                if (!board.HomeOf(kv.Key, out home)) continue;
                var s = kv.Value.scale;
                var c = home.center + kv.Value.off;
                board.MoveCard(kv.Key, c - home.size * s / 2, s);
            }
        }

        Vector2? Center(string key)
        {
            if (key == null) return null;
            int uid;
            Rect r;
            if (int.TryParse(key, out uid)) return board.HomeOf(uid, out r) ? r.center : (Vector2?)null;
            var L = board.Layout;
            if (key == "life" + board.Viewer) return L.lifeMe.center;
            if (key == "life" + (1 - board.Viewer)) return L.lifeOpp.center;
            if (key == "crys" + board.Viewer) return L.altarMe.center;
            if (key == "crys" + (1 - board.Viewer)) return L.altarOpp.center;
            return null;
        }

        // 공격 돌진: act가 대상 쪽으로 40% 나갔다가 돌아옴, at(0..1)에 맞음
        public void Lunge(int act, string target, float dur, float hitAt)
        {
            var a = Center(act.ToString()); var b = Center(target);
            if (a == null || b == null) return;
            var d = (b.Value - a.Value) * .42f;
            tw.Add(0, dur * .9f, k =>
            {
                float f = k < hitAt ? Tweens.EaseOut(k / Mathf.Max(.01f, hitAt)) : 1 - Tweens.EaseInOut((k - hitAt) / Mathf.Max(.01f, 1 - hitAt));
                Pose(act, d * f, 1 + .08f * f);
            }, () => pose.Remove(act));
        }

        // 맞음: 흔들림 + 번쩍(생명이면 더 크게)
        public void Hit(string target, float delay, int amount)
        {
            int uid;
            bool life = target != null && target.StartsWith("life", System.StringComparison.Ordinal);
            float mag = life ? 14 : 10;
            var c = Center(target);
            if (c != null) Flash(c.Value, delay, life ? 150 : 110, new Color(1, .35f, .3f, .55f));
            if (int.TryParse(target, out uid))
                tw.Add(delay, .32f, k => Pose(uid, new Vector2(Mathf.Sin(k * 40) * mag * (1 - k), 0), 1), () => pose.Remove(uid));
        }

        // 마법 공개: 1.5배로 커졌다 돌아옴
        public void Reveal(int uid, float dur)
        {
            tw.Add(0, dur, k => Pose(uid, Vector2.zero, 1 + .5f * Tweens.Bump(k)), () => pose.Remove(uid));
        }

        // 소환: 위에서 내려앉음
        public void Conjure(int uid, float dur)
        {
            tw.Add(0, dur * .6f, k => Pose(uid, new Vector2(0, -60 * (1 - Tweens.EaseOut(k))), 1.15f - .15f * k), () => pose.Remove(uid));
        }

        // 부서짐 · 불발: 이전 자리에 유령 카드(뒷면색 사각)가 작아지며 사라짐
        public void Shatter(Rect at, float delay, bool gray)
        {
            var im = Gfx.Image(layer, "Shard", Gfx.Rounded(), gray ? new Color(.5f, .5f, .5f, .8f) : new Color(1f, .55f, .3f, .85f));
            spawned.Add(im.gameObject);
            Gfx.Place(im.rectTransform, at);
            im.rectTransform.pivot = new Vector2(.5f, .5f); im.rectTransform.anchoredPosition = new Vector2(at.center.x, -at.center.y);
            im.gameObject.SetActive(false);
            tw.Add(delay, .45f, k =>
            {
                im.gameObject.SetActive(true);
                im.rectTransform.localScale = Vector3.one * (1 + .2f * k);
                im.rectTransform.localRotation = Quaternion.Euler(0, 0, 8 * k);
                var c = im.color; c.a = .85f * (1 - k); im.color = c;
            }, () => Kill(im.gameObject));
        }

        void Flash(Vector2 c, float delay, float size, Color col)
        {
            var im = Gfx.Image(layer, "Flash", Gfx.Circle(), col);
            spawned.Add(im.gameObject);
            Gfx.Center(im.rectTransform, c.x, c.y, size, size);
            im.gameObject.SetActive(false);
            tw.Add(delay, .28f, k =>
            {
                im.gameObject.SetActive(true);
                im.rectTransform.localScale = Vector3.one * (.6f + .8f * k);
                var cc = col; cc.a = col.a * (1 - k); im.color = cc;
            }, () => Kill(im.gameObject));
        }

        // 떠오르는 글: 대상 위에서 솟아 사라짐(1.1초)
        public void Float(FloatItem f, float delay)
        {
            var c = Center(f.target);
            if (c == null) return;
            var kind = FloatText.KindOf(f);
            float size = 22; Color col = Theme.Ink; bool plate = false;
            switch (kind)
            {
                case FloatKind.Damage: size = 26 + Mathf.Min(8, FloatText.Amount(f.text)) * 3; col = new Color32(0xff, 0x4d, 0x3f, 0xff); break;
                case FloatKind.Heal: col = Theme.Good; break;
                case FloatKind.Buff: col = Theme.GoldHi; break;
                case FloatKind.Debuff: col = new Color32(0xc9, 0x8b, 0xff, 0xff); break;
                case FloatKind.CoinUp: col = Theme.CoinUp; size = 20; break;
                case FloatKind.CoinDown: col = Theme.CoinDown; size = 20; break;
                case FloatKind.Plate: plate = true; size = 16; break;
            }
            var root = Gfx.Node(layer, "Float");
            spawned.Add(root.gameObject);
            Image bg = null;
            if (plate) bg = Gfx.Image(root, "Plate", Gfx.Rounded(), new Color(.06f, .05f, .04f, .9f));
            var t = Gfx.Text(root, "T", plate ? Theme.Body : Theme.Number, size, col, TextAlignmentOptions.Center);
            t.text = f.text; t.fontStyle = FontStyles.Bold;
            t.outlineWidth = plate ? 0 : .18f; t.outlineColor = new Color32(0, 0, 0, 200);
            var w = t.GetPreferredValues(f.text).x + 24;
            float y0 = c.Value.y - 30 + (f.row ?? 0) * 24;
            Gfx.Place(root, new Rect(c.Value.x - w / 2, y0, w, size + 12));
            Gfx.Fill(t.rectTransform); if (bg != null) Gfx.Fill(bg.rectTransform);
            root.gameObject.SetActive(false);
            tw.Add(delay, 1.1f, k =>
            {
                root.gameObject.SetActive(true);
                root.anchoredPosition = new Vector2(c.Value.x - w / 2, -(y0 - 44 * Tweens.EaseOut(k)));
                float a = k < .7f ? 1 : 1 - (k - .7f) / .3f;
                t.alpha = a; if (bg != null) { var cc = bg.color; cc.a = .9f * a; bg.color = cc; }
                root.localScale = Vector3.one * (k < .12f ? .6f + .4f * k / .12f : 1);
            }, () => Kill(root.gameObject));
        }
    }
}
