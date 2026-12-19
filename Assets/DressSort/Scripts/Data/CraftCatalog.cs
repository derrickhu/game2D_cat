using System;
using System.Collections.Generic;

namespace DressSort
{
    public enum CraftMat
    {
        Cloth,
        Hair,
        DyeRed,
        DyeYellow,
        DyeBlue,
        DyeBlack,
        Lace,
        Stardust,
    }

    /// <summary>
    /// 每关固定奖励。图纸来自主线、工坊进阶或七日签到，不按库存或广告改表。
    /// </summary>
    public static class CraftCatalog
    {
        public const int MatCount = 8;
        public const int GiftLevels = 0;
        public const int WorkshopLevel = 1;

        public static readonly string[] MatNames = { "布匹", "发丝", "莓红染料", "柠黄染料", "湖蓝染料", "墨黑染料", "蕾丝", "星砂" };
        public static readonly string[] MatKeys = { "cloth", "hair", "dye_red", "dye_yellow", "dye_blue", "dye_black", "lace", "stardust" };

        /// <summary>现已全面改为图纸+材料奖励，不再直接赠送整件装扮。</summary>
        static readonly string[] Gifts = Array.Empty<string>();

        // 同一行的两款属于同一部位。第一款在关卡首通时开放，第二款只在做出第一款后开放。
        // 第 1 关教学，前 50 关有 9 个节点，之后每 50 关交替安排 9、10 个节点，收尾固定为翅膀。
        static readonly Dictionary<int, LevelReward> Milestones = new Dictionary<int, LevelReward>();
        static readonly Dictionary<string, string> NextStyles = new Dictionary<string, string>();
        static readonly Dictionary<string, string> BaseStyles = new Dictionary<string, string>();

