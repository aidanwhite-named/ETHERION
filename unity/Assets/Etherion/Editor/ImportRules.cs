using UnityEditor;

namespace Etherion.EditorTools
{
    // sync.py가 옮긴 재료(Imported/Resources)의 가져오기 설정(3단계 Task 4). 손으로 고치지 않는 폴더라 설정도 코드로 정한다.
    //   그림: Sprite(Single) · 밉맵 끔 · 카드 그림 최대 1024 · 그 밖 최대 2048 · 폰은 ASTC 6×6.
    //   효과음: Vorbis 0.6 · 불러올 때 풀기(짧고 자주 튼다). 음악: Vorbis 0.7 · 스트리밍.
    public sealed class ImportRules : AssetPostprocessor
    {
        const string Root = "Assets/Etherion/Imported/Resources/";

        void OnPreprocessTexture()
        {
            // 작은 그림표(Resources/Icons — 카드 종류: 웹 view.js의 SVG를 128px PNG로): 작게 그려도 곱게 밉맵 · 압축 없음
            if (assetPath.StartsWith("Assets/Etherion/Resources/Icons/"))
            {
                var ti = (TextureImporter)assetImporter;
                ti.textureType = TextureImporterType.Sprite; ti.spriteImportMode = SpriteImportMode.Single;
                ti.mipmapEnabled = true; ti.alphaIsTransparency = true; ti.textureCompression = TextureImporterCompression.Uncompressed;
                return;
            }
            if (!assetPath.StartsWith(Root + "Art/")) return;
            var t = (TextureImporter)assetImporter;
            t.textureType = TextureImporterType.Sprite;
            t.spriteImportMode = SpriteImportMode.Single;
            t.mipmapEnabled = false;
            t.alphaIsTransparency = assetPath.EndsWith(".png");
            t.maxTextureSize = assetPath.StartsWith(Root + "Art/cards/") ? 1024 : 2048;
            t.textureCompression = TextureImporterCompression.Compressed;
            t.npotScale = TextureImporterNPOTScale.None;
            // 폰: ASTC 6×6(크기 제한 없음 · ETC2보다 작고 곱다). PC는 기본(BC) — 그래서 sync.py가 카드 그림을 4의 배수로 자른다
            foreach (var platform in new[] { "Android", "iPhone" })
            {
                var ps = t.GetPlatformTextureSettings(platform);
                ps.overridden = true;
                ps.maxTextureSize = t.maxTextureSize;
                ps.format = TextureImporterFormat.ASTC_6x6;
                t.SetPlatformTextureSettings(ps);
            }
        }

        void OnPreprocessAudio()
        {
            bool sfx = assetPath.StartsWith(Root + "Audio/sfx/"), bgm = assetPath.StartsWith(Root + "Audio/bgm/");
            if (!sfx && !bgm) return;
            var a = (AudioImporter)assetImporter;
            var s = a.defaultSampleSettings;
            s.compressionFormat = UnityEngine.AudioCompressionFormat.Vorbis;
            s.quality = sfx ? 0.6f : 0.7f;
            s.loadType = sfx ? UnityEngine.AudioClipLoadType.DecompressOnLoad : UnityEngine.AudioClipLoadType.Streaming;
            s.preloadAudioData = sfx;
            a.defaultSampleSettings = s;
            a.loadInBackground = bgm;
        }
    }
}
