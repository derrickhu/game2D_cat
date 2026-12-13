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
    /// 关卡奖励与工坊配方（全 1000 关图纸制闭环）：
    /// - 第 1 关通关即开放工坊并掉落首张裙子图纸 + 首件可立刻制作的起步材料（0 直送整件，全流程统一工坊制作心流）；
    /// - 前 20 关：单数关 L1/3/5/7/9/11/13/15/17/19 共 10 张裙子图纸，L10/L20 共 2 张发型图纸，L18 首张翅膀图纸；
    /// - L21–L1000：尾数 5 发裙子图纸（98 张），尾数 0 非 50 倍数发发型图纸（78 张），50 的倍数发翅膀图纸（20 张）；
    /// - 全 240 件装扮（120 裙 + 84 发型 + 36 翅膀）0 重复、0 不可达、0 断档。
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

        // 主线 108 张裙子图纸：
        // - [0..9]  对应前 20 关单数关（L1, L3, L5, L7, L9, L11, L13, L15, L17, L19）共 10 张入门裙图纸；
        // - [10..107] 对应 L25..L995（每 10 关尾数 5）共 98 张进阶与 Wave-2 高定裙图纸。
        static readonly string[] DressBlueprints =
        {
            // L1–L19 单数关（10 张）
            "lemon_print", "mint_bow", "strawberry", "cherry_red", "ivory_lace",
            "orange_slice", "sky_dot", "peach_puff", "honey_bow", "apple_denim",
            // L25–L995 尾数 5（98 张）
            "berry_buns", "maple_coat", "black_gold", "camellia",
            "hawthorn_jumper", "candy_berry", "candy_blueberry", "snow_coat",
            "candy_grape", "coral_pearl", "pine_velvet", "cream_cat",
            "festival_hydrangea", "camel_cape", "festival_lantern", "festival_matcha",
            "lemon_raincoat", "fruit_mango", "fruit_melon", "peach_dance",
            "fruit_plum", "glacier_gold", "mint_apron", "honey_amber",
            "ivory_pearl", "tennis_dress", "macaron_lemon", "macaron_pistachio",
            "starfish_dress", "macaron_sky", "mint_latte", "night_gown",
            "rose_wine", "ruby_heart", "sakura_bloom", "sapphire_star",
            "sea_coral", "sea_navy", "sea_peach", "sunflower",
            "wisteria_jewel", "cream_collar", "cocoa_bow",
            "navy_stripe", "lilac_lace", "matcha_pinafore", "coral_sun", "cocoa_check",
            "lavender_star", "cream_cloud", "blueberry", "rose_velvet",
            // Phase 1 千关补齐：46 款混元 3D 廓形裙图纸（覆盖至第 995 关，0 空档！）
            "lolita_cream_berry", "pinafore_sky_denim", "tennis_mint_soda", "gown_sakura_ball",
            "cape_berry_velvet", "silk_crimson_cloud", "lolita_mint_lace", "pinafore_berry_check",
            "tennis_sakura_pink", "gown_glacier_queen", "cape_cream_snow", "silk_jade_lotus",
            "lolita_sky_bow", "pinafore_lemon_sun", "tennis_lemon_spark", "gown_wisteria_dream",
            "cape_cocoa_maple", "silk_gold_lantern", "lolita_grape_velvet", "pinafore_cocoa_latte",
            "tennis_sky_breeze", "gown_sun_amber", "cape_ice_blue", "silk_porcelain_blue",
            "lolita_honey_cake", "pinafore_lilac_cat", "tennis_grape_pop", "gown_emerald_sea",
            "cape_pine_forest", "silk_sakura_fan", "lolita_cocoa_ribbon", "pinafore_coral_peach",
            "tennis_coral_flame", "gown_ruby_star", "cape_plum_night", "silk_wisteria_mist",
            "lolita_cherry_heart", "pinafore_pine_plaid", "tennis_cream_pearl", "gown_ivory_angel",
            "cape_honey_camel", "silk_ivory_pearl", "lolita_moon_pearl", "pinafore_navy_school",
            "tennis_navy_star", "cape_sakura_fluff",
        };

        // 主线 80 张发型图纸：
        // - [0] 对应 L10（焦糖棕侧尾），[1] 对应 L20（波浪奶茶长发）；
        // - [2..79] 对应 L30..L990（尾数 0 且非 50 倍数，共 78 张；粉红马尾 hair_pink 专属七日签到第 7 天，不再重复发放！）。
        static readonly string[] HairBlueprints =
        {
            // L10 / L20（2 张）
            "hair_caramel", "hair_milktea_long",
            // L30–L990（78 张）
            "hair_denim", "hair_ice_wave", "hair_berry", "hair_honey_cascade",
            "hair_maple_beret", "hair_sakura_bow", "hair_ink", "hair_grape_gloss",
            "hair_peach_bun", "hair_coral_wings", "hair_coral", "hair_navy_curl",
            "hair_cafe_tails", "hair_cream_twins", "hair_matcha", "hair_tea_crown",
            "hair_tennis_pony", "hair_mint_hook", "hair_glacier", "hair_lilac_streak",
            "hair_sea_bob", "hair_sakura", "hair_jewel", "hair_baguette",
            // Phase 1 千关补齐：54 款新雕塑头模发色图纸（0 重复 0 空档！）
            "hair_bob_apricot", "hair_beret_apricot", "hair_pbow_apricot", "hair_flower_apricot",
            "hair_oriental_apricot", "hair_crown_apricot", "hair_buns_milktea", "hair_bob_milktea",
            "hair_pbow_milktea", "hair_pony_milktea", "hair_flower_milktea", "hair_braids_milktea",
            "hair_oriental_milktea", "hair_twintails_sakura", "hair_buns_sakura", "hair_bob_sakura",
            "hair_beret_sakura", "hair_pony_sakura", "hair_braids_sakura", "hair_crown_sakura",
            "hair_twintails_blue", "hair_buns_blue", "hair_beret_blue", "hair_pony_blue",
            "hair_flower_blue", "hair_braids_blue", "hair_oriental_blue", "hair_crown_blue",
            "hair_twintails_lilac", "hair_buns_lilac", "hair_bob_lilac", "hair_beret_lilac",
            "hair_pbow_lilac", "hair_pony_lilac", "hair_flower_lilac", "hair_oriental_lilac",
            "hair_twintails_mint", "hair_buns_mint", "hair_bob_mint", "hair_beret_mint",
            "hair_pbow_mint", "hair_pony_mint", "hair_braids_mint", "hair_oriental_mint",
            "hair_crown_mint", "hair_twintails_ink", "hair_buns_ink", "hair_bob_ink",
            "hair_beret_ink", "hair_pbow_ink", "hair_pony_ink", "hair_flower_ink",
            "hair_braids_ink", "hair_crown_ink",
        };

        // 主线 21 张翅膀图纸：
        // - [0] 对应 L18（首款水色蝶翼 wing_aqua，提前在前 20 关点亮背饰收集爽点）；
        // - [1..20] 对应 L50..L1000（每 50 关 1 张，共 20 张；wing_rose 专属过关任务 L80，不再重复！）。
        static readonly string[] WingBlueprints =
        {
            // L18 首款翅膀图纸
            "wing_aqua",
            // L50–L1000（20 张，含 2 款新增珠光三色版压轴翅膀）
            "wing_wisteria", "wing_sunflower", "wing_sea", "wing_sakura", "wing_plum",
            "wing_pearl", "wing_moon", "wing_mint", "wing_lilac", "wing_glacier",
            "wing_cocoa", "wing_angel_gold", "wing_crystal_amethyst", "wing_lolita_rose",
            "wing_plush_berry", "wing_sakura_peach", "wing_ice_crystal", "wing_cloud_cotton",
            "wing_aqua_aurora", "wing_rose_champagne",
        };

        static int[] Need(int cloth = 0, int hair = 0, int red = 0, int yellow = 0, int blue = 0,
            int black = 0, int lace = 0, int star = 0)
        {
            return new[] { cloth, hair, red, yellow, blue, black, lace, star };
        }

        // 裙子都要布匹 8；染料按配色拆成红黄蓝黑四种基础色，花边多的加蕾丝。
        // 发型短发 5 份发丝、普通长发 9 份。华丽长发 14 份发丝，再加蕾丝。翅膀要星砂。
        static readonly Dictionary<string, int[]> Recipes = new Dictionary<string, int[]>
        {
            { "teal_sailor", Need(cloth: 8, blue: 3, yellow: 1) },
            { "black_ribbon", Need(cloth: 5, black: 2) },
            { "pink_gingham", Need(cloth: 7, red: 2, lace: 1) },
            { "lemon_print", Need(cloth: 2, yellow: 1) },          // L1 首件图纸：过 L1 即可直接制作体验工坊闭环
            { "orange_slice", Need(cloth: 6, red: 1, yellow: 2) },
            { "ivory_lace", Need(cloth: 5, lace: 1) },
            { "strawberry", Need(cloth: 4, red: 2) },
            { "grape_school", Need(cloth: 4, red: 1, blue: 1) },
            { "mint_bow", Need(cloth: 3, yellow: 1, blue: 1) },
            { "sky_dot", Need(cloth: 6, blue: 2) },
            { "cherry_red", Need(cloth: 5, red: 2) },
            { "navy_stripe", Need(cloth: 8, blue: 4, black: 1) },
            { "peach_puff", Need(cloth: 6, red: 2, yellow: 1) },
            { "lilac_lace", Need(cloth: 8, red: 1, blue: 1, lace: 3) },
            { "matcha_pinafore", Need(cloth: 8, yellow: 3, blue: 1, black: 1) },
            { "coral_sun", Need(cloth: 8, red: 3, yellow: 3) },
            { "cocoa_check", Need(cloth: 8, red: 2, yellow: 2, black: 2) },
            { "lavender_star", Need(cloth: 8, red: 2, blue: 2, yellow: 1) },
            { "cream_cloud", Need(cloth: 8, blue: 2, lace: 1) },
            { "blueberry", Need(cloth: 8, blue: 4, red: 1) },
            { "rose_velvet", Need(cloth: 8, red: 4, blue: 1, lace: 2) },
            { "honey_bow", Need(cloth: 8, yellow: 4, red: 1, black: 1) },
            { "apple_denim", Need(cloth: 8, blue: 3, red: 2) },
            { "berry_buns", Need(cloth: 8, red: 4, lace: 2) },
            { "black_gold", Need(cloth: 8, black: 4, yellow: 2, lace: 2) },
            { "camellia", Need(cloth: 8, red: 4, yellow: 1, lace: 2) },
            { "candy_berry", Need(cloth: 8, red: 3, yellow: 2, lace: 1) },
            { "candy_blueberry", Need(cloth: 8, blue: 3, red: 2, yellow: 1) },
            { "candy_grape", Need(cloth: 8, blue: 2, red: 2, yellow: 2) },
            { "coral_pearl", Need(cloth: 8, red: 3, lace: 3) },
            { "cream_cat", Need(cloth: 8, blue: 1, lace: 2) },
            { "festival_hydrangea", Need(cloth: 8, red: 2, blue: 2, lace: 1) },
            { "festival_lantern", Need(cloth: 8, red: 4, yellow: 3) },
            { "festival_matcha", Need(cloth: 8, yellow: 2, blue: 1, red: 2, lace: 1) },
            { "fruit_mango", Need(cloth: 8, yellow: 3, red: 2, blue: 1) },
            { "fruit_melon", Need(cloth: 8, red: 3, blue: 1, black: 1) },
            { "fruit_plum", Need(cloth: 8, blue: 2, red: 2, yellow: 2) },
            { "glacier_gold", Need(cloth: 8, blue: 3, yellow: 3, lace: 2) },
            { "honey_amber", Need(cloth: 8, yellow: 4, red: 2) },
            { "ivory_pearl", Need(cloth: 8, lace: 4, yellow: 1) },
            { "macaron_lemon", Need(cloth: 8, yellow: 3, blue: 1, lace: 1) },
            { "macaron_pistachio", Need(cloth: 8, yellow: 2, blue: 1, red: 2, lace: 1) },
            { "macaron_sky", Need(cloth: 8, blue: 3, red: 1, black: 1, lace: 1) },
            { "mint_latte", Need(cloth: 8, blue: 2, yellow: 1, red: 1, lace: 1) },
            { "rose_wine", Need(cloth: 8, red: 4, black: 1, lace: 2) },
            { "ruby_heart", Need(cloth: 8, red: 5, yellow: 1, lace: 1) },
            { "sakura_bloom", Need(cloth: 8, red: 3, lace: 2) },
            { "sapphire_star", Need(cloth: 8, blue: 4, yellow: 2, lace: 1) },
            { "sea_coral", Need(cloth: 8, red: 2, yellow: 2, blue: 2) },
            { "sea_navy", Need(cloth: 8, blue: 4, yellow: 2) },
            { "sea_peach", Need(cloth: 8, red: 2, blue: 2, lace: 1) },
            { "sunflower", Need(cloth: 8, yellow: 4, blue: 1) },
            { "wisteria_jewel", Need(cloth: 8, blue: 2, red: 2, yellow: 2, lace: 2) },
            { "maple_coat", Need(cloth: 8, red: 2, yellow: 2, black: 2) },
            { "hawthorn_jumper", Need(cloth: 8, red: 4, yellow: 2) },
            { "snow_coat", Need(cloth: 8, red: 1, lace: 2) },
            { "pine_velvet", Need(cloth: 8, red: 2, yellow: 1, blue: 2, lace: 1) },
            { "camel_cape", Need(cloth: 8, yellow: 3, red: 2) },
            { "lemon_raincoat", Need(cloth: 8, yellow: 4, blue: 1) },
            { "peach_dance", Need(cloth: 8, red: 3, lace: 2) },
            { "mint_apron", Need(cloth: 8, blue: 2, yellow: 1, lace: 1) },
            { "tennis_dress", Need(cloth: 8, yellow: 2, blue: 1, black: 1) },
            { "starfish_dress", Need(cloth: 8, yellow: 3, red: 2, blue: 1) },
            { "night_gown", Need(cloth: 8, blue: 4, yellow: 2, lace: 1) },
            { "cream_collar", Need(cloth: 8, yellow: 3, black: 2) },
            { "cocoa_bow", Need(cloth: 8, yellow: 2, black: 3) },
            { "hair_milktea", Need(hair: 5, red: 1, yellow: 1, black: 1) },
            { "hair_wisteria", Need(hair: 4, red: 1, blue: 1) },
            { "hair_caramel", Need(hair: 3, black: 1) },
            { "hair_baguette", Need(hair: 5, yellow: 3) },
            { "hair_pink", Need(hair: 5, red: 2) }, // 专属首次七日签到第 7 天图纸
            { "hair_denim", Need(hair: 5, blue: 2, black: 1) },
            { "hair_apricot", Need(hair: 2, yellow: 1) }, // 任务 L2 首款发型图纸：领完 L2 即可制作体验换发
            { "hair_milktea_long", Need(hair: 9, red: 1, yellow: 2, black: 2) },
            { "hair_ice_wave", Need(hair: 14, blue: 4, lace: 2) },
            { "hair_honey_cascade", Need(hair: 14, yellow: 4, red: 2, lace: 1) },
            { "hair_sakura_bow", Need(hair: 14, red: 4, lace: 3) },
            { "hair_grape_gloss", Need(hair: 14, blue: 3, red: 2, black: 1) },
            { "hair_coral_wings", Need(hair: 14, red: 3, yellow: 2, lace: 2) },
            { "hair_navy_curl", Need(hair: 14, blue: 3, black: 3) },
            { "hair_cream_twins", Need(hair: 14, yellow: 2, red: 3, lace: 2) },
            { "hair_tea_crown", Need(hair: 14, black: 2, yellow: 2, lace: 3) },
            { "hair_mint_hook", Need(hair: 14, blue: 4, yellow: 1, lace: 1) },
            { "hair_lilac_streak", Need(hair: 14, blue: 3, red: 2, lace: 2) },
            { "hair_berry", Need(hair: 5, red: 3) },
            { "hair_ink", Need(hair: 5, black: 3, yellow: 1) },
            { "hair_coral", Need(hair: 5, red: 2, yellow: 1) },
            { "hair_matcha", Need(hair: 5, yellow: 2, blue: 1) },
            { "hair_glacier", Need(hair: 5, blue: 2, yellow: 1) },
            { "hair_sakura", Need(hair: 5, red: 2, lace: 1) },
            { "hair_jewel", Need(hair: 5, blue: 2, red: 1, yellow: 1) },
            { "hair_maple_beret", Need(hair: 5, red: 2, yellow: 2, black: 1) },
            { "hair_peach_bun", Need(hair: 5, red: 2, yellow: 1) },
            { "hair_cafe_tails", Need(hair: 5, red: 1, yellow: 2, black: 1) },
            { "hair_tennis_pony", Need(hair: 5, yellow: 3) },
            { "hair_sea_bob", Need(hair: 5, blue: 3) },
            { "wing_aqua", Need(cloth: 3, blue: 2, lace: 2, star: 1) }, // L18 首款翅膀图纸：轻量起步体验背饰制作
            { "wing_rose", Need(cloth: 4, red: 3, yellow: 1, lace: 4, star: 5) },
            { "wing_wisteria", Need(cloth: 4, red: 2, blue: 3, lace: 4, star: 5) },
            { "wing_sunflower", Need(cloth: 4, yellow: 4, lace: 4, star: 5) },
            { "wing_sea", Need(cloth: 4, blue: 2, red: 2, yellow: 1, lace: 4, star: 5) },
            { "wing_sakura", Need(cloth: 4, red: 4, lace: 4, star: 5) },
            { "wing_plum", Need(cloth: 4, red: 2, blue: 2, yellow: 1, lace: 4, star: 5) },
            { "wing_pearl", Need(cloth: 4, yellow: 1, blue: 1, lace: 4, star: 5) },
            { "wing_moon", Need(cloth: 4, blue: 2, yellow: 2, lace: 4, star: 5) },
            { "wing_mint", Need(cloth: 4, blue: 3, yellow: 2, lace: 4, star: 5) },
            { "wing_lilac", Need(cloth: 4, red: 2, blue: 2, lace: 4, star: 5) },
            { "wing_glacier", Need(cloth: 4, blue: 4, yellow: 2, lace: 4, star: 5) },
            { "wing_cocoa", Need(cloth: 4, yellow: 2, black: 2, lace: 4, star: 5) },
            // === Phase 1 新增 119 件工坊配方（54 裙 + 54 发 + 11 翅）===
            { "lolita_cream_berry", Need(cloth: 8, red: 2, blue: 3, lace: 1) },
            { "lolita_mint_lace", Need(cloth: 8, yellow: 2, blue: 2, lace: 2) },
            { "lolita_sky_bow", Need(cloth: 8, yellow: 2, blue: 2, lace: 1) },
            { "lolita_grape_velvet", Need(cloth: 8, red: 1, blue: 4, lace: 2) },
            { "lolita_honey_cake", Need(cloth: 8, red: 2, yellow: 3, lace: 1) },
            { "lolita_cocoa_ribbon", Need(cloth: 8, red: 2, yellow: 2, black: 1, lace: 2) },
            { "lolita_cherry_heart", Need(cloth: 8, red: 4, yellow: 1, lace: 2) },
            { "lolita_moon_pearl", Need(cloth: 8, yellow: 1, lace: 3) },
            { "lolita_ink_rose", Need(cloth: 8, black: 4, lace: 2) },
            { "pinafore_sky_denim", Need(cloth: 8, yellow: 2, blue: 2, lace: 1) },
            { "pinafore_berry_check", Need(cloth: 8, red: 4, yellow: 1, lace: 1) },
            { "pinafore_lemon_sun", Need(cloth: 8, red: 2, yellow: 3, lace: 1) },
            { "pinafore_cocoa_latte", Need(cloth: 8, red: 2, yellow: 2, black: 1, lace: 1) },
            { "pinafore_lilac_cat", Need(cloth: 8, red: 1, blue: 4, lace: 1) },
            { "pinafore_coral_peach", Need(cloth: 8, red: 4, yellow: 1, lace: 1) },
            { "pinafore_pine_plaid", Need(cloth: 8, yellow: 2, blue: 2, lace: 1) },
            { "pinafore_navy_school", Need(cloth: 8, blue: 2, black: 4, lace: 1) },
            { "pinafore_rose_milk", Need(cloth: 8, red: 2, blue: 3, lace: 1) },
            { "tennis_mint_soda", Need(cloth: 8, yellow: 2, blue: 2, lace: 1) },
            { "tennis_sakura_pink", Need(cloth: 8, red: 2, blue: 3, lace: 1) },
            { "tennis_lemon_spark", Need(cloth: 8, red: 2, yellow: 3, lace: 1) },
            { "tennis_sky_breeze", Need(cloth: 8, yellow: 2, blue: 2, lace: 1) },
            { "tennis_grape_pop", Need(cloth: 8, red: 1, blue: 4, lace: 1) },
            { "tennis_coral_flame", Need(cloth: 8, red: 4, yellow: 1, lace: 1) },
            { "tennis_cream_pearl", Need(cloth: 8, yellow: 1, lace: 3) },
            { "tennis_navy_star", Need(cloth: 8, blue: 2, black: 4, lace: 1) },
            { "tennis_matcha_leaf", Need(cloth: 8, yellow: 3, blue: 2, lace: 1) },
            { "gown_sakura_ball", Need(cloth: 8, red: 2, blue: 3, lace: 2) },
            { "gown_glacier_queen", Need(cloth: 8, yellow: 2, blue: 2, lace: 2) },
            { "gown_wisteria_dream", Need(cloth: 8, red: 1, blue: 4, lace: 2) },
            { "gown_sun_amber", Need(cloth: 8, red: 2, yellow: 3, lace: 2) },
            { "gown_emerald_sea", Need(cloth: 8, yellow: 2, blue: 2, lace: 2) },
            { "gown_ruby_star", Need(cloth: 8, red: 4, yellow: 1, lace: 2) },
            { "gown_ivory_angel", Need(cloth: 8, yellow: 1, lace: 3) },
            { "gown_midnight_gold", Need(cloth: 8, blue: 2, black: 4, lace: 2) },
            { "gown_peach_blossom", Need(cloth: 8, red: 3, lace: 2) },
            { "cape_berry_velvet", Need(cloth: 8, red: 4, yellow: 1, lace: 1) },
            { "cape_cream_snow", Need(cloth: 8, yellow: 1, lace: 3) },
            { "cape_cocoa_maple", Need(cloth: 8, red: 2, yellow: 2, black: 1, lace: 1) },
            { "cape_ice_blue", Need(cloth: 8, yellow: 2, blue: 2, lace: 1) },
            { "cape_pine_forest", Need(cloth: 8, yellow: 2, blue: 2, lace: 1) },
            { "cape_plum_night", Need(cloth: 8, red: 2, yellow: 2, black: 1, lace: 1) },
            { "cape_honey_camel", Need(cloth: 8, red: 2, yellow: 3, lace: 1) },
            { "cape_sakura_fluff", Need(cloth: 8, red: 2, blue: 3, lace: 1) },
            { "cape_ink_gold", Need(cloth: 8, black: 4, lace: 1) },
            { "silk_crimson_cloud", Need(cloth: 8, red: 4, yellow: 1, lace: 2) },
            { "silk_jade_lotus", Need(cloth: 8, yellow: 2, blue: 2, lace: 2) },
            { "silk_gold_lantern", Need(cloth: 8, red: 2, yellow: 3, lace: 2) },
            { "silk_porcelain_blue", Need(cloth: 8, yellow: 2, blue: 2, lace: 2) },
            { "silk_sakura_fan", Need(cloth: 8, red: 2, blue: 3, lace: 2) },
            { "silk_wisteria_mist", Need(cloth: 8, red: 1, blue: 4, lace: 2) },
            { "silk_ivory_pearl", Need(cloth: 8, yellow: 1, lace: 3) },
            { "silk_ink_gold", Need(cloth: 8, black: 4, lace: 2) },
            { "silk_coral_peach", Need(cloth: 8, red: 4, yellow: 1, lace: 2) },
            { "hair_bob_apricot", Need(hair: 9, red: 3, lace: 2) },
            { "hair_beret_apricot", Need(hair: 9, red: 3, lace: 2) },
            { "hair_pbow_apricot", Need(hair: 12, red: 3, lace: 2) },
            { "hair_flower_apricot", Need(hair: 12, red: 3, lace: 2) },
            { "hair_oriental_apricot", Need(hair: 12, red: 3, lace: 2) },
            { "hair_crown_apricot", Need(hair: 12, red: 3, lace: 2) },
            { "hair_buns_milktea", Need(hair: 9, red: 3, lace: 2) },
            { "hair_bob_milktea", Need(hair: 9, red: 3, lace: 2) },
            { "hair_pbow_milktea", Need(hair: 12, red: 3, lace: 2) },
            { "hair_pony_milktea", Need(hair: 9, red: 3, lace: 2) },
            { "hair_flower_milktea", Need(hair: 12, red: 3, lace: 2) },
            { "hair_braids_milktea", Need(hair: 9, red: 3, lace: 2) },
            { "hair_oriental_milktea", Need(hair: 12, red: 3, lace: 2) },
            { "hair_twintails_sakura", Need(hair: 9, red: 2, blue: 3, lace: 1) },
            { "hair_buns_sakura", Need(hair: 9, red: 2, blue: 3, lace: 1) },
            { "hair_bob_sakura", Need(hair: 9, red: 2, blue: 3, lace: 1) },
            { "hair_beret_sakura", Need(hair: 9, red: 2, blue: 3, lace: 1) },
            { "hair_pony_sakura", Need(hair: 9, red: 2, blue: 3, lace: 1) },
            { "hair_braids_sakura", Need(hair: 9, red: 2, blue: 3, lace: 1) },
            { "hair_crown_sakura", Need(hair: 12, red: 2, blue: 3, lace: 2) },
            { "hair_twintails_blue", Need(hair: 9, yellow: 2, blue: 2, lace: 1) },
            { "hair_buns_blue", Need(hair: 9, yellow: 2, blue: 2, lace: 1) },
            { "hair_beret_blue", Need(hair: 9, yellow: 2, blue: 2, lace: 1) },
            { "hair_pony_blue", Need(hair: 9, yellow: 2, blue: 2, lace: 1) },
            { "hair_flower_blue", Need(hair: 12, yellow: 2, blue: 2, lace: 2) },
            { "hair_braids_blue", Need(hair: 9, yellow: 2, blue: 2, lace: 1) },
            { "hair_oriental_blue", Need(hair: 12, yellow: 2, blue: 2, lace: 2) },
            { "hair_crown_blue", Need(hair: 12, yellow: 2, blue: 2, lace: 2) },
            { "hair_twintails_lilac", Need(hair: 9, red: 1, blue: 4, lace: 1) },
            { "hair_buns_lilac", Need(hair: 9, red: 1, blue: 4, lace: 1) },
            { "hair_bob_lilac", Need(hair: 9, red: 1, blue: 4, lace: 1) },
            { "hair_beret_lilac", Need(hair: 9, red: 1, blue: 4, lace: 1) },
            { "hair_pbow_lilac", Need(hair: 12, red: 1, blue: 4, lace: 2) },
            { "hair_pony_lilac", Need(hair: 9, red: 1, blue: 4, lace: 1) },
            { "hair_flower_lilac", Need(hair: 12, red: 1, blue: 4, lace: 2) },
            { "hair_oriental_lilac", Need(hair: 12, red: 1, blue: 4, lace: 2) },
            { "hair_twintails_mint", Need(hair: 9, yellow: 2, blue: 2, lace: 1) },
            { "hair_buns_mint", Need(hair: 9, yellow: 2, blue: 2, lace: 1) },
            { "hair_bob_mint", Need(hair: 9, yellow: 2, blue: 2, lace: 1) },
            { "hair_beret_mint", Need(hair: 9, yellow: 2, blue: 2, lace: 1) },
            { "hair_pbow_mint", Need(hair: 12, yellow: 2, blue: 2, lace: 2) },
            { "hair_pony_mint", Need(hair: 9, yellow: 2, blue: 2, lace: 1) },
            { "hair_braids_mint", Need(hair: 9, yellow: 2, blue: 2, lace: 1) },
            { "hair_oriental_mint", Need(hair: 12, yellow: 2, blue: 2, lace: 2) },
            { "hair_crown_mint", Need(hair: 12, yellow: 2, blue: 2, lace: 2) },
            { "hair_twintails_ink", Need(hair: 9, red: 2, yellow: 2, black: 1, lace: 1) },
            { "hair_buns_ink", Need(hair: 9, red: 2, yellow: 2, black: 1, lace: 1) },
            { "hair_bob_ink", Need(hair: 9, red: 2, yellow: 2, black: 1, lace: 1) },
            { "hair_beret_ink", Need(hair: 9, red: 2, yellow: 2, black: 1, lace: 1) },
            { "hair_pbow_ink", Need(hair: 12, red: 2, yellow: 2, black: 1, lace: 2) },
            { "hair_pony_ink", Need(hair: 9, red: 2, yellow: 2, black: 1, lace: 1) },
            { "hair_flower_ink", Need(hair: 12, red: 2, yellow: 2, black: 1, lace: 2) },
            { "hair_braids_ink", Need(hair: 9, red: 2, yellow: 2, black: 1, lace: 1) },
            { "hair_crown_ink", Need(hair: 12, red: 2, yellow: 2, black: 1, lace: 2) },
            { "wing_angel_gold", Need(cloth: 4, yellow: 4, lace: 4, star: 5) },
            { "wing_crystal_amethyst", Need(cloth: 4, red: 1, blue: 4, lace: 4, star: 5) },
            { "wing_lolita_rose", Need(cloth: 4, red: 2, blue: 3, lace: 4, star: 5) },
            { "wing_plush_honey", Need(cloth: 4, red: 2, yellow: 3, lace: 4, star: 5) },
            { "wing_plush_berry", Need(cloth: 4, red: 2, blue: 3, lace: 4, star: 5) },
            { "wing_star_aurora", Need(cloth: 4, yellow: 2, blue: 2, lace: 4, star: 5) },
            { "wing_sakura_peach", Need(cloth: 4, red: 2, blue: 3, lace: 4, star: 5) },
            { "wing_ice_crystal", Need(cloth: 4, yellow: 2, blue: 2, lace: 4, star: 5) },
            { "wing_butterfly_amber", Need(cloth: 4, red: 2, yellow: 3, lace: 4, star: 5) },
            { "wing_cloud_cotton", Need(cloth: 4, red: 2, blue: 3, lace: 4, star: 5) },
            { "wing_silk_crimson", Need(cloth: 4, red: 4, yellow: 1, lace: 4, star: 5) },
            // === 珠光三色扩展：12 款新增 3D 翅膀配方（12 模型 × 3 配色 = 36 翅）===
            { "wing_aqua_aurora", Need(cloth: 4, red: 1, blue: 3, lace: 4, star: 5) },
            { "wing_rose_champagne", Need(cloth: 4, red: 2, yellow: 3, lace: 4, star: 5) },
            { "wing_angel_sakura", Need(cloth: 4, red: 3, lace: 4, star: 4) },
            { "wing_crystal_emerald", Need(cloth: 4, yellow: 2, blue: 3, lace: 4, star: 4) },
            { "wing_lolita_sky", Need(cloth: 4, blue: 3, lace: 4, star: 5) },
            { "wing_plush_matcha", Need(cloth: 4, yellow: 3, blue: 2, lace: 4, star: 5) },
            { "wing_star_rose", Need(cloth: 4, red: 3, yellow: 1, lace: 4, star: 5) },
            { "wing_sakura_lilac", Need(cloth: 4, red: 2, blue: 3, lace: 4, star: 5) },
            { "wing_ice_sapphire", Need(cloth: 4, blue: 4, black: 1, lace: 4, star: 5) },
            { "wing_butterfly_jade", Need(cloth: 4, yellow: 2, blue: 3, lace: 4, star: 5) },
            { "wing_cloud_lavender", Need(cloth: 4, red: 2, blue: 3, lace: 4, star: 5) },
            { "wing_silk_azure", Need(cloth: 4, blue: 4, yellow: 1, lace: 4, star: 5) },
        };

        public enum Kind
        {
            Materials,
            Gift,
            DressBlueprint,
            HairBlueprint,
            WingBlueprint,
        }

        /// <summary>这一关结算时给什么。材料另由 MaterialsFor 算，因为染料要看玩家缺什么。</summary>
        public struct LevelReward
        {
            public Kind kind;
            public string itemId;
            public bool hard;
            /// <summary>该发图纸但这类图纸已经发完，改送一份难关的材料。</summary>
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
            var reward = new LevelReward { kind = Kind.Materials, hard = index % 10 == 0 };
            if (IsGiftLevel(index))
            {
                reward.kind = Kind.Gift;
                reward.itemId = Gifts[index - 1];
                return reward;
            }
            // 前 20 关全图纸起步节奏：单数关 L1..L19 发 10 张裙子图纸，L10/L20 发 2 张发型图纸，L18 发首张翅膀图纸
            if (index >= 1 && index <= 19 && index % 2 == 1)
                return Blueprint(reward, Kind.DressBlueprint, DressBlueprints, (index - 1) / 2);
            if (index == 10)
                return Blueprint(reward, Kind.HairBlueprint, HairBlueprints, 0);
            if (index == 18)
                return Blueprint(reward, Kind.WingBlueprint, WingBlueprints, 0);
            if (index == 20)
                return Blueprint(reward, Kind.HairBlueprint, HairBlueprints, 1);
            // L21–L1000 稳态长线节奏：每 50 关翅膀（20 张）、尾数 0 非 50 倍数发型（78 张）、尾数 5 裙子（98 张）
            if (index >= 25 && index % 50 == 0)
                return Blueprint(reward, Kind.WingBlueprint, WingBlueprints, index / 50);
            if (index >= 30 && index % 10 == 0)
            {
                int slot = 2 + (index - 30) / 10 - (index - 1) / 50;
                return Blueprint(reward, Kind.HairBlueprint, HairBlueprints, slot);
            }
            if (index >= 25 && index % 10 == 5)
                return Blueprint(reward, Kind.DressBlueprint, DressBlueprints, 10 + (index - 25) / 10);
            return reward;
        }

        static LevelReward Blueprint(LevelReward reward, Kind kind, string[] pool, int slot)
        {
            reward.kind = kind;
            reward.itemId = Pick(pool, slot);
            reward.bigPack = reward.itemId == null;
            return reward;
        }

        /// <summary>某类图纸的发放顺序，模拟「内容补齐后」的节奏时拿来当代表款。</summary>
        public static string[] PoolOf(Kind kind) =>
            kind == Kind.DressBlueprint ? DressBlueprints
            : kind == Kind.HairBlueprint ? HairBlueprints
            : kind == Kind.WingBlueprint ? WingBlueprints
            : new string[0];

        static string Pick(string[] pool, int slot) =>
            slot >= 0 && slot < pool.Length ? pool[slot] : null;

        /// <summary>
        /// 这一关掉的材料。种子固定在关卡号上；染料优先掉 shortage 里最缺的颜色，
        /// 拿到图纸后不会一直卡在一种染料上。shortage 可以传 null。
        /// asIfStocked 让图纸发完的关卡也按「有图纸」掉材料，只给模拟用。
        /// </summary>
        public static int[] MaterialsFor(int index, int[] shortage, bool asIfStocked = false)
        {
            var drop = new int[MatCount];
            if (IsGiftLevel(index)) return drop;
            // 第 1 关固定掉落首件「柠檬碎花裙」所需完整起步材料（布匹×2 + 柠黄染料×1），通关即进工坊亲手缝制首件新裙！
            if (index == 1)
            {
                drop[(int)CraftMat.Cloth] = 2;
                drop[(int)CraftMat.DyeYellow] = 1;
                return drop;
            }
            LevelReward reward = RewardFor(index);
            if (asIfStocked) reward.bigPack = false;
            var rng = new Random(index * 48271 + 7);

            // 一组 10 关大约产出布匹 10、发丝 5、染料 10、蕾丝 2、星砂 1。
            // 普通关 1 布 + 1 染料，双数关再加 1 发丝。难关、翅膀关和大礼包多 1 布、1 染料、蕾丝和星砂。
            bool rich = reward.hard || reward.bigPack || reward.kind == Kind.WingBlueprint;
            drop[(int)CraftMat.Cloth] = rich ? 2 : 1;
            drop[(int)CraftMat.Hair] = rich || index % 2 == 0 ? 1 : 0;
            int dyes = rich ? 2 : 1;
            int lastDye = -1;
            for (int i = 0; i < dyes; i++)
            {
                int dye = PickDye(rng, shortage, lastDye);
                drop[dye] += 1;
                lastDye = dye;
            }
            if (rich)
            {
                drop[(int)CraftMat.Lace] += 1;
                drop[(int)CraftMat.Stardust] += 1;
            }
            else if (rng.NextDouble() < 0.15)
            {
                drop[(int)CraftMat.Lace] += 1;
            }
            return drop;
        }

        static int PickDye(Random rng, int[] shortage, int skip)
        {
            int first = (int)CraftMat.DyeRed;
            int last = (int)CraftMat.DyeBlack;
            if (shortage != null && rng.NextDouble() < 0.7)
            {
                int best = -1;
                for (int m = first; m <= last; m++)
                {
                    if (m == skip || shortage[m] <= 0) continue;
                    if (best < 0 || shortage[m] > shortage[best]) best = m;
                }
                if (best >= 0) return best;
            }
            int pick;
            do pick = rng.Next(first, last + 1);
            while (pick == skip);
            return pick;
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