        static CraftCatalog()
        {
            Print(1, Kind.DressBlueprint, "lemon_print");
            Print(5, Kind.DressBlueprint, "mint_bow");
            Print(10, Kind.DressBlueprint, "strawberry", "cherry_red");
            Print(16, Kind.HairBlueprint, "hair_caramel", "hair_milktea_long");
            Print(23, Kind.WingBlueprint, "wing_aqua");
            Print(30, Kind.HairBlueprint, "hair_denim", "hair_ice_wave");
            Print(37, Kind.DressBlueprint, "orange_slice", "peach_puff");
            Print(44, Kind.DressBlueprint, "maple_coat");
            Print(50, Kind.WingBlueprint, "wing_wisteria");

            Print(56, Kind.DressBlueprint, "camellia", "berry_buns");
            Print(63, Kind.HairBlueprint, "hair_berry", "hair_grape_gloss");
            Print(68, Kind.DressBlueprint, "hawthorn_jumper");
            Print(72, Kind.HairBlueprint, "hair_apricot");
            Print(76, Kind.HairBlueprint, "hair_honey_cascade", "hair_maple_beret");
            Print(83, Kind.DressBlueprint, "candy_berry", "sky_dot");
            Print(90, Kind.HairBlueprint, "hair_sakura_bow");
            Print(95, Kind.DressBlueprint, "snow_coat", "ivory_lace");
            Print(100, Kind.WingBlueprint, "wing_sunflower");

            Print(104, Kind.HairBlueprint, "hair_ink");
            Print(108, Kind.DressBlueprint, "grape_school");
            Print(113, Kind.DressBlueprint, "coral_pearl", "candy_grape");
            Print(120, Kind.DressBlueprint, "pine_velvet", "black_gold");
            Print(126, Kind.HairBlueprint, "hair_peach_bun", "hair_bob_sakura");
            Print(131, Kind.DressBlueprint, "cream_cat");
            Print(136, Kind.DressBlueprint, "black_ribbon");
            Print(140, Kind.HairBlueprint, "hair_coral_wings", "hair_coral");
            Print(145, Kind.DressBlueprint, "festival_hydrangea");
            Print(150, Kind.WingBlueprint, "wing_sea");

            Print(154, Kind.DressBlueprint, "camel_cape");
            Print(158, Kind.HairBlueprint, "hair_wisteria");
            Print(163, Kind.DressBlueprint, "festival_lantern", "festival_matcha");
            Print(170, Kind.HairBlueprint, "hair_navy_curl");
            Print(176, Kind.HairBlueprint, "hair_cafe_tails");
            Print(183, Kind.DressBlueprint, "lemon_raincoat", "apple_denim");
            Print(190, Kind.HairBlueprint, "hair_cream_twins");
            Print(195, Kind.DressBlueprint, "fruit_mango");
            Print(200, Kind.WingBlueprint, "wing_sakura");

            Print(206, Kind.DressBlueprint, "fruit_melon", "fruit_plum");
            Print(211, Kind.HairBlueprint, "hair_matcha", "hair_mint_hook");
            Print(216, Kind.DressBlueprint, "pink_gingham");
            Print(220, Kind.DressBlueprint, "peach_dance");
            Print(226, Kind.HairBlueprint, "hair_tea_crown");
            Print(231, Kind.HairBlueprint, "hair_tennis_pony");
            Print(236, Kind.WingBlueprint, "wing_angel_sakura");
            Print(240, Kind.DressBlueprint, "glacier_gold");
            Print(245, Kind.DressBlueprint, "mint_apron", "mint_latte");
            Print(250, Kind.WingBlueprint, "wing_plum");

            Print(256, Kind.DressBlueprint, "honey_amber", "honey_bow");
            Print(263, Kind.HairBlueprint, "hair_glacier", "hair_lilac_streak");
            Print(268, Kind.DressBlueprint, "ivory_pearl");
            Print(272, Kind.WingBlueprint, "wing_crystal_emerald");
            Print(276, Kind.DressBlueprint, "tennis_dress", "tennis_sakura_pink");
            Print(283, Kind.HairBlueprint, "hair_sea_bob");
            Print(290, Kind.DressBlueprint, "macaron_lemon", "macaron_pistachio");
            Print(295, Kind.HairBlueprint, "hair_sakura");
            Print(300, Kind.WingBlueprint, "wing_pearl");

            Print(306, Kind.DressBlueprint, "starfish_dress");
            Print(311, Kind.HairBlueprint, "hair_jewel");
            Print(316, Kind.WingBlueprint, "wing_rose");
            Print(320, Kind.DressBlueprint, "macaron_sky", "candy_blueberry");
            Print(326, Kind.HairBlueprint, "hair_baguette");
            Print(331, Kind.DressBlueprint, "night_gown");
            Print(336, Kind.WingBlueprint, "wing_lolita_sky");
            Print(340, Kind.HairBlueprint, "hair_beret_apricot", "hair_beret_lilac");
            Print(345, Kind.DressBlueprint, "rose_wine");
            Print(350, Kind.WingBlueprint, "wing_moon");

            Print(356, Kind.DressBlueprint, "ruby_heart");
            Print(363, Kind.HairBlueprint, "hair_pbow_apricot", "hair_pbow_milktea");
            Print(368, Kind.DressBlueprint, "sakura_bloom");
            Print(372, Kind.DressBlueprint, "lolita_ink_rose");
            Print(376, Kind.DressBlueprint, "sapphire_star");
            Print(383, Kind.HairBlueprint, "hair_oriental_apricot", "hair_oriental_milktea");
            Print(390, Kind.DressBlueprint, "sea_coral", "sea_navy");
            Print(395, Kind.HairBlueprint, "hair_crown_apricot");
            Print(400, Kind.WingBlueprint, "wing_mint");

            Print(406, Kind.HairBlueprint, "hair_buns_milktea");
            Print(411, Kind.DressBlueprint, "sunflower");
            Print(416, Kind.WingBlueprint, "wing_plush_matcha");
            Print(420, Kind.HairBlueprint, "hair_bob_milktea", "hair_bob_apricot");
            Print(426, Kind.DressBlueprint, "wisteria_jewel", "lavender_star");
            Print(431, Kind.DressBlueprint, "cream_collar");
            Print(436, Kind.DressBlueprint, "pinafore_rose_milk");
            Print(440, Kind.HairBlueprint, "hair_pony_milktea");
            Print(445, Kind.DressBlueprint, "cocoa_bow", "cocoa_check");
            Print(450, Kind.WingBlueprint, "wing_lilac");

            Print(456, Kind.DressBlueprint, "navy_stripe");
            Print(463, Kind.HairBlueprint, "hair_flower_milktea", "hair_flower_apricot");
            Print(468, Kind.DressBlueprint, "lilac_lace");
            Print(472, Kind.WingBlueprint, "wing_plush_honey");
            Print(476, Kind.HairBlueprint, "hair_braids_milktea");
            Print(483, Kind.DressBlueprint, "matcha_pinafore");
            Print(490, Kind.DressBlueprint, "coral_sun", "sea_peach");
            Print(495, Kind.HairBlueprint, "hair_twintails_sakura", "hair_twintails_blue");
            Print(500, Kind.WingBlueprint, "wing_glacier");

            Print(504, Kind.HairBlueprint, "hair_buns_sakura", "hair_buns_mint");
            Print(508, Kind.DressBlueprint, "tennis_matcha_leaf");
            Print(513, Kind.DressBlueprint, "cream_cloud");
            Print(520, Kind.DressBlueprint, "blueberry");
            Print(526, Kind.HairBlueprint, "hair_beret_sakura");
            Print(531, Kind.DressBlueprint, "rose_velvet", "cape_berry_velvet");
            Print(536, Kind.WingBlueprint, "wing_star_rose");
            Print(540, Kind.HairBlueprint, "hair_pony_sakura", "hair_pony_ink");
            Print(545, Kind.DressBlueprint, "lolita_cream_berry", "lolita_moon_pearl");
            Print(550, Kind.WingBlueprint, "wing_cocoa");

            Print(556, Kind.DressBlueprint, "pinafore_sky_denim");
            Print(563, Kind.HairBlueprint, "hair_braids_sakura", "hair_braids_blue");
            Print(568, Kind.DressBlueprint, "tennis_mint_soda", "tennis_lemon_spark");
            Print(572, Kind.DressBlueprint, "gown_peach_blossom");
            Print(576, Kind.HairBlueprint, "hair_crown_sakura");
            Print(583, Kind.DressBlueprint, "gown_sakura_ball", "gown_emerald_sea");
            Print(590, Kind.HairBlueprint, "hair_buns_blue", "hair_buns_lilac");
            Print(595, Kind.DressBlueprint, "silk_crimson_cloud");
            Print(600, Kind.WingBlueprint, "wing_angel_gold");

            Print(606, Kind.DressBlueprint, "lolita_mint_lace", "lolita_cherry_heart");
            Print(611, Kind.HairBlueprint, "hair_beret_blue", "hair_beret_mint");
            Print(616, Kind.WingBlueprint, "wing_sakura_lilac");
            Print(620, Kind.DressBlueprint, "pinafore_berry_check");
            Print(626, Kind.HairBlueprint, "hair_pony_blue");
            Print(631, Kind.HairBlueprint, "hair_flower_blue");
            Print(636, Kind.WingBlueprint, "wing_star_aurora");
            Print(640, Kind.DressBlueprint, "gown_glacier_queen");
            Print(645, Kind.DressBlueprint, "cape_cream_snow", "cape_plum_night");
            Print(650, Kind.WingBlueprint, "wing_crystal_amethyst");

            Print(656, Kind.DressBlueprint, "silk_jade_lotus");
            Print(663, Kind.HairBlueprint, "hair_oriental_blue", "hair_oriental_mint");
            Print(668, Kind.DressBlueprint, "lolita_sky_bow");
            Print(672, Kind.DressBlueprint, "cape_ink_gold");
            Print(676, Kind.HairBlueprint, "hair_crown_blue");
            Print(683, Kind.DressBlueprint, "pinafore_lemon_sun");
            Print(690, Kind.HairBlueprint, "hair_twintails_lilac");
            Print(695, Kind.DressBlueprint, "gown_wisteria_dream");
            Print(700, Kind.WingBlueprint, "wing_lolita_rose");

            Print(706, Kind.DressBlueprint, "cape_cocoa_maple", "pinafore_cocoa_latte");
            Print(711, Kind.HairBlueprint, "hair_bob_lilac", "hair_bob_ink");
            Print(716, Kind.WingBlueprint, "wing_ice_sapphire");
            Print(720, Kind.DressBlueprint, "silk_gold_lantern");
            Print(726, Kind.DressBlueprint, "lolita_grape_velvet", "lolita_honey_cake");
            Print(731, Kind.HairBlueprint, "hair_pbow_lilac");
            Print(736, Kind.DressBlueprint, "silk_coral_peach");
            Print(740, Kind.HairBlueprint, "hair_pony_lilac");
            Print(745, Kind.DressBlueprint, "tennis_sky_breeze");
            Print(750, Kind.WingBlueprint, "wing_plush_berry");

            Print(756, Kind.DressBlueprint, "gown_sun_amber");
            Print(763, Kind.HairBlueprint, "hair_flower_lilac");
            Print(768, Kind.DressBlueprint, "cape_ice_blue");
            Print(772, Kind.WingBlueprint, "wing_butterfly_jade");
            Print(776, Kind.HairBlueprint, "hair_oriental_lilac");
            Print(783, Kind.DressBlueprint, "silk_porcelain_blue");
            Print(790, Kind.HairBlueprint, "hair_twintails_mint");
            Print(795, Kind.DressBlueprint, "pinafore_lilac_cat");
            Print(800, Kind.WingBlueprint, "wing_sakura_peach");

            Print(806, Kind.DressBlueprint, "tennis_grape_pop");
            Print(811, Kind.HairBlueprint, "hair_bob_mint");
            Print(816, Kind.WingBlueprint, "wing_butterfly_amber");
            Print(820, Kind.DressBlueprint, "cape_pine_forest");
            Print(826, Kind.HairBlueprint, "hair_pbow_mint");
            Print(831, Kind.DressBlueprint, "silk_sakura_fan");
            Print(836, Kind.DressBlueprint, "gown_midnight_gold");
            Print(840, Kind.HairBlueprint, "hair_pony_mint");
            Print(845, Kind.DressBlueprint, "lolita_cocoa_ribbon");
            Print(850, Kind.WingBlueprint, "wing_ice_crystal");

            Print(856, Kind.DressBlueprint, "pinafore_coral_peach");
            Print(863, Kind.HairBlueprint, "hair_braids_mint");
            Print(868, Kind.DressBlueprint, "tennis_coral_flame");
            Print(872, Kind.WingBlueprint, "wing_cloud_lavender");
            Print(876, Kind.DressBlueprint, "gown_ruby_star");
            Print(883, Kind.HairBlueprint, "hair_crown_mint");
            Print(890, Kind.HairBlueprint, "hair_twintails_ink");
            Print(895, Kind.DressBlueprint, "silk_wisteria_mist");
            Print(900, Kind.WingBlueprint, "wing_cloud_cotton");

            Print(904, Kind.HairBlueprint, "hair_buns_ink");
            Print(908, Kind.DressBlueprint, "silk_ink_gold");
            Print(913, Kind.DressBlueprint, "pinafore_pine_plaid");
            Print(920, Kind.DressBlueprint, "tennis_cream_pearl");
            Print(926, Kind.HairBlueprint, "hair_beret_ink");
            Print(931, Kind.DressBlueprint, "gown_ivory_angel");
            Print(936, Kind.WingBlueprint, "wing_silk_azure");
            Print(940, Kind.HairBlueprint, "hair_pbow_ink");
            Print(945, Kind.DressBlueprint, "cape_honey_camel");
            Print(950, Kind.WingBlueprint, "wing_aqua_aurora");

            Print(956, Kind.DressBlueprint, "silk_ivory_pearl");
            Print(963, Kind.HairBlueprint, "hair_flower_ink");
            Print(968, Kind.DressBlueprint, "pinafore_navy_school");
            Print(972, Kind.WingBlueprint, "wing_silk_crimson");
            Print(976, Kind.HairBlueprint, "hair_braids_ink");
            Print(983, Kind.DressBlueprint, "tennis_navy_star");
            Print(990, Kind.HairBlueprint, "hair_crown_ink");
            Print(995, Kind.DressBlueprint, "cape_sakura_fluff");
            Print(1000, Kind.WingBlueprint, "wing_rose_champagne");
        }

