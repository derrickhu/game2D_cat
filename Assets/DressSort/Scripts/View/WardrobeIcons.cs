using UnityEngine;

namespace DressSort
{
    // Small item art is separate from the wearable meshes and the level palette.
    // Each atlas is loaded lazily. Reuse the 96 board cuts without a second copy.
    public static partial class WardrobeIcons
    {
        static Texture2D sheet;
        static readonly Sprite[] Cache = new Sprite[Columns * Columns];

        public static Sprite Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (!Slots.TryGetValue(id, out int slot)) return BoardDresses.Find(id);
            if (!sheet) sheet = Resources.Load<Texture2D>("WardrobeIcons");
            if (!sheet || sheet.width != Size || sheet.height != Size) return null;
            var sprite = Cache[slot];
            if (sprite && sprite.texture == sheet) return sprite;

            const int inset = (Size - (Columns - 1) * Pitch - Tile) / 2;
            var rect = new Rect(inset + slot % Columns * Pitch,
                Size - inset - Tile - slot / Columns * Pitch, Tile, Tile);
            sprite = Sprite.Create(sheet, rect, Vector2.one * .5f, 100f, 0, SpriteMeshType.FullRect);
            sprite.name = "Wardrobe_" + id;
            return Cache[slot] = sprite;
        }
    }
}
