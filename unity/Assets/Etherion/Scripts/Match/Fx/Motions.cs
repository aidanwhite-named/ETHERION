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

        // ── 4단계 Task 4: 공격 · 방어 ──
        FxKit Kit { get { return board.Fx; } }
        public bool Rich { get { return Kit != null && Kit.On; } }

        public struct Blow
        {
            public float rank;      // 친 카드 등급
            public Color tint, ec;  // 등급 빛 · 원소색
            public int amount;      // 대상이 받은 피해
            public bool big, guard, counter;
            public Sprite item;     // 던진 아이템 그림(투척)
        }

        public enum BlowKind { Melee, Throw, Shoot }

        float SizeOf(string key)
        {
            int uid; Rect r;
            if (int.TryParse(key, out uid) && board.HomeOf(uid, out r)) return r.width;
            var L = board.Layout; return L.lifeMe.width > 0 ? L.lifeMe.width : 90;
        }

        // 공격 한 번: 움츠림 → 잔상 꼬리를 끌며 박힘(strikeK) → 박힌 채 잠깐 → 돌아옴. 맞는 때에 맞음 연출 전부.
        public void Attack(int act, string target, float dur, float strikeK, BlowKind kind, Blow b)
        {
            var a0 = Center(act.ToString()); var t0 = Center(target);
            if (a0 == null || t0 == null) return;
            Vector2 a = a0.Value, t = t0.Value, d = t - a, dir = d.sqrMagnitude > 1 ? d.normalized : Vector2.up;
            float strike = dur * strikeK, wind = Mathf.Max(.02f, strike * .4f);
            switch (kind)
            {
                case BlowKind.Melee:
                    {
                        float reach = b.counter ? .28f : .46f;   // 반격은 짧게 되받아치는 동작(공격과 구분 — 사용자: "두 번 공격하는 것 같다")
                        tw.Add(0, dur * .92f, k =>
                        {
                            float tt = k * dur * .92f, f, s = 1;
                            if (tt < wind) { float e = Tweens.EaseOut(tt / wind); f = -.09f * e; s = 1 + .06f * e; }
                            else if (tt < strike) { float e = (tt - wind) / Mathf.Max(.001f, strike - wind); e *= e; f = Mathf.Lerp(-.09f, reach, e); s = 1.06f - .02f * e; }
                            else if (tt < strike + dur * .12f) { f = reach - .03f * (tt - strike) / (dur * .12f); s = 1.04f; }
                            else { float e = Tweens.EaseInOut((tt - strike - dur * .12f) / Mathf.Max(.001f, dur * .92f - strike - dur * .12f)); f = (reach - .03f) * (1 - e); s = 1.04f - .04f * e; }
                            Pose(act, d * f, s);
                        }, () => pose.Remove(act));
                        AttackFx.Trail(Kit, a - d * .09f, a + d * reach, SizeOf(act.ToString()) * .55f, b.tint, wind, strike - wind + .12f);
                        AttackFx.Slash(Kit, t, dir, SizeOf(target), b.rank, b.counter ? Theme.GoldHi : b.tint, strike);
                        break;
                    }
                case BlowKind.Throw:
                    {
                        tw.Add(0, dur * .5f, k => Pose(act, new Vector2(0, -16 * Tweens.Bump(k)) - dir * 6 * Tweens.Bump(k), 1 + .05f * Tweens.Bump(k)), () => pose.Remove(act));
                        float travel = Mathf.Max(.08f, strike - wind);
                        if (Kit != null && Kit.On)
                        {
                            Texture tex = b.item != null ? b.item.texture : (Texture)FxTex.Get(FxShape.Shard);
                            var uv = new Rect(0, 0, 1, 1);
                            if (b.item != null) { var tr = b.item.textureRect; uv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height); }
                            float sz = SizeOf(act.ToString()) * .45f;
                            Kit.Piece(tex, uv, a, new Vector2(sz, sz * 1.25f), d / travel, 900 * (dir.x >= 0 ? -1 : 1), travel + .02f, wind, b.item != null ? Color.white : b.tint, 0);
                            AttackFx.Trail(Kit, a, t, sz * .6f, b.tint, wind, travel + .1f);
                        }
                        break;
                    }
                case BlowKind.Shoot:
                    tw.Add(0, dur * .4f, k => Pose(act, -dir * 10 * Tweens.Bump(Mathf.Clamp01((k * dur * .4f - strike + .04f) / .12f)), 1), () => pose.Remove(act));
                    AttackFx.Shot(Kit, a, t, b.ec, Mathf.Max(0, strike - .03f));
                    break;
            }
            Strike(target, t, dir, strike, b, kind == BlowKind.Melee);
        }

        // 맞는 순간(공격 · 반격 · 투척 · 사격 공통): 맞음 연출 · 넉백 · 줄 흔들림 · 히트 스톱 · (센 타격) 임팩트 프레임
        void Strike(string target, Vector2 t, Vector2 dir, float at, Blow b, bool melee)
        {
            bool life = target.StartsWith("life", System.StringComparison.Ordinal);
            float size = SizeOf(target);
            AttackFx.Impact(Kit, t, dir, size, b.amount, b.rank, b.ec, b.big || life, at);
            if (b.guard) AttackFx.Guard(Kit, t, dir, size, at);
            if (b.counter) AttackFx.Counter(Kit, t, size, at + .02f);
            if (life) AttackFx.Life(Kit, t, size, b.amount, at);
            Knock(target, dir, at, b.amount);
            ShakeRow(target, at, 2 + Mathf.Min(4, b.amount));
            float stop = .055f + (b.big || life ? .035f : 0) + .01f * Mathf.Min(4, b.amount);
            tw.At(at, () => { if (Kit != null) Kit.HitStop(stop); });
            if (b.big || life) ImpactFrame(at, life ? .32f : .22f);
        }

        public void Chain(string from, string to, Color ec, float at) { var a = Center(from); var b = Center(to); if (a != null && b != null) AttackFx.Chain(Kit, a.Value, b.Value, ec, at); }
        public void Pierce(string from, string to, Color ec, float at) { var a = Center(from); var b = Center(to); if (a != null && b != null) AttackFx.Pierce(Kit, a.Value, b.Value, ec, at); }

        // 넉백: 친 방향으로 밀렸다(피해만큼) 돌아온다 + 잔떨림
        public void Knock(string target, Vector2 dir, float delay, int amount)
        {
            int uid;
            if (!int.TryParse(target, out uid)) return;
            float push = 10 + Mathf.Min(8, amount) * 2.2f;
            tw.Add(delay, .34f, k =>
            {
                float back = k < .18f ? Tweens.EaseOut(k / .18f) : 1 - Tweens.EaseInOut((k - .18f) / .82f);
                var jitter = new Vector2(Mathf.Sin(k * 70) * 3 * (1 - k), 0);
                Pose(uid, dir * push * back + jitter, 1 - .04f * back);
            }, () => pose.Remove(uid));
        }

        // 맞은 줄만 흔든다(2.9 — 화면 전체는 흔들지 않음)
        public void ShakeRow(string target, float delay, float mag)
        {
            Vector2? c = Center(target);
            if (c == null) return;
            float y = c.Value.y; int tu; int.TryParse(target, out tu);
            var row = new List<int>();
            foreach (var kv in board.Cards) { Rect r; if (kv.Key != tu && board.HomeOf(kv.Key, out r) && Mathf.Abs(r.center.y - y) < r.height * .4f) row.Add(kv.Key); }
            foreach (var u in row)
            {
                int uu = u; float ph = Random.Range(0, 6.28f);
                tw.Add(delay, .22f, k => { if (!pose.ContainsKey(uu) || pose[uu].scale == 1) Pose(uu, new Vector2(Mathf.Sin(k * 60 + ph), Mathf.Cos(k * 47 + ph)) * mag * (1 - k), 1); }, () => pose.Remove(uu));
            }
        }

        // 임팩트 프레임: 한두 프레임 흰빛 → 어두움(판 전체에 얇게)
        public void ImpactFrame(float delay, float strength)
        {
            if (Kit == null || !Kit.On) return;
            var im = Gfx.Image(layer, "ImpactFrame", null, new Color(1, 1, 1, 0));
            im.raycastTarget = false; Gfx.Fill(im.rectTransform);
            spawned.Add(im.gameObject);
            tw.Add(delay, .16f, k =>
            {
                if (k < .3f) im.color = new Color(1, .97f, .9f, strength * (1 - k / .3f));
                else im.color = new Color(0, 0, .02f, strength * .9f * (1 - (k - .3f) / .7f));
            }, () => Kill(im.gameObject));
        }

        // 맞음: 흔들림 + 번쩍(생명이면 더 크게)
        public void Hit(string target, float delay, int amount)
        {
            if (Rich && target != null)
            {
                var cc = Center(target);
                if (cc == null) return;
                bool lf = target.StartsWith("life", System.StringComparison.Ordinal);
                var dir = cc.Value.y < board.Layout.canvas.y / 2 ? new Vector2(0, -1) : new Vector2(0, 1);   // 위쪽 줄은 위로, 아래쪽 줄은 아래로 밀림
                AttackFx.Impact(Kit, cc.Value, dir, SizeOf(target), amount, 1, new Color(1, .4f, .32f, 1), lf || amount >= 5, delay);
                if (lf) AttackFx.Life(Kit, cc.Value, SizeOf(target), amount, delay);
                Knock(target, dir, delay, amount);
                return;
            }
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

        // 4단계 Task 5: 마법 — 공개(룬 고리 · 빨려 듦)에서 시전 자리 · 원소를 기억해, 이어지는 시전 걸음의 대상마다 원소 연출
        Vector2? castFrom; string castEl; float castRank = 1;
        readonly HashSet<string> spellSeen = new HashSet<string>();

        public void Cast(int uid, string el, float rank, float dur)
        {
            Rect r; castEl = el; castRank = rank; castFrom = null; spellSeen.Clear();
            if (board.HomeOf(uid, out r)) { castFrom = r.center; if (Rich) SpellFx.Reveal(Kit, r, el, rank, dur); }
            Reveal(uid, dur);
        }

        public void EndCast() { castFrom = null; castEl = null; spellSeen.Clear(); }

        Rect? RectOf(string key)
        {
            int uid; Rect r;
            if (int.TryParse(key, out uid)) return board.HomeOf(uid, out r) ? r : (Rect?)null;
            var c = Center(key); if (c == null) return null;
            var L = board.Layout; var sz = L.lifeMe.size.x > 0 ? L.lifeMe.size : new Vector2(90, 90);
            return new Rect(c.Value - sz / 2, sz);
        }

        // 시전 걸음의 글 하나(대상 · 종류 · 맞는 때). 대상 · 종류마다 한 번만(약화 단계 여럿이어도)
        public void SpellOn(string target, SpellKind kind, float at, int amount)
        {
            if (!Rich || target == null || kind == SpellKind.Other) return;
            if (!spellSeen.Add(target + "|" + kind)) return;
            var rr = RectOf(target); if (rr == null) return;
            var r = rr.Value; string el = castEl ?? "light";
            switch (kind)
            {
                case SpellKind.Damage:
                    {
                        var from = castFrom ?? new Vector2(board.Layout.canvas.x / 2, r.center.y < board.Layout.canvas.y / 2 ? board.Layout.canvas.y : 0);
                        SpellFx.Bolt(Kit, from, r.center, el, at, r.width * (.8f + castRank * .06f));
                        SpellFx.Burst(Kit, r.center, el, r.width, amount, at);
                        break;
                    }
                case SpellKind.Buff: SpellFx.Buff(Kit, r, el, at); break;
                case SpellKind.Debuff: SpellFx.Debuff(Kit, r, at); break;
                case SpellKind.Heal: SpellFx.Heal(Kit, r, at); break;
                case SpellKind.Shield: SpellFx.Shield(Kit, r, at); break;
            }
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
                case FloatKind.Damage: size = (Rich ? 34 : 26) + Mathf.Min(8, FloatText.Amount(f.text)) * (Rich ? 5 : 3); col = new Color32(0xff, 0x4d, 0x3f, 0xff); break;
                case FloatKind.Heal: col = Theme.Good; break;
                case FloatKind.Buff: col = Theme.GoldHi; break;
                case FloatKind.Debuff: col = new Color32(0xc9, 0x8b, 0xff, 0xff); break;
                case FloatKind.CoinUp: col = Theme.CoinUp; size = 20; break;
                case FloatKind.CoinDown: col = Theme.CoinDown; size = 20; break;
                case FloatKind.Plate: plate = true; size = 16; break;
            }
            bool pop = kind == FloatKind.Damage && Rich;
            var root = Gfx.Node(layer, "Float");
            spawned.Add(root.gameObject);
            Image bg = null;
            if (plate) bg = Gfx.Image(root, "Plate", Gfx.Rounded(), new Color(.06f, .05f, .04f, .9f));
            var t = Gfx.Text(root, "T", plate ? Theme.Body : Theme.Number, size, col, TextAlignmentOptions.Center);
            t.text = f.text; t.fontStyle = FontStyles.Bold;
            t.outlineWidth = plate ? 0 : pop ? .26f : .18f; t.outlineColor = pop ? new Color32(40, 0, 0, 230) : new Color32(0, 0, 0, 200);
            var w = t.Pref(f.text).x + 24;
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
                if (pop) root.localScale = Vector3.one * (k < .1f ? 1.9f - .9f * Tweens.EaseOut(k / .1f) : 1) + new Vector3(k < .25f ? Mathf.Sin(k * 90) * .04f * (1 - k * 4) : 0, 0, 0);
                else root.localScale = Vector3.one * (k < .12f ? .6f + .4f * k / .12f : 1);
            }, () => Kill(root.gameObject));
            // 4단계: 피해 숫자는 크게 찍히고(1.9배 → 1) 뒤에 붉은 번짐
            if (pop && Kit != null) { Kit.Glow(new Vector2(c.Value.x, y0 + size * .5f), new Color(1, .25f, .2f, .55f), size * 1.2f, size * 2.6f, .4f, delay); }
        }
    }
}