        static void Print(int level, Kind kind, string id, string next = null)
        {
            Milestones.Add(level, new LevelReward { kind = kind, itemId = id });
            if (next == null) return;
            NextStyles.Add(id, next);
            BaseStyles.Add(next, id);
        }

        public static string NextStyle(string id) =>
            id != null && NextStyles.TryGetValue(id, out var next) ? next : null;

        public static string BaseStyle(string id) =>
            id != null && BaseStyles.TryGetValue(id, out var first) ? first : null;

        static int[] Need(int cloth = 0, int hair = 0, int red = 0, int yellow = 0, int blue = 0,
            int black = 0, int lace = 0, int star = 0)
        {
            return new[] { cloth, hair, red, yellow, blue, black, lace, star };
        }

        // 按上身主色配染料，绿用黄蓝、紫用红蓝、暖橙用红黄，深色才调墨。
        // 奶白以原布与蕾丝为主。发型需核对 LegacyHairColorOverrides，不能仅按色珠序号推断。
        static readonly Dictionary<string, int[]> Recipes = new Dictionary<string, int[]>
        {
            { "teal_sailor", Need(cloth: 10, yellow: 1, blue: 2) },
            { "black_ribbon", Need(cloth: 8, black: 4) },
            { "pink_gingham", Need(cloth: 9, red: 4, lace: 2) },
            { "lemon_print", Need(cloth: 2, yellow: 1) },          // L1 首件图纸：过 L1 即可直接制作体验工坊闭环
            { "orange_slice", Need(cloth: 8, red: 2, yellow: 1) },
            { "ivory_lace", Need(cloth: 9, lace: 4) },
            { "strawberry", Need(cloth: 7, red: 3) },
            { "grape_school", Need(cloth: 8, red: 2, blue: 2) },
            { "mint_bow", Need(cloth: 7, yellow: 1, blue: 1) },
            { "sky_dot", Need(cloth: 9, blue: 4) },
            { "cherry_red", Need(cloth: 9, red: 4) },
            { "navy_stripe", Need(cloth: 12, blue: 4, black: 1) },
            { "peach_puff", Need(cloth: 9, red: 2, yellow: 1) },
            { "lilac_lace", Need(cloth: 12, red: 2, blue: 3, lace: 4) },
            { "matcha_pinafore", Need(cloth: 12, yellow: 2, blue: 1) },
            { "coral_sun", Need(cloth: 12, red: 2, yellow: 1) },
            { "cocoa_check", Need(cloth: 13, red: 1, yellow: 2, black: 1) },
            { "lavender_star", Need(cloth: 13, red: 2, blue: 3) },
            { "cream_cloud", Need(cloth: 12, lace: 4) },
            { "blueberry", Need(cloth: 12, blue: 4) },
            { "rose_velvet", Need(cloth: 12, red: 4, lace: 2) },
            { "honey_bow", Need(cloth: 13, yellow: 4) },
            { "apple_denim", Need(cloth: 13, blue: 4) },
            { "berry_buns", Need(cloth: 13, red: 4, lace: 2) },
            { "black_gold", Need(cloth: 13, yellow: 1, black: 2, lace: 2) },
            { "camellia", Need(cloth: 12, red: 4, lace: 2) },
            { "candy_berry", Need(cloth: 12, red: 5, lace: 1) },
            { "candy_blueberry", Need(cloth: 13, blue: 4) },
            { "candy_grape", Need(cloth: 13, red: 2, blue: 3) },
            { "coral_pearl", Need(cloth: 12, red: 2, yellow: 1, lace: 5) },
            { "cream_cat", Need(cloth: 12, yellow: 2, lace: 2) },
            { "festival_hydrangea", Need(cloth: 12, red: 4, lace: 1) },
            { "festival_lantern", Need(cloth: 12, red: 5) },
            { "festival_matcha", Need(cloth: 13, yellow: 2, blue: 1, lace: 1) },
            { "fruit_mango", Need(cloth: 12, red: 2, yellow: 1) },
            { "fruit_melon", Need(cloth: 12, red: 2, black: 1) },
            { "fruit_plum", Need(cloth: 13, red: 2, blue: 3) },
            { "glacier_gold", Need(cloth: 12, yellow: 1, blue: 5, lace: 2) },
            { "honey_amber", Need(cloth: 12, yellow: 4) },
            { "ivory_pearl", Need(cloth: 12, lace: 5) },
            { "macaron_lemon", Need(cloth: 12, yellow: 4, lace: 1) },
            { "macaron_pistachio", Need(cloth: 13, yellow: 2, blue: 1, lace: 1) },
            { "macaron_sky", Need(cloth: 12, blue: 4, lace: 1) },
            { "mint_latte", Need(cloth: 13, yellow: 1, blue: 3, lace: 1) },
            { "rose_wine", Need(cloth: 12, red: 4, lace: 2) },
            { "ruby_heart", Need(cloth: 12, red: 5, lace: 1) },
            { "sakura_bloom", Need(cloth: 12, red: 4, lace: 2) },
            { "sapphire_star", Need(cloth: 12, blue: 4, lace: 1) },
            { "sea_coral", Need(cloth: 12, red: 2, yellow: 1) },
            { "sea_navy", Need(cloth: 13, blue: 4, black: 1) },
            { "sea_peach", Need(cloth: 13, red: 2, yellow: 1, lace: 1) },
            { "sunflower", Need(cloth: 12, yellow: 4) },
            { "wisteria_jewel", Need(cloth: 12, red: 3, blue: 3, lace: 2) },
            { "maple_coat", Need(cloth: 12, red: 1, yellow: 2, black: 1) },
            { "hawthorn_jumper", Need(cloth: 12, red: 4) },
            { "snow_coat", Need(cloth: 12, lace: 4) },
            { "pine_velvet", Need(cloth: 12, yellow: 2, blue: 3, black: 1, lace: 1) },
            { "camel_cape", Need(cloth: 12, yellow: 2) },
            { "lemon_raincoat", Need(cloth: 12, yellow: 4) },
            { "peach_dance", Need(cloth: 12, red: 4, lace: 2) },
            { "mint_apron", Need(cloth: 12, yellow: 1, blue: 3, lace: 1) },
            { "tennis_dress", Need(cloth: 12, yellow: 2, blue: 1) },
            { "starfish_dress", Need(cloth: 12, yellow: 4) },
            { "night_gown", Need(cloth: 12, blue: 4, black: 1, lace: 2) },
            { "cream_collar", Need(cloth: 12, yellow: 1, black: 3) },
            { "cocoa_bow", Need(cloth: 12, red: 1, yellow: 2, black: 1) },
            { "hair_milktea", Need(hair: 7, yellow: 2, black: 1) },
            { "hair_wisteria", Need(hair: 9, red: 2, blue: 2) },
            { "hair_caramel", Need(hair: 8, red: 1, blue: 1) }, // 甜美侧尾 · 莓果红
            { "hair_baguette", Need(hair: 9, yellow: 2) },
            { "hair_pink", Need(hair: 9, red: 4) }, // 专属首次七日签到第 7 天图纸
            { "hair_denim", Need(hair: 9, blue: 5) },
            { "hair_apricot", Need(hair: 5, yellow: 1, blue: 1) }, // 甜美侧尾 · 薄荷青（第 72 关）
            { "hair_milktea_long", Need(hair: 13, yellow: 2, black: 2) },
            { "hair_ice_wave", Need(hair: 17, blue: 6, lace: 2) },
            { "hair_honey_cascade", Need(hair: 16, red: 2, yellow: 1, lace: 1) },
            { "hair_sakura_bow", Need(hair: 16, red: 4, lace: 4) },
            { "hair_grape_gloss", Need(hair: 17, red: 2, blue: 2) },
            { "hair_coral_wings", Need(hair: 16, red: 2, yellow: 1, lace: 2) },
            { "hair_navy_curl", Need(hair: 16, blue: 4, black: 1) },
            { "hair_cream_twins", Need(hair: 16, yellow: 4, lace: 2) },
            { "hair_tea_crown", Need(hair: 16, red: 1, yellow: 2, black: 1, lace: 4) },
            { "hair_mint_hook", Need(hair: 17, yellow: 1, blue: 2, lace: 1) },
            { "hair_lilac_streak", Need(hair: 17, red: 2, blue: 2, lace: 2) },
            { "hair_berry", Need(hair: 9, red: 2, black: 1) },
            { "hair_ink", Need(hair: 9, black: 4) },
            { "hair_coral", Need(hair: 10, red: 2, yellow: 1) },
            { "hair_matcha", Need(hair: 9, yellow: 2, blue: 1) },
            { "hair_glacier", Need(hair: 9, blue: 4) },
            { "hair_sakura", Need(hair: 9, red: 4, lace: 2) },
            { "hair_jewel", Need(hair: 9, red: 2, blue: 2) },
            { "hair_maple_beret", Need(hair: 10, red: 1, yellow: 1, black: 2) },
            { "hair_peach_bun", Need(hair: 9, yellow: 2) },
            { "hair_cafe_tails", Need(hair: 9, red: 1, yellow: 2, black: 1) },
            { "hair_tennis_pony", Need(hair: 9, yellow: 4) },
            { "hair_sea_bob", Need(hair: 9, blue: 4) },
            { "wing_aqua", Need(cloth: 5, yellow: 2, blue: 3, lace: 2, star: 3) }, // L23 首款翅膀图纸：轻量起步体验背饰制作
            { "wing_rose", Need(cloth: 6, red: 2, yellow: 1, lace: 5, star: 7) },
            { "wing_wisteria", Need(cloth: 6, red: 2, blue: 2, lace: 5, star: 7) },
            { "wing_sunflower", Need(cloth: 6, yellow: 4, lace: 5, star: 7) },
            { "wing_sea", Need(cloth: 6, blue: 4, lace: 5, star: 7) },
            { "wing_sakura", Need(cloth: 6, red: 4, lace: 7, star: 7) },
            { "wing_plum", Need(cloth: 6, red: 2, blue: 2, lace: 5, star: 7) },
            { "wing_pearl", Need(cloth: 6, lace: 5, star: 7) },
            { "wing_moon", Need(cloth: 6, yellow: 4, lace: 5, star: 7) },
            { "wing_mint", Need(cloth: 6, yellow: 1, blue: 3, lace: 5, star: 7) },
            { "wing_lilac", Need(cloth: 6, red: 3, blue: 2, lace: 5, star: 7) },
            { "wing_glacier", Need(cloth: 6, blue: 4, lace: 5, star: 7) },
            { "wing_cocoa", Need(cloth: 6, yellow: 2, black: 1, lace: 6, star: 6) },
            // === Phase 1 新增 119 件工坊配方（54 裙 + 54 发 + 11 翅）===
            { "lolita_cream_berry", Need(cloth: 14, red: 4, lace: 1) },
            { "lolita_mint_lace", Need(cloth: 14, yellow: 1, blue: 3, lace: 2) },
            { "lolita_sky_bow", Need(cloth: 14, blue: 4, lace: 1) },
            { "lolita_grape_velvet", Need(cloth: 14, red: 2, blue: 3, lace: 2) },
            { "lolita_honey_cake", Need(cloth: 15, yellow: 4, lace: 1) },
            { "lolita_cocoa_ribbon", Need(cloth: 14, red: 1, yellow: 2, black: 1, lace: 2) },
            { "lolita_cherry_heart", Need(cloth: 15, red: 4, lace: 2) },
            { "lolita_moon_pearl", Need(cloth: 15, red: 1, blue: 1, lace: 4) },
            { "lolita_ink_rose", Need(cloth: 14, red: 1, black: 5, lace: 2) },
            { "pinafore_sky_denim", Need(cloth: 12, blue: 4, lace: 1) },
            { "pinafore_berry_check", Need(cloth: 12, red: 4, lace: 1) },
            { "pinafore_lemon_sun", Need(cloth: 12, yellow: 4, lace: 1) },
            { "pinafore_cocoa_latte", Need(cloth: 13, red: 1, yellow: 2, black: 1, lace: 1) },
            { "pinafore_lilac_cat", Need(cloth: 12, red: 2, blue: 3, lace: 1) },
            { "pinafore_coral_peach", Need(cloth: 12, red: 2, yellow: 1, lace: 1) },
            { "pinafore_pine_plaid", Need(cloth: 12, yellow: 2, blue: 3, black: 1, lace: 1) },
            { "pinafore_navy_school", Need(cloth: 12, blue: 4, black: 1, lace: 1) },
            { "pinafore_rose_milk", Need(cloth: 12, red: 4, lace: 1) },
            { "tennis_mint_soda", Need(cloth: 12, yellow: 1, blue: 3, lace: 1) },
            { "tennis_sakura_pink", Need(cloth: 13, red: 4, lace: 1) },
            { "tennis_lemon_spark", Need(cloth: 13, yellow: 4, lace: 1) },
            { "tennis_sky_breeze", Need(cloth: 12, blue: 4, lace: 1) },
            { "tennis_grape_pop", Need(cloth: 12, red: 2, blue: 3, lace: 1) },
            { "tennis_coral_flame", Need(cloth: 12, red: 2, yellow: 1, lace: 1) },
            { "tennis_cream_pearl", Need(cloth: 12, lace: 4) },
            { "tennis_navy_star", Need(cloth: 12, blue: 4, black: 1, lace: 1) },
            { "tennis_matcha_leaf", Need(cloth: 12, yellow: 2, blue: 1, lace: 2) },
            { "gown_sakura_ball", Need(cloth: 14, red: 4, lace: 2) },
            { "gown_glacier_queen", Need(cloth: 14, blue: 4, lace: 2) },
            { "gown_wisteria_dream", Need(cloth: 14, red: 2, blue: 3, lace: 2) },
            { "gown_sun_amber", Need(cloth: 14, yellow: 4, lace: 2) },
            { "gown_emerald_sea", Need(cloth: 15, yellow: 1, blue: 3, lace: 2) },
            { "gown_ruby_star", Need(cloth: 14, red: 4, lace: 2) },
            { "gown_ivory_angel", Need(cloth: 14, lace: 4) },
            { "gown_midnight_gold", Need(cloth: 14, yellow: 1, blue: 3, black: 1, lace: 2) },
            { "gown_peach_blossom", Need(cloth: 14, red: 2, yellow: 1, lace: 2) },
            { "cape_berry_velvet", Need(cloth: 15, red: 4, lace: 1) },
            { "cape_cream_snow", Need(cloth: 14, lace: 4) },
            { "cape_cocoa_maple", Need(cloth: 14, red: 1, yellow: 2, black: 1, lace: 1) },
            { "cape_ice_blue", Need(cloth: 14, blue: 4, lace: 1) },
            { "cape_pine_forest", Need(cloth: 14, yellow: 2, blue: 3, black: 1, lace: 1) },
            { "cape_plum_night", Need(cloth: 15, red: 2, blue: 3, lace: 1) },
            { "cape_honey_camel", Need(cloth: 14, yellow: 2, lace: 1) },
            { "cape_sakura_fluff", Need(cloth: 14, red: 4, lace: 1) },
            { "cape_ink_gold", Need(cloth: 14, yellow: 1, black: 2, lace: 1) },
            { "silk_crimson_cloud", Need(cloth: 14, red: 4, lace: 2) },
            { "silk_jade_lotus", Need(cloth: 14, yellow: 1, blue: 3, lace: 2) },
            { "silk_gold_lantern", Need(cloth: 14, yellow: 4, lace: 2) },
            { "silk_porcelain_blue", Need(cloth: 14, blue: 4, lace: 2) },
            { "silk_sakura_fan", Need(cloth: 14, red: 4, lace: 2) },
            { "silk_wisteria_mist", Need(cloth: 14, red: 2, blue: 3, lace: 2) },
            { "silk_ivory_pearl", Need(cloth: 14, lace: 4) },
            { "silk_ink_gold", Need(cloth: 14, yellow: 1, black: 2, lace: 2) },
            { "silk_coral_peach", Need(cloth: 14, red: 2, yellow: 1, lace: 2) },
            { "hair_bob_apricot", Need(hair: 13, yellow: 2, lace: 2) },
            { "hair_beret_apricot", Need(hair: 12, yellow: 2, lace: 2) },
            { "hair_pbow_apricot", Need(hair: 15, yellow: 2, lace: 2) },
            { "hair_flower_apricot", Need(hair: 16, yellow: 2, lace: 2) },
            { "hair_oriental_apricot", Need(hair: 15, yellow: 2, lace: 2) },
            { "hair_crown_apricot", Need(hair: 15, yellow: 2, lace: 2) },
            { "hair_buns_milktea", Need(hair: 12, yellow: 2, black: 1, lace: 2) },
            { "hair_bob_milktea", Need(hair: 12, yellow: 2, black: 1, lace: 2) },
            { "hair_pbow_milktea", Need(hair: 16, yellow: 2, black: 1, lace: 2) },
            { "hair_pony_milktea", Need(hair: 12, yellow: 2, black: 1, lace: 2) },
            { "hair_flower_milktea", Need(hair: 15, yellow: 2, black: 1, lace: 2) },
            { "hair_braids_milktea", Need(hair: 12, yellow: 2, black: 1, lace: 2) },
            { "hair_oriental_milktea", Need(hair: 16, yellow: 2, black: 1, lace: 2) },
            { "hair_twintails_sakura", Need(hair: 12, red: 4, lace: 2) },
            { "hair_buns_sakura", Need(hair: 12, red: 4, lace: 2) },
            { "hair_bob_sakura", Need(hair: 13, red: 4, lace: 2) },
            { "hair_beret_sakura", Need(hair: 12, red: 4, lace: 2) },
            { "hair_pony_sakura", Need(hair: 12, red: 4, lace: 1) },
            { "hair_braids_sakura", Need(hair: 12, red: 4, lace: 1) },
            { "hair_crown_sakura", Need(hair: 15, red: 4, lace: 2) },
            { "hair_twintails_blue", Need(hair: 13, blue: 4, lace: 1) },
            { "hair_buns_blue", Need(hair: 12, blue: 4, lace: 1) },
            { "hair_beret_blue", Need(hair: 12, blue: 5, lace: 1) },
            { "hair_pony_blue", Need(hair: 12, blue: 4, lace: 1) },
            { "hair_flower_blue", Need(hair: 15, blue: 4, lace: 2) },
            { "hair_braids_blue", Need(hair: 13, blue: 4, lace: 1) },
            { "hair_oriental_blue", Need(hair: 15, blue: 4, lace: 2) },
            { "hair_crown_blue", Need(hair: 15, blue: 4, lace: 2) },
            { "hair_twintails_lilac", Need(hair: 12, red: 2, blue: 2, lace: 1) },
            { "hair_buns_lilac", Need(hair: 13, red: 2, blue: 2, lace: 1) },
            { "hair_bob_lilac", Need(hair: 12, red: 2, blue: 2, lace: 1) },
            { "hair_beret_lilac", Need(hair: 13, red: 1, blue: 3, lace: 2) },
            { "hair_pbow_lilac", Need(hair: 15, red: 2, blue: 2, lace: 2) },
            { "hair_pony_lilac", Need(hair: 12, red: 2, blue: 2, lace: 1) },
            { "hair_flower_lilac", Need(hair: 15, red: 2, blue: 2, lace: 2) },
            { "hair_oriental_lilac", Need(hair: 15, red: 2, blue: 2, lace: 2) },
            { "hair_twintails_mint", Need(hair: 12, yellow: 2, blue: 2, lace: 1) },
            { "hair_buns_mint", Need(hair: 13, yellow: 1, blue: 2, lace: 1) },
            { "hair_bob_mint", Need(hair: 12, yellow: 2, blue: 2, lace: 1) },
            { "hair_beret_mint", Need(hair: 13, yellow: 1, blue: 2, lace: 1) },
            { "hair_pbow_mint", Need(hair: 15, yellow: 1, blue: 2, lace: 2) },
            { "hair_pony_mint", Need(hair: 12, yellow: 2, blue: 2, lace: 1) },
            { "hair_braids_mint", Need(hair: 12, yellow: 1, blue: 2, lace: 1) },
            { "hair_oriental_mint", Need(hair: 16, yellow: 1, blue: 2, lace: 2) },
            { "hair_crown_mint", Need(hair: 15, yellow: 1, blue: 2, lace: 2) },
            { "hair_twintails_ink", Need(hair: 12, black: 4, lace: 1) },
            { "hair_buns_ink", Need(hair: 12, black: 4, lace: 1) },
            { "hair_bob_ink", Need(hair: 13, black: 4, lace: 1) },
            { "hair_beret_ink", Need(hair: 12, blue: 1, black: 3, lace: 1) },
            { "hair_pbow_ink", Need(hair: 15, black: 4, lace: 2) },
            { "hair_pony_ink", Need(hair: 13, black: 4, lace: 2) },
            { "hair_flower_ink", Need(hair: 15, black: 4, lace: 2) },
            { "hair_braids_ink", Need(hair: 12, black: 4, lace: 1) },
            { "hair_crown_ink", Need(hair: 15, black: 4, lace: 2) },
            { "wing_angel_gold", Need(cloth: 6, yellow: 4, lace: 5, star: 7) },
            { "wing_crystal_amethyst", Need(cloth: 6, red: 2, blue: 2, lace: 5, star: 7) },
            { "wing_lolita_rose", Need(cloth: 6, red: 4, lace: 5, star: 7) },
            { "wing_plush_honey", Need(cloth: 6, yellow: 2, lace: 5, star: 7) },
            { "wing_plush_berry", Need(cloth: 6, red: 4, lace: 5, star: 7) },
            { "wing_star_aurora", Need(cloth: 6, blue: 4, lace: 5, star: 7) },
            { "wing_sakura_peach", Need(cloth: 6, red: 2, yellow: 1, lace: 5, star: 7) },
            { "wing_ice_crystal", Need(cloth: 6, blue: 4, lace: 5, star: 7) },
            { "wing_butterfly_amber", Need(cloth: 6, red: 2, yellow: 2, lace: 5, star: 7) },
            { "wing_cloud_cotton", Need(cloth: 6, lace: 5, star: 7) },
            { "wing_silk_crimson", Need(cloth: 6, red: 2, yellow: 1, lace: 5, star: 7) },
            // === 珠光三色扩展：12 款新增 3D 翅膀配方（12 模型 × 3 配色 = 36 翅）===
            { "wing_aqua_aurora", Need(cloth: 6, red: 2, blue: 3, lace: 5, star: 7) },
            { "wing_rose_champagne", Need(cloth: 6, yellow: 4, lace: 5, star: 7) },
            { "wing_angel_sakura", Need(cloth: 6, red: 4, lace: 5, star: 7) },
            { "wing_crystal_emerald", Need(cloth: 6, yellow: 1, blue: 3, lace: 6, star: 7) },
            { "wing_lolita_sky", Need(cloth: 6, blue: 4, lace: 5, star: 7) },
            { "wing_plush_matcha", Need(cloth: 6, yellow: 2, blue: 1, lace: 5, star: 7) },
            { "wing_star_rose", Need(cloth: 6, red: 4, lace: 5, star: 7) },
            { "wing_sakura_lilac", Need(cloth: 6, red: 2, blue: 2, lace: 5, star: 7) },
            { "wing_ice_sapphire", Need(cloth: 6, blue: 4, lace: 5, star: 7) },
            { "wing_butterfly_jade", Need(cloth: 6, yellow: 1, blue: 2, lace: 5, star: 7) },
            { "wing_cloud_lavender", Need(cloth: 6, red: 2, blue: 2, lace: 5, star: 7) },
            { "wing_silk_azure", Need(cloth: 6, blue: 4, lace: 5, star: 7) },

            // 扭蛋只合成图纸。鞋按档需 9/12/15 份，翅膀 12/15/18 份，迎新鞋 6 份。

            // 甜心派对
            { "spool_00", Need(cloth: 7, yellow: 1, blue: 1) }, // 薄荷奶盖
            { "spool_01", Need(cloth: 6, yellow: 2, lace: 1) }, // 雏菊软糖
            { "spool_02", Need(cloth: 4, yellow: 2, lace: 3, star: 3) }, // 蜜糖小翅
            { "spool_03", Need(cloth: 7, red: 1, lace: 4) }, // 绒绒兔
            { "spool_04", Need(cloth: 5, red: 3, lace: 3, star: 4) }, // 草莓花仙
            { "spool_05", Need(cloth: 8, red: 4, lace: 3) }, // 樱桃慕斯
            { "spool_06", Need(cloth: 6, red: 1, yellow: 1, black: 1) }, // 可可甜圈
            { "spool_07", Need(cloth: 5, red: 1, blue: 1, lace: 2) }, // 芋泥雪靴
            { "spool_08", Need(cloth: 4, yellow: 1, blue: 1, lace: 3, star: 3) }, // 幸运蝶
            { "spool_09", Need(cloth: 7, red: 2, blue: 1, lace: 2) }, // 玫瑰糖霜
            { "spool_10", Need(cloth: 8, red: 1, yellow: 2, lace: 1) }, // 柑橘小狐
            { "spool_11", Need(cloth: 5, red: 2, blue: 2, lace: 4, star: 5) }, // 甜心天使

            // 人鱼海湾
            { "spool_12", Need(cloth: 7, yellow: 2) }, // 小鸭雨靴
            { "spool_13", Need(cloth: 6, red: 1, blue: 2) }, // 水手之歌
            { "spool_14", Need(cloth: 4, yellow: 1, blue: 2, lace: 2, star: 3) }, // 浪花贝翼
            { "spool_15", Need(cloth: 6, yellow: 1, blue: 2, lace: 2, star: 1) }, // 珍珠贝壳
            { "spool_16", Need(cloth: 5, blue: 1, lace: 5, star: 4) }, // 白羽之约
            { "spool_17", Need(cloth: 7, red: 3, yellow: 2, star: 3) }, // 人鱼公主
            { "spool_18", Need(cloth: 6, yellow: 1, blue: 2) }, // 云朵跑鞋
            { "spool_19", Need(cloth: 5, blue: 2, lace: 2) }, // 蓝缎舞鞋
            { "spool_20", Need(cloth: 4, yellow: 1, blue: 2, lace: 2, star: 3) }, // 碧海蝶翼
            { "spool_21", Need(cloth: 6, yellow: 1, blue: 3, star: 2) }, // 海星果冻
            { "spool_22", Need(cloth: 6, red: 1, blue: 2, star: 3) }, // 冰晶之舞
            { "spool_23", Need(cloth: 5, red: 2, blue: 2, lace: 4, star: 5) }, // 水母幻光

            // 月夜花园
            { "spool_24", Need(cloth: 6, red: 2, black: 1) }, // 小瓢虫
            { "spool_25", Need(cloth: 5, red: 1, yellow: 2, lace: 1) }, // 南瓜灯
            { "spool_26", Need(cloth: 4, red: 2, yellow: 1, lace: 2, star: 3) }, // 枫火之翼
            { "spool_27", Need(cloth: 6, red: 3, yellow: 2, star: 1) }, // 丹凤朝阳
            { "spool_28", Need(cloth: 5, red: 3, lace: 3, star: 4) }, // 樱花雨
            { "spool_29", Need(cloth: 6, red: 2, yellow: 1, blue: 2, star: 4) }, // 月光宝石
            { "spool_30", Need(cloth: 6, yellow: 1, blue: 2) }, // 松林学院
            { "spool_31", Need(cloth: 5, blue: 2, black: 1, star: 1) }, // 摘星夜靴
            { "spool_32", Need(cloth: 4, red: 1, blue: 2, lace: 2, star: 3) }, // 霜雪之翼
            { "spool_33", Need(cloth: 7, red: 3, yellow: 1, lace: 1) }, // 红星球鞋
            { "spool_34", Need(cloth: 7, yellow: 2, blue: 2, lace: 1) }, // 绿野仙踪
            { "spool_35", Need(cloth: 5, red: 2, blue: 3, black: 1, star: 7) }, // 织梦星河

            // 迎新鞋与三套集齐赠礼
            { "spool_36", Need(cloth: 4, red: 1, lace: 1) }, // 草莓奶油
            { "spool_37", Need(cloth: 8, yellow: 1, blue: 2, lace: 4) }, // 薄荷雪兔
            { "spool_38", Need(cloth: 8, red: 2, yellow: 1, lace: 4) }, // 蜜桃芭蕾
            { "spool_39", Need(cloth: 5, red: 2, blue: 2, lace: 4, star: 5) }, // 极光雪翼
        };

