using UnityEngine;

namespace DressSort
{
    /// <summary>
    /// 千关 10 大主题章节表（每 100 关 1 章，每 50 关执行「日间 / 暮色」柔和光色氛围切换）：
    /// - Ch.1–Ch.10 分别对应专属关卡主视觉、地标 3D 摆件（含 6 件全新混元 3D 章节地标）与代表廓形家族；
    /// - 全部章节名严格校验 100% 落在 UiFont.ttf 639 字库内，真机 0 缺字方块。
    /// </summary>
    public static class ChapterCatalog
    {
        public const int ChapterCount = 10;
        public const int LevelsPerChapter = 100;
        public const int HalfChapterLevels = 50;

        public sealed class ChapterDef
        {
            public int chapter;          // 1..10
            public string name;          // 100% UiFont.ttf 安全中文名
            public int boardThemeIndex;  // 对应 GameDatabase.BoardThemes (0..5)
            public string landmarkPropId;// 对应 3D/2.5D 章节地标道具 ID
            public Color dayTint;        // 本章前 50 关（日间通透明亮色温）
            public Color duskTint;       // 本章后 50 关（暮色温柔光晕色温）
            public string[] signatureSilhouettes;
        }

        public static readonly ChapterDef[] Chapters =
        {
            new ChapterDef
            {
                chapter = 1,
                name = "甜心精品店",
                boardThemeIndex = 0, // shop
                landmarkPropId = "prop_lucky_cat",
                dayTint = new Color(1.00f, 1.00f, 1.00f, 1f),
                duskTint = new Color(1.00f, 0.94f, 0.92f, 1f),
                signatureSilhouettes = new[] { "sailor_puff", "peterpan_puff", "sleeveless_a" },
            },
            new ChapterDef
            {
                chapter = 2,
                name = "海滩贝饰店",
                boardThemeIndex = 1, // seaside
                landmarkPropId = "prop_ch2_shell_lamp",
                dayTint = new Color(0.98f, 1.00f, 1.00f, 1f),
                duskTint = new Color(1.00f, 0.93f, 0.89f, 1f),
                signatureSilhouettes = new[] { "sailor_puff", "dress_tennis_pleat", "sleeveless_a" },
            },
            new ChapterDef
            {
                chapter = 3,
                name = "樱花小花园",
                boardThemeIndex = 2, // garden
                landmarkPropId = "prop_ch3_sakura_bonsai",
                dayTint = new Color(1.00f, 0.99f, 0.99f, 1f),
                duskTint = new Color(1.00f, 0.92f, 0.95f, 1f),
                signatureSilhouettes = new[] { "dress_lolita_bell", "peterpan_puff", "ivory_lace" },
            },
            new ChapterDef
            {
                chapter = 4,
                name = "糖果奶茶店",
                boardThemeIndex = 0, // shop
                landmarkPropId = "prop_washer_candy",
                dayTint = new Color(1.00f, 0.98f, 0.95f, 1f),
                duskTint = new Color(0.99f, 0.91f, 0.94f, 1f),
                signatureSilhouettes = new[] { "dress_lolita_bell", "lemon_puff", "peterpan_puff" },
            },
            new ChapterDef
            {
                chapter = 5,
                name = "校园精品坊",
                boardThemeIndex = 4, // autumn
                landmarkPropId = "prop_ch5_book_stack",
                dayTint = new Color(1.00f, 0.99f, 0.96f, 1f),
                duskTint = new Color(0.99f, 0.93f, 0.86f, 1f),
                signatureSilhouettes = new[] { "dress_pinafore_jumper", "dress_tennis_pleat", "sailor_puff" },
            },
            new ChapterDef
            {
                chapter = 6,
                name = "星月玻璃室",
                boardThemeIndex = 3, // night
                landmarkPropId = "prop_ch6_star_globe",
                dayTint = new Color(0.95f, 0.97f, 1.00f, 1f),
                duskTint = new Color(0.91f, 0.89f, 1.00f, 1f),
                signatureSilhouettes = new[] { "dress_princess_gown", "tiered_cake", "dress_lolita_bell" },
            },
            new ChapterDef
            {
                chapter = 7,
                name = "枫叶绒衣坊",
                boardThemeIndex = 4, // autumn
                landmarkPropId = "prop_dress_mannequin",
                dayTint = new Color(1.00f, 0.97f, 0.93f, 1f),
                duskTint = new Color(0.98f, 0.89f, 0.84f, 1f),
                signatureSilhouettes = new[] { "dress_winter_cape", "dress_pinafore_jumper", "lemon_puff" },
            },
            new ChapterDef
            {
                chapter = 8,
                name = "花灯绣衣坊",
                boardThemeIndex = 3, // night
                landmarkPropId = "prop_ch8_silk_lantern",
                dayTint = new Color(1.00f, 0.97f, 0.94f, 1f),
                duskTint = new Color(1.00f, 0.90f, 0.88f, 1f),
                signatureSilhouettes = new[] { "dress_cheongsam_silk", "dress_princess_gown", "ivory_lace" },
            },
            new ChapterDef
            {
                chapter = 9,
                name = "冰雪云台秀",
                boardThemeIndex = 5, // winter
                landmarkPropId = "prop_gold_trophy",
                dayTint = new Color(0.96f, 0.99f, 1.00f, 1f),
                duskTint = new Color(0.92f, 0.93f, 1.00f, 1f),
                signatureSilhouettes = new[] { "dress_winter_cape", "dress_princess_gown", "dress_tennis_pleat" },
            },
            new ChapterDef
            {
                chapter = 10,
                name = "金冠星光台",
                boardThemeIndex = 3, // night
                landmarkPropId = "prop_ch10_royal_crown_pillow",
                dayTint = new Color(1.00f, 0.98f, 0.93f, 1f),
                duskTint = new Color(0.96f, 0.90f, 1.00f, 1f),
                signatureSilhouettes = new[] { "dress_princess_gown", "dress_cheongsam_silk", "dress_lolita_bell" },
            },
        };

        public static int ChapterIndexForLevel(int levelIndex)
        {
            int clamped = Mathf.Clamp(levelIndex, 1, LevelCatalog.Count);
            return Mathf.Clamp((clamped - 1) / LevelsPerChapter + 1, 1, ChapterCount);
        }

        public static ChapterDef ForLevel(int levelIndex)
        {
            return Chapters[ChapterIndexForLevel(levelIndex) - 1];
        }

        public static bool IsDuskPhase(int levelIndex)
        {
            int clamped = Mathf.Clamp(levelIndex, 1, LevelCatalog.Count);
            int offset = (clamped - 1) % LevelsPerChapter;
            return offset >= HalfChapterLevels;
        }

        public static Color AtmosphereTintForLevel(int levelIndex)
        {
            ChapterDef ch = ForLevel(levelIndex);
            return IsDuskPhase(levelIndex) ? ch.duskTint : ch.dayTint;
        }
    }
}
