using System.Collections.Generic;
using UnityEngine;

namespace DressSort
{
    // A single local, compressed texture keeps every piece in a level on the same
    // material. Neither the 3D wardrobe nor LevelCatalog's colour table reads it.
    public static partial class BoardDresses
    {
        sealed class Cut
        {
            readonly Rect rect;
            readonly Vector2 pivot;
            Sprite sprite;

            public Cut(int x, int y, float waist)
            {
                rect = new Rect(x, y, Tile, Tile);
                // Simple UI images are centred by their rect. Save the garment's
                // waist in its unused sprite pivot so it follows swaps and reveals.
                pivot = new Vector2(.5f, 1 - waist);
            }

            public Sprite Get(string id)
            {
                if (sprite == null || sprite.texture != sheet)
                {
                    sprite = Sprite.Create(sheet, rect, pivot, 100f, 0, SpriteMeshType.FullRect);
                    sprite.name = "BoardDress_" + id;
                }
                return sprite;
            }
        }

        static Texture2D sheet;
        internal static bool Contains(Sprite sprite) =>
            sheet != null && sprite != null && sprite.texture == sheet;

        static bool EnsureSheet()
        {
            if (!sheet) sheet = Resources.Load<Texture2D>("BoardDresses");
            return sheet && sheet.width == Size && sheet.height == Size;
        }

        internal static Sprite Find(string id) =>
            Cuts.TryGetValue(id, out var cut) && EnsureSheet() ? cut.Get(id) : null;

        // Incomplete palettes are resolved per item from the same local atlases.
        public static Sprite[] ForLevel(IReadOnlyList<ItemDef> palette)
        {
            if (palette == null || palette.Count == 0) return null;
            for (int i = 0; i < palette.Count; i++)
            {
                var item = palette[i];
                if (item == null || string.IsNullOrEmpty(item.id) || !Cuts.ContainsKey(item.id))
                    return null;
            }
            if (!EnsureSheet()) return null;
            var result = new Sprite[palette.Count];
            for (int i = 0; i < result.Length; i++)
            {
                string id = palette[i].id;
                result[i] = Cuts[id].Get(id);
            }
            return result;
        }
    }
}