        public enum Kind
        {
            Materials,
            Gift,
            DressBlueprint,
            HairBlueprint,
            WingBlueprint,
        }

        /// <summary>这一关结算时给什么。材料使用独立固定表 MaterialsFor。</summary>
        public struct LevelReward
        {
            public Kind kind;
            public string itemId;
            public bool hard;
            /// <summary>图纸池已发完，改发材料。</summary>
            public bool bigPack;
        }

        public static int[] RecipeOf(string id) =>
            id != null && Recipes.TryGetValue(id, out int[] need) ? need : null;

        public static bool IsGiftLevel(int index) =>
            index >= 1 && index <= GiftLevels && !string.IsNullOrEmpty(Gifts[index - 1]);

        public static void CopyGiftIds(List<string> dst)
        {
            for (int i = 0; i < Gifts.Length; i++)
            {
                if (!string.IsNullOrEmpty(Gifts[i]))
                    dst.Add(Gifts[i]);
            }
        }

        public static LevelReward RewardFor(int index)
        {
            var reward = new LevelReward { kind = Kind.Materials, hard = LevelCatalog.IsChallenge(index) };
            if (IsGiftLevel(index))
            {
                reward.kind = Kind.Gift;
                reward.itemId = Gifts[index - 1];
                return reward;
            }
            if (Milestones.TryGetValue(index, out var print))
            {
                reward.kind = print.kind;
                reward.itemId = print.itemId;
            }
            return reward;
        }

