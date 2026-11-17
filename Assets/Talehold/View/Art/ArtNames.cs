using System;
using System.IO;

namespace Talehold.View.Art
{
    /// <summary>아트 에셋 종류 (09 9.7 폴더).</summary>
    public enum ArtKind { Character, Enemy, Portrait, Gear, Tile, Building, Prop, Icon, Emote, Illustration }

    /// <summary>에셋 하나의 열쇠: 종류 · 데이터 ID · 변형(방향·감정·레벨, 없으면 빈 문자열).</summary>
    public readonly struct ArtKey : IEquatable<ArtKey>
    {
        public readonly ArtKind Kind;
        public readonly string Id;
        public readonly string Variant;

        public ArtKey(ArtKind kind, string id, string variant = "")
        {
            Kind = kind;
            Id = id ?? "";
            Variant = variant ?? "";
        }

        public bool Equals(ArtKey o) => Kind == o.Kind && Id == o.Id && Variant == o.Variant;
        public override bool Equals(object obj) => obj is ArtKey k && Equals(k);
        public override int GetHashCode() => ((int)Kind * 397) ^ StringComparer.Ordinal.GetHashCode(Id + "/" + Variant);
        public override string ToString() => Variant.Length == 0 ? $"{Kind}/{Id}" : $"{Kind}/{Id}/{Variant}";
    }

    /// <summary>
    /// 09 9.7 파일 이름 규칙 → 열쇠. 이름이 데이터 ID와 같아서 코드·데이터를 고치지 않고 덮어쓰기만으로 바뀐다(9.8).
    /// 순수 C# (EditMode 테스트).
    /// </summary>
    public static class ArtNames
    {
        public const string Root = "Assets/Art/";

        /// <summary>Assets/Art/ 아래 경로를 열쇠로. 규칙에 맞지 않으면 null.</summary>
        public static ArtKey? Parse(string assetPath)
        {
            if (assetPath == null) return null;
            string path = assetPath.Replace('\\', '/');
            if (!path.StartsWith(Root, StringComparison.Ordinal)) return null;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext != ".png" && ext != ".psb") return null;
            var parts = path.Substring(Root.Length).Split('/');
            string name = Path.GetFileNameWithoutExtension(path);
            switch (parts[0])
            {
                case "Characters": return Directional(ArtKind.Character, parts, name);
                case "Enemies": return Directional(ArtKind.Enemy, parts, name);
                case "Portraits": return parts.Length == 2 ? Split(ArtKind.Portrait, name) : null;
                case "Gear": return parts.Length == 2 ? new ArtKey(ArtKind.Gear, name) : null;
                case "Tiles": return parts.Length == 2 ? new ArtKey(ArtKind.Tile, name) : null;
                case "Buildings": return parts.Length == 2 ? Split(ArtKind.Building, name) : null;
                case "Props": return parts.Length == 2 ? new ArtKey(ArtKind.Prop, name) : null;
                case "Icons": return parts.Length == 2 ? new ArtKey(ArtKind.Icon, name) : null;
                case "Emotes": return parts.Length == 2 ? new ArtKey(ArtKind.Emote, name) : null;
                case "Illustrations": return parts.Length == 2 ? new ArtKey(ArtKind.Illustration, name) : null;
                default: return null;
            }
        }

        /// <summary>Characters/{id}/{id}_{front|back}: 폴더 이름과 파일 앞부분이 같아야 한다.</summary>
        static ArtKey? Directional(ArtKind kind, string[] parts, string name)
        {
            if (parts.Length != 3) return null;
            string id = parts[1];
            if (!name.StartsWith(id + "_", StringComparison.Ordinal)) return null;
            string dir = name.Substring(id.Length + 1);
            // front·back: 한 장 그림, sheet: 도트 시트(09 9.14), raw: 생성 원본(등록만 하고 쓰지 않는다)
            return dir == "front" || dir == "back" || dir == "sheet" || dir == "raw" || dir == "life" || dir == "social" || dir == "battle" || dir == "work" || dir == "craft"
                || dir == "life_raw" || dir == "social_raw" || dir == "battle_raw" || dir == "work_raw" || dir == "craft_raw" ? new ArtKey(kind, id, dir) : (ArtKey?)null;
        }

        /// <summary>{id}_{variant}: 마지막 '_' 뒤가 변형(감정·lv1·broken). 데이터 ID에 '_'가 있어도 된다.</summary>
        static ArtKey? Split(ArtKind kind, string name)
        {
            int i = name.LastIndexOf('_');
            if (i <= 0 || i == name.Length - 1) return null;
            return new ArtKey(kind, name.Substring(0, i), name.Substring(i + 1));
        }
    }
}
