using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;

namespace Etherion.Data
{
    /// <summary>
    /// StreamingAssets/Art · StreamingAssets/Audio · Resources/Fonts 에서
    /// 카드 일러스트, 프레임, 깃발 문장, 효과 그림, BGM/SFX, SDF 다국어 폰트를 즉시/캐시 로드한다.
    /// </summary>
    public static class EtherionAssets
    {
        private static readonly Dictionary<string, Sprite> SpriteCache = new();
        private static readonly Dictionary<string, Texture2D> TexCache = new();
        private static readonly Dictionary<string, AudioClip> AudioCache = new();

        private static TMP_FontAsset _fontTitle;
        private static TMP_FontAsset _fontPlaque;
        private static TMP_FontAsset _fontBody;
        private static TMP_FontAsset _fontLore;
        private static TMP_FontAsset _fontFallbackCjk;

        public static TMP_FontAsset FontTitle { get { EnsureFonts(); return _fontTitle; } }
        public static TMP_FontAsset FontPlaque { get { EnsureFonts(); return _fontPlaque; } }
        public static TMP_FontAsset FontBody { get { EnsureFonts(); return _fontBody; } }
        public static TMP_FontAsset FontLore { get { EnsureFonts(); return _fontLore; } }

        public static void EnsureFonts()
        {
            if (_fontBody != null) return;

            _fontFallbackCjk = CreateDynamicTmpFont("Fonts/NotoSansKR-Variable");
            var gowunBold = CreateDynamicTmpFont("Fonts/GowunBatang-Bold", _fontFallbackCjk);
            var gowunReg = CreateDynamicTmpFont("Fonts/GowunBatang-Regular", gowunBold, _fontFallbackCjk);
            var hahmlet = CreateDynamicTmpFont("Fonts/Hahmlet-Variable", gowunBold, _fontFallbackCjk);
            var songMyung = CreateDynamicTmpFont("Fonts/SongMyung-Regular", hahmlet, _fontFallbackCjk);
            var cinzelDeco = CreateDynamicTmpFont("Fonts/CinzelDecorative-Black", songMyung, hahmlet, _fontFallbackCjk);

            _fontBody = gowunReg ?? hahmlet ?? _fontFallbackCjk ?? TMP_Settings.defaultFontAsset;
            _fontPlaque = hahmlet ?? _fontBody;
            _fontLore = songMyung ?? _fontBody;
            _fontTitle = cinzelDeco ?? _fontPlaque;
        }

        private static TMP_FontAsset CreateDynamicTmpFont(string resourcePath, params TMP_FontAsset[] fallbacks)
        {
            var osFont = Resources.Load<Font>(resourcePath);
            if (osFont == null) return null;
            var tmp = TMP_FontAsset.CreateFontAsset(osFont, 44, 6, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic);
            tmp.name = Path.GetFileNameWithoutExtension(resourcePath) + "_SDF";
            if (fallbacks != null && fallbacks.Length > 0)
            {
                tmp.fallbackFontAssetTable = new List<TMP_FontAsset>();
                foreach (var fb in fallbacks)
                {
                    if (fb != null && !tmp.fallbackFontAssetTable.Contains(fb))
                        tmp.fallbackFontAssetTable.Add(fb);
                }
            }
            return tmp;
        }

        public static Texture2D LoadTexture(string relativeStreamingPath, bool linear = false)
        {
            if (string.IsNullOrEmpty(relativeStreamingPath)) return null;
            string clean = relativeStreamingPath.Split('?')[0].Replace('\\', '/');
            if (TexCache.TryGetValue(clean, out var cached) && cached != null) return cached;

            string full = Path.Combine(Application.streamingAssetsPath, clean);
            if (!File.Exists(full)) return null;

            byte[] bytes = File.ReadAllBytes(full);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, linear);
            if (!tex.LoadImage(bytes, false))
            {
                UnityEngine.Object.Destroy(tex);
                return null;
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.name = Path.GetFileNameWithoutExtension(clean);
            TexCache[clean] = tex;
            return tex;
        }