        public static string[] PoolOf(Kind kind)
        {
            var result = new List<string>();
            for (int lv = 1; lv <= LevelCatalog.Count; lv++)
                if (Milestones.TryGetValue(lv, out var print) && print.kind == kind)
                    result.Add(print.itemId);
            return result.ToArray();
        }

        // Each bin can hold at least one of the most expensive designs.
        static readonly int[] Capacities = { 26, 27, 11, 11, 11, 11, 15, 15 };
        public static int Capacity(int m) => Capacities[m];

        // 固定千关表，一行 100 关，一格一份，首关教学包单列。难关再加该关约定的一份。
        // C=布 H=发丝 R/Y/B/K=红黄蓝黑 L=蕾丝 S=星砂。禁止根据存档、观看次数或库存重抽。
        static readonly string[] LevelDrops =
        {
            "CCBCCYCRCCCCRCHCLHSCHBYCHLKCHRYCSCYLCRHCBCHCLHCYCHRCBCHLCHCSCHRCBLCHCHYCKCHLCHCRBCHCLHCSCHYCRCHBCLHC", // 1–100
            "CHLCRHLBCBYBSCHLCHCRBCHCKLCHCHYCSCHSCRHCBCLCBHCYCYRCBCHLCHHSCHRCBRCHCHYCKCHLCHCRBCHSLHCSCHYCRCHBCLHC", // 101–200
            "CHLCRHCBRHYCSCBLCHCRBCHCKLCHCHYCSCHLCRHYBCHCLHCYCHRCRCHLCHCSCHHCBHCHCHSCKCHLCYCRBCHCLHCSCHYCRCHBCLHC", // 201–300
            "CHLCRHCBCHYCSCHCCHCRBCHCKLCHCHYCSCHLSRHCBCHCLHCYCHRCBCHSCHCSCHRCBSCHCHYHKCHLCHCRBCHCLYCLCSYCRCHBCSRC", // 301–400
            "CHLCRHCBCHYCLCHRCHCRBCHCKLCHCHYCSCHSCRRCBCHCLHSYCHRCBCHLCHCSCHRCKHCHCHYCRCHLSRCHBCHCLHCKLHYCRYHBCLHC", // 401–500
            "CHLRRSCBCHYCSCHLCHCRBCHRHLCHCHYCSCHLRRLKBCHCLHCYHHRSBCHLCHCSRHBYBLCHCHHCKSHCCHCRBCHCLCCCCRYCYCHBCHHC", // 501–600
            "CHLCRRCHCBYCSRHHCHCYRHHCLLHHCHBCSCHKCRHCYCHCLHCYKHHHBHHLCHCCSHRYBLCHHHHCSCHSCHCRBCCCLHCLCYSCRCHBCRHL", // 601–700
            "CBCCSKCBCHYCLSHLLHCRBCHCLBCHHYHCSCSLCRHCHCHCBHCLCHRCKYHBHHCSCHRCHCCLCRBBBHHHHHCHYCHRBCHLCHLHRHHCHLCC", // 701–800
            "CHCSBHCBCHCCHCBKRHCHCHHLYCHHCRCBCCLHCRYCYCHHHHHBLHHCLHHHRCKHSCYHHCHCCBCCCLHRHHHYCCBHCHHSLCHHCRHHLHCL", // 801–900
            "HCCCBSCLSKHCHCHRCCCCCHBCYCRSHBCHBLHCCRHCCCKLLSCHCYBLCSCRHCLCHCHCLBYCHCRHCCCYCBKHHCBLYLCHLCRSRCBHSCHH", // 901–1000
        };

