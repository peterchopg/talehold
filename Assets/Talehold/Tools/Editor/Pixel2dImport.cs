using UnityEditor;
using UnityEngine;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 등각 도트 2D 비교 시험 그림(09 9.19)의 임포트 규칙: Resources/Pixel2D 아래 PNG.
    /// 스프라이트, 1 유닛 = 32 px, 점 필터, 압축·밉맵 없음. 바닥은 가운데 기준, 벽·가구는 아래 가운데 기준,
    /// 손에 얹는 도구(Tools/)는 왼쪽 위 기준(쥐는 점을 그림 왼쪽 위에서 잰다, 09 9.18.11).
    /// </summary>
    public sealed class Pixel2dImport : AssetPostprocessor
    {
        const string Root = "Assets/Resources/Pixel2D/";

        void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').StartsWith(Root, System.StringComparison.Ordinal)) return;
            var imp = (TextureImporter)assetImporter;
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = 32f;
            imp.filterMode = FilterMode.Point;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.mipmapEnabled = false;
            imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            var settings = new TextureImporterSettings();
            imp.ReadTextureSettings(settings);
            bool floor = assetPath.Contains("/Floors/");
            bool tool = assetPath.Contains("/Tools/");
            settings.spriteAlignment = (int)(tool ? SpriteAlignment.TopLeft : floor ? SpriteAlignment.Center : SpriteAlignment.BottomCenter);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            imp.SetTextureSettings(settings);
        }
    }
}