        public static Sprite LoadSprite(string relativeStreamingPath)
        {
            if (string.IsNullOrEmpty(relativeStreamingPath)) return null;
            string clean = relativeStreamingPath.Split('?')[0].Replace('\\', '/');
            if (SpriteCache.TryGetValue(clean, out var sp) && sp != null) return sp;

            var tex = LoadTexture(clean);
            if (tex == null) return null;

            sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            sp.name = tex.name;
            SpriteCache[clean] = sp;
            return sp;
        }

        public static Sprite LoadCardArt(CardDef card)
        {
            if (card == null) return null;
            if (!string.IsNullOrEmpty(card.art))
            {
                var sp = LoadSprite(card.art);
                if (sp != null) return sp;
            }
            if (!string.IsNullOrEmpty(card.baseId))
            {
                var baseCard = EtherionDB.Get(card.baseId);
                if (baseCard != null && !string.IsNullOrEmpty(baseCard.art))
                    return LoadSprite(baseCard.art);
            }
            return LoadSprite($"Art/cards/{card.id}.jpg") ?? LoadSprite($"Art/cards/{card.id}.png");
        }

        public static Sprite LoadCardFrame(string groupId)
        {
            return LoadSprite($"Art/ui/frames/frame_{groupId}_unit.jpg")
                ?? LoadSprite($"Art/ui/frames/frame_{groupId}_unit.png");
        }

        public static Sprite LoadGroupEmblem(string groupId)
            => LoadSprite($"Art/ui/emblem/{groupId}.png");

        public static Sprite LoadFactionEmblem(string factionId)
            => LoadSprite($"Art/ui/emblem/faction_{factionId}.png");

        public static Sprite LoadGroupBanner(string groupId)
            => LoadSprite($"Art/ui/banner/{groupId}.png");

        public static Sprite LoadGroupPip(string groupId)
            => LoadSprite($"Art/ui/pips/pip_{groupId}.png") ?? LoadSprite($"Art/ui/pips/{groupId}.png");

        public static Sprite LoadCardBack()
            => LoadSprite("Art/ui/deck/card_back.png") ?? LoadSprite("Art/ui/deck/card_back_plain.png");

        public static Sprite LoadEmote(string emoteName)
            => LoadSprite($"Art/ui/emote/{emoteName}.png") ?? LoadSprite($"Art/ui/emote/{emoteName}.webp");

        public static IEnumerator LoadAudioClipCoroutine(string relativeAudioPath, Action<AudioClip> onLoaded)
        {
            if (AudioCache.TryGetValue(relativeAudioPath, out var cached) && cached != null)
            {
                onLoaded?.Invoke(cached);
                yield break;
            }

            string fullBase = Path.Combine(Application.streamingAssetsPath, "Audio", relativeAudioPath);
            string chosen = null;
            AudioType audioType = AudioType.OGGVORBIS;

            if (File.Exists(fullBase + ".ogg")) { chosen = fullBase + ".ogg"; audioType = AudioType.OGGVORBIS; }
            else if (File.Exists(fullBase + ".mp3")) { chosen = fullBase + ".mp3"; audioType = AudioType.MPEG; }
            else if (File.Exists(fullBase + ".wav")) { chosen = fullBase + ".wav"; audioType = AudioType.WAV; }
            else if (File.Exists(fullBase))
            {
                chosen = fullBase;
                audioType = fullBase.EndsWith(".mp3") ? AudioType.MPEG : fullBase.EndsWith(".wav") ? AudioType.WAV : AudioType.OGGVORBIS;
            }

            if (chosen == null)
            {
                onLoaded?.Invoke(null);
                yield break;
            }

            string uri = "file://" + chosen;
            using var req = UnityWebRequestMultimedia.GetAudioClip(uri, audioType);
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success)
            {
                var clip = DownloadHandlerAudioClip.GetContent(req);
                clip.name = Path.GetFileNameWithoutExtension(chosen);
                AudioCache[relativeAudioPath] = clip;
                onLoaded?.Invoke(clip);
            }
            else
            {
                onLoaded?.Invoke(null);
            }
        }
    }
}