        const string Codes = "CHRYBKLS";

        public static int[] MaterialsFor(int index)
        {
            var drop = new int[MatCount];
            if (index < 1 || index > LevelCatalog.Count || IsGiftLevel(index)) return drop;
            if (index == 1) return Need(cloth: 2, yellow: 1);
            int slot = index - 1;
            char code = LevelDrops[slot / 100][slot % 100];
            drop[Codes.IndexOf(code)]++;
            CraftMat? bonus = LevelCatalog.ChallengeBonus(index);
            if (bonus.HasValue) drop[(int)bonus.Value]++;
            return drop;
        }

        // 工坊按当前进度查下一次首通来源，复用同一份表（含难关额外奖励）。
        public static int NextMaterialLevel(int cleared, CraftMat mat, out int amount)
        {
            amount = 0;
            for (int lv = Math.Max(0, cleared) + 1; lv <= LevelCatalog.Count; lv++)
            {
                amount = MaterialsFor(lv)[(int)mat];
                if (amount > 0) return lv;
            }
            return 0;
        }

        // 桌面首礼独立于首通掉落，每次返回新数组供预览和入库共用。
        public static int[] DesktopGift() => Need(cloth: 3, hair: 2, star: 1);

        // 两趟四辆车固定各发一种。通关主线后仍能从活动获得全部八种材料。
        public static int[] PackMaterials(int trip, int stage)
        {
            trip = PackOrder.Theme(trip);
            var drop = new int[MatCount];
            if (stage >= 0 && stage < 4 && (trip == 1 || trip == 2))
                drop[Codes.IndexOf("CHYBRKLS"[(trip - 1) * 4 + stage])]++;
            return drop;
        }

        /// <summary>「布匹×2 发丝×1」这种一行文字，界面提示用。</summary>
        public static string Describe(int[] mats)
        {
            if (mats == null) return "";
            var parts = new List<string>();
            for (int m = 0; m < MatCount && m < mats.Length; m++)
            {
                if (mats[m] > 0) parts.Add(MatNames[m] + "×" + mats[m]);
            }
            return string.Join("  ", parts);
        }

        public static bool Any(int[] mats)
        {
            if (mats == null) return false;
            for (int m = 0; m < mats.Length; m++)
            {
                if (mats[m] > 0) return true;
            }
            return false;
        }
    }
}
