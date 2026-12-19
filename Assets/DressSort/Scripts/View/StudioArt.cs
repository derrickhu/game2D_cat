using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    public static class StudioArt
    {
        public const int Machine=37, Bag=38, Store=39, Puzzle=40, Ticket=41;
        // Pixel coordinates on the original transparent atlases. Item indices share the save order.
        static readonly RectInt[] cuts = {
            new RectInt(251, 47, 197, 195),
            new RectInt(637, 640, 288, 282),
            new RectInt(9, 983, 211, 144),
            new RectInt(696, 715, 200, 226),
            new RectInt(237, 977, 211, 154),
            new RectInt(26, 14, 202, 231),
            new RectInt(448, 43, 223, 199),
            new RectInt(952, 634, 270, 294),
            new RectInt(464, 1178, 212, 161),
            new RectInt(918, 510, 203, 192),
            new RectInt(670, 505, 227, 210),
            new RectInt(928, 978, 326, 232),
            new RectInt(892, 34, 220, 211),
            new RectInt(27, 277, 197, 205),
            new RectInt(448, 980, 227, 145),
            new RectInt(253, 272, 191, 210),
            new RectInt(675, 966, 229, 168),
            new RectInt(471, 266, 209, 214),
            new RectInt(328, 644, 286, 277),
            new RectInt(34, 497, 192, 208),
            new RectInt(612, 955, 310, 267),
            new RectInt(692, 281, 204, 196),
            new RectInt(248, 509, 196, 193),
            new RectInt(918, 977, 218, 157),
            new RectInt(671, 47, 221, 195),
            new RectInt(250, 715, 196, 225),
            new RectInt(237, 1179, 220, 158),
            new RectInt(918, 737, 207, 195),
            new RectInt(676, 1178, 221, 157),
            new RectInt(317, 941, 286, 288),
            new RectInt(18, 955, 284, 285),
            new RectInt(896, 264, 221, 218),
            new RectInt(9, 1177, 217, 164),
            new RectInt(446, 736, 226, 198),
            new RectInt(444, 509, 226, 190),
            new RectInt(907, 1178, 230, 163),
            new RectInt(7, 642, 283, 282),
            new RectInt(84, 12, 479, 620),
            new RectInt(632, 20, 292, 282),
            new RectInt(946, 22, 306, 284),
            new RectInt(650, 330, 283, 282),
            new RectInt(941, 357, 307, 242),
        };
        static readonly Sprite[] cache = new Sprite[cuts.Length];
        static readonly Vector2 center = new Vector2(.5f,.5f);
        static Sprite paper;
        public static Sprite Paper => paper != null ? paper : (paper = Resources.Load<Sprite>("Ui/blueprint_paper"));

        public static Sprite Get(int index)
        {
            if (cache[index] != null) return cache[index];
            bool first = index == 1 || index == 7 || index == 11 || index == 18 || index == 20 || index == 29 || index == 30 || index == 36 || index == 37 || index == 38 || index == 39 || index == 40 || index == 41;
            Texture2D atlas = Resources.Load<Texture2D>(first ? "Studio/boutique" : "Studio/styles");
            var cut = cuts[index];
            float x = atlas.width / (first ? 1254f : 1145f), y = atlas.height / (first ? 1254f : 1374f);
            var rect = new Rect(cut.x*x,atlas.height-cut.yMax*y,cut.width*x,cut.height*y);
            cache[index] = Sprite.Create(atlas,rect,center,100f,0,SpriteMeshType.FullRect);
            cache[index].name = "SpoolArt_" + index;
            return cache[index];
        }

        public static Color Dye(int i) => i == 37 ? new Color(.53f,1,.91f) :
            i == 38 ? new Color(1,.69f,.62f) : i == 39 ? new Color(1,.68f,.95f) : Color.white;

        // Make the moving image itself the scroll so the backing and item never separate.
        public static void Pattern(Image image, ItemDef item)
        {
            image.sprite = Paper;
            image.preserveAspect = true;
            image.color = Color.white;
            image.raycastTarget = false;
            var child = image.transform.Find("PaperItem");
            var mark = child ? child.GetComponent<Image>() :
                UiKit.Icon(image.transform,"PaperItem",null,center,Vector2.zero,Vector2.zero);
            mark.raycastTarget = false;
            mark.preserveAspect = true;
            var r = mark.rectTransform;
            r.anchorMin = new Vector2(.19f,.13f);
            r.anchorMax = new Vector2(.81f,.74f);
            r.offsetMin = r.offsetMax = Vector2.zero;
            WardrobeStyleCatalog.BindItemIconZeroFlash(mark,item);
        }
    }
}

