using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 全衣柜 3D 外观与双排选发单一真源（Phase 1 千关全量资产映射）：
    /// - 12 尊独立雕塑混元 3D 发型头模 × 7 颗标准高光泽发色糖珠 = 84 款发型（100% 兼容旧版 30 款 ID）；
    /// - 12 款独立雕塑混元 3D 翅膀/背饰 × 3 珠光染色 = 36 款翅膀（100% 兼容旧版 24 款 ID）；
    /// - 120 款连衣裙映射至 12 大 3D 廓形家族（6 套 Resources 招牌廓形 + 6 套 ArtCdn 全新混元 3D 廓形），
    ///   同步支撑 PaperDoll3DStage、BoardView、DressUp 双排选发与 LevelCatalog CIELAB+廓形多样性挑盘！
    /// </summary>
    public static class WardrobeStyleCatalog
    {
        public sealed class HairColorBead
        {
            public int index;
            public string id;
            public string displayName;
            public Color swatchColor;
            public Color dyeMain;
            public Color dyeShadow;
        }

        public sealed class HairStyleGroup
        {
            public int index;
            public string headModelId;
            public string displayName;
            public bool isArtCdn;
            public string packId;
            public string iconAssetName;
            public string[] variantIds; // 长度严格为 7，对应 HairBeads[0..6]
        }

        public struct HairDyeVisual
        {
            public string headModelId;
            public bool isArtCdn;
            public string packId;
            public bool useOriginalTex;
            public float baseLuma;
            public Color dyeMain;
            public Color dyeShadow;
            public int groupIndex;
            public int beadIndex;
        }

        public struct WingVisual
        {
            public string wingModelId;
            public bool isArtCdn;
            public string packId;
            public bool useOriginalTex;
            public Color tintColor;
        }

        public struct DressVisual
        {
            public string silhouetteId; // "sailor_puff"|"peterpan_puff"|"sleeveless_a"|"tiered_cake"|"lolita_bell"|"pinafore_overall" 或 6 套 ArtCdn "dress_*"
            public bool isArtCdn;
            public string packId;       // null (Resources) 或 "dresses_wave2"
            public bool sleeveless;
            public bool useOriginalTex;
            public Color tintColor;
            public string patternHint;
        }

        static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;

        public static readonly HairColorBead[] HairBeads =
        {
            new HairColorBead { index = 0, id = "apricot",  displayName = "蜜杏", swatchColor = Hex("#F4B888"), dyeMain = Hex("#F4B888"), dyeShadow = Hex("#CA865A") },
            new HairColorBead { index = 1, id = "milktea",  displayName = "奶茶", swatchColor = Hex("#CCA27E"), dyeMain = Hex("#CCA27E"), dyeShadow = Hex("#9E7454") },
            new HairColorBead { index = 2, id = "sakura",   displayName = "樱粉", swatchColor = Hex("#F49CB8"), dyeMain = Hex("#F49CB8"), dyeShadow = Hex("#D06A8E") },
            new HairColorBead { index = 3, id = "starblue", displayName = "星蓝", swatchColor = Hex("#6EA8DE"), dyeMain = Hex("#6EA8DE"), dyeShadow = Hex("#467CB8") },
            new HairColorBead { index = 4, id = "wisteria", displayName = "紫藤", swatchColor = Hex("#C0A2E8"), dyeMain = Hex("#C0A2E8"), dyeShadow = Hex("#9272C4") },
            new HairColorBead { index = 5, id = "mint",     displayName = "薄荷", swatchColor = Hex("#6EC4B4"), dyeMain = Hex("#6EC4B4"), dyeShadow = Hex("#46988E") },
            new HairColorBead { index = 6, id = "cocoa",    displayName = "墨黑", swatchColor = Hex("#484458"), dyeMain = Hex("#484458"), dyeShadow = Hex("#2B283A") },
        };

        public static readonly HairStyleGroup[] HairGroups =
        {
            MakeHeadGroup(0,  "hair_apricot",       "甜美侧尾", false, new[] { "hair_apricot", "hair_milktea", "hair_pink", "hair_denim", "hair_wisteria", "hair_coral", "hair_caramel" }),
            MakeHeadGroup(1,  "hair_milktea_long",  "波浪双结", false, new[] { "hair_honey_cascade", "hair_milktea_long", "hair_coral_wings", "hair_ice_wave", "hair_grape_gloss", "hair_mint_hook", "hair_navy_curl" }),
            MakeHeadGroup(2,  "head_twin_tails",    "甜心双尾", true,  new[] { "hair_cream_twins", "hair_cafe_tails", "hair_twintails_sakura", "hair_twintails_blue", "hair_twintails_lilac", "hair_twintails_mint", "hair_twintails_ink" }),
            MakeHeadGroup(3,  "head_double_buns",   "活力双丸", true,  new[] { "hair_peach_bun", "hair_buns_milktea", "hair_buns_sakura", "hair_buns_blue", "hair_buns_lilac", "hair_buns_mint", "hair_buns_ink" }),
            MakeHeadGroup(4,  "head_french_bob",    "法式短发", true,  new[] { "hair_bob_apricot", "hair_bob_milktea", "hair_bob_sakura", "hair_sea_bob", "hair_bob_lilac", "hair_bob_mint", "hair_bob_ink" }),
            MakeHeadGroup(5,  "head_maple_beret",   "枫叶贝雷", true,  new[] { "hair_beret_apricot", "hair_maple_beret", "hair_beret_sakura", "hair_beret_blue", "hair_beret_lilac", "hair_beret_mint", "hair_beret_ink" }),
            MakeHeadGroup(6,  "head_princess_bow",  "甜结长发", true,  new[] { "hair_pbow_apricot", "hair_pbow_milktea", "hair_sakura_bow", "hair_glacier", "hair_pbow_lilac", "hair_pbow_mint", "hair_pbow_ink" }),
            MakeHeadGroup(7,  "head_high_pony",     "高马尾",   true,  new[] { "hair_tennis_pony", "hair_pony_milktea", "hair_pony_sakura", "hair_pony_blue", "hair_pony_lilac", "hair_pony_mint", "hair_pony_ink" }),
            MakeHeadGroup(8,  "head_flower_crown",  "花环卷发", true,  new[] { "hair_flower_apricot", "hair_flower_milktea", "hair_sakura", "hair_flower_blue", "hair_flower_lilac", "hair_matcha", "hair_flower_ink" }),
            MakeHeadGroup(9,  "head_twin_braids",   "甜美双辫", true,  new[] { "hair_baguette", "hair_braids_milktea", "hair_braids_sakura", "hair_braids_blue", "hair_lilac_streak", "hair_braids_mint", "hair_braids_ink" }),
            MakeHeadGroup(10, "head_oriental_buns", "香鬓双丸", true,  new[] { "hair_oriental_apricot", "hair_oriental_milktea", "hair_berry", "hair_oriental_blue", "hair_oriental_lilac", "hair_oriental_mint", "hair_ink" }),
            MakeHeadGroup(11, "head_royal_crown",   "金冠长卷", true,  new[] { "hair_crown_apricot", "hair_tea_crown", "hair_crown_sakura", "hair_crown_blue", "hair_jewel", "hair_crown_mint", "hair_crown_ink" }),
        };

        // 旧版 30 款发型的标志性微调发色覆盖（100% 保留老玩家熟悉的原发色质感！）
        static readonly Dictionary<string, (Color main, Color shadow, bool orig)> LegacyHairColorOverrides =
            new Dictionary<string, (Color, Color, bool)>
        {
            { "hair_apricot",       (Color.white,      Color.white,      true)  },
            { "hair_milktea_long",  (Color.white,      Color.white,      true)  },
            { "hair_milktea",       (Hex("#CCA27E"),   Hex("#A27756"),   false) },
            { "hair_denim",         (Hex("#6E90B8"),   Hex("#4C6B94"),   false) },
            { "hair_pink",          (Hex("#F49CB8"),   Hex("#D46D90"),   false) },
            { "hair_wisteria",      (Hex("#C6ACE8"),   Hex("#9B7EC9"),   false) },
            { "hair_caramel",       (Hex("#C8824C"),   Hex("#985A2E"),   false) },
            { "hair_sea_bob",       (Hex("#5CA4D8"),   Hex("#3B7CB4"),   false) },
            { "hair_coral_wings",   (Hex("#F08E7A"),   Hex("#C96354"),   false) },
            { "hair_baguette",      (Hex("#E4A862"),   Hex("#BA7B3C"),   false) },
            { "hair_berry",         (Hex("#B06B74"),   Hex("#82444F"),   false) },
            { "hair_sakura",        (Hex("#F6B6C6"),   Hex("#D688A0"),   false) },
            { "hair_ink",           (Hex("#44465A"),   Hex("#2B2D3E"),   false) },
            { "hair_jewel",         (Hex("#A484CA"),   Hex("#7A5BA4"),   false) },
            { "hair_peach_bun",     (Hex("#F5C6AE"),   Hex("#D4987E"),   false) },
            { "hair_glacier",       (Hex("#A6D4EE"),   Hex("#78AED2"),   false) },
            { "hair_maple_beret",   (Hex("#A66248"),   Hex("#783F2C"),   false) },
            { "hair_tennis_pony",   (Hex("#F2D278"),   Hex("#CFA44B"),   false) },
            { "hair_coral",         (Hex("#F2847C"),   Hex("#CA5A56"),   false) },
            { "hair_ice_wave",      (Hex("#84C6F2"),   Hex("#589AD2"),   false) },
            { "hair_honey_cascade", (Hex("#EEA452"),   Hex("#C67730"),   false) },
            { "hair_grape_gloss",   (Hex("#7E5CA8"),   Hex("#583A84"),   false) },
            { "hair_lilac_streak",  (Hex("#CBB0F0"),   Hex("#9E7ED0"),   false) },
            { "hair_navy_curl",     (Hex("#4B6494"),   Hex("#314672"),   false) },
            { "hair_mint_hook",     (Hex("#66BCC0"),   Hex("#42949C"),   false) },
            { "hair_cream_twins",   (Hex("#F4E2B8"),   Hex("#D0B482"),   false) },
            { "hair_sakura_bow",    (Hex("#F49AB6"),   Hex("#D26B8D"),   false) },
            { "hair_tea_crown",     (Hex("#78584A"),   Hex("#52392E"),   false) },
            { "hair_cafe_tails",    (Hex("#8E6550"),   Hex("#644232"),   false) },
            { "hair_matcha",        (Hex("#8EB46A"),   Hex("#668A46"),   false) },
        };

        // 36 款翅膀（12 尊独立雕塑混元 3D 模型 × 3 珠光配色）
        static readonly Dictionary<string, WingVisual> WingCatalog = new Dictionary<string, WingVisual>
        {
            // 2 套基础 Resources 翅膀（6 款）
            { "wing_aqua",             MakeWing("wing_aqua",           false, true,  Color.white) },
            { "wing_glacier",          MakeWing("wing_aqua",           false, false, Hex("#B8E6FF")) },
            { "wing_aqua_aurora",      MakeWing("wing_aqua",           false, false, Hex("#C6A8FF")) },
            { "wing_rose",             MakeWing("wing_rose",           false, true,  Color.white) },
            { "wing_plum",             MakeWing("wing_rose",           false, false, Hex("#C88CE2")) },
            { "wing_rose_champagne",   MakeWing("wing_rose",           false, false, Hex("#FFE2AE")) },

            // 10 套 ArtCdn/Wings 混元 3D 翅膀/背饰（30 款）
            { "wing_pearl",            MakeWing("wing_angel_feather",  true,  true,  Color.white) },
            { "wing_angel_gold",       MakeWing("wing_angel_feather",  true,  false, Hex("#FFE6A8")) },
            { "wing_angel_sakura",     MakeWing("wing_angel_feather",  true,  false, Hex("#FFC8DC")) },
            { "wing_sea",              MakeWing("wing_crystal_fairy",  true,  true,  Color.white) },
            { "wing_crystal_amethyst", MakeWing("wing_crystal_fairy",  true,  false, Hex("#D8B4FF")) },
            { "wing_crystal_emerald",  MakeWing("wing_crystal_fairy",  true,  false, Hex("#9AF2D4")) },
            { "wing_lolita_rose",      MakeWing("wing_lolita_bow",     true,  true,  Color.white) },
            { "wing_cocoa",            MakeWing("wing_lolita_bow",     true,  false, Hex("#C89B7E")) },
            { "wing_lolita_sky",       MakeWing("wing_lolita_bow",     true,  false, Hex("#9FD4FF")) },
            { "wing_plush_honey",      MakeWing("wing_plush_bear",     true,  true,  Color.white) },
            { "wing_plush_berry",      MakeWing("wing_plush_bear",     true,  false, Hex("#FFBFD4")) },
            { "wing_plush_matcha",     MakeWing("wing_plush_bear",     true,  false, Hex("#BCE8A8")) },
            { "wing_moon",             MakeWing("wing_star_halo",      true,  true,  Color.white) },
            { "wing_star_aurora",      MakeWing("wing_star_halo",      true,  false, Hex("#C8F0FF")) },
            { "wing_star_rose",        MakeWing("wing_star_halo",      true,  false, Hex("#FFB8D4")) },
            { "wing_sakura",           MakeWing("wing_sakura_petal",   true,  true,  Color.white) },
            { "wing_sakura_peach",     MakeWing("wing_sakura_petal",   true,  false, Hex("#FFC6B2")) },
            { "wing_sakura_lilac",     MakeWing("wing_sakura_petal",   true,  false, Hex("#D4BEFF")) },
            { "wing_ice_crystal",      MakeWing("wing_ice_snowflake",  true,  true,  Color.white) },
            { "wing_mint",             MakeWing("wing_ice_snowflake",  true,  false, Hex("#A8F2DC")) },
            { "wing_ice_sapphire",     MakeWing("wing_ice_snowflake",  true,  false, Hex("#8EC4FF")) },
            { "wing_wisteria",         MakeWing("wing_butterfly_cape", true,  true,  Color.white) },
            { "wing_butterfly_amber",  MakeWing("wing_butterfly_cape", true,  false, Hex("#FFD286")) },
            { "wing_butterfly_jade",   MakeWing("wing_butterfly_cape", true,  false, Hex("#8CE6C8")) },
            { "wing_cloud_cotton",     MakeWing("wing_cloud_rainbow",  true,  true,  Color.white) },
            { "wing_sunflower",        MakeWing("wing_cloud_rainbow",  true,  false, Hex("#FFE8A6")) },
            { "wing_cloud_lavender",   MakeWing("wing_cloud_rainbow",  true,  false, Hex("#CEB8FF")) },
            { "wing_lilac",            MakeWing("wing_silk_ribbons",   true,  true,  Color.white) },
            { "wing_silk_crimson",     MakeWing("wing_silk_ribbons",   true,  false, Hex("#FF8EA4")) },
            { "wing_silk_azure",       MakeWing("wing_silk_ribbons",   true,  false, Hex("#94D8FF")) },
        };

        // 6 套全新 ArtCdn/Dresses 混元 3D 廓形绑定表（覆盖全部 54 款新裙 + 24 款升级旧裙 = 78 款！）
        static readonly HashSet<string> ArtCdnLolitaIds = new HashSet<string>
        {
            "lilac_lace", "peach_dance", "rose_velvet", "ruby_heart", "lavender_star", "sakura_bloom", "rose_wine",
            "lolita_cream_berry", "lolita_mint_lace", "lolita_sky_bow", "lolita_grape_velvet", "lolita_honey_cake",
            "lolita_cocoa_ribbon", "lolita_cherry_heart", "lolita_moon_pearl", "lolita_ink_rose",
        };

        static readonly HashSet<string> ArtCdnPinaforeIds = new HashSet<string>
        {
            "apple_denim", "hawthorn_jumper", "matcha_pinafore", "mint_apron", "cream_cat", "cream_cloud", "cream_collar", "honey_bow",
            "pinafore_sky_denim", "pinafore_berry_check", "pinafore_lemon_sun", "pinafore_cocoa_latte", "pinafore_lilac_cat",
            "pinafore_coral_peach", "pinafore_pine_plaid", "pinafore_navy_school", "pinafore_rose_milk",
        };

        static readonly HashSet<string> ArtCdnTennisIds = new HashSet<string>
        {
            "tennis_dress",
            "tennis_mint_soda", "tennis_sakura_pink", "tennis_lemon_spark", "tennis_sky_breeze", "tennis_grape_pop",
            "tennis_coral_flame", "tennis_cream_pearl", "tennis_navy_star", "tennis_matcha_leaf",
        };

        static readonly HashSet<string> ArtCdnPrincessIds = new HashSet<string>
        {
            "night_gown", "sapphire_star", "wisteria_jewel", "glacier_gold", "ivory_pearl",
            "gown_sakura_ball", "gown_glacier_queen", "gown_wisteria_dream", "gown_sun_amber", "gown_emerald_sea",
            "gown_ruby_star", "gown_ivory_angel", "gown_midnight_gold", "gown_peach_blossom",
        };

        static readonly HashSet<string> ArtCdnWinterCapeIds = new HashSet<string>
        {
            "snow_coat", "camel_cape", "maple_coat", "pine_velvet",
            "cape_berry_velvet", "cape_cream_snow", "cape_cocoa_maple", "cape_ice_blue", "cape_pine_forest",
            "cape_plum_night", "cape_honey_camel", "cape_sakura_fluff", "cape_ink_gold",
        };

        static readonly HashSet<string> ArtCdnCheongsamIds = new HashSet<string>
        {
            "camellia", "festival_lantern", "festival_matcha", "festival_hydrangea",
            "silk_crimson_cloud", "silk_jade_lotus", "silk_gold_lantern", "silk_porcelain_blue", "silk_sakura_fan",
            "silk_wisteria_mist", "silk_ivory_pearl", "silk_ink_gold", "silk_coral_peach",
        };

        // 重建后 6 套 Wave-2 廓形的 <id>_albedo 均为中性近白底图，全部走 ItemDef.accent 三区染色，不再保留「原图直出」款
        static readonly HashSet<string> ArtCdnDressOriginalTexIds = new HashSet<string>();

        // 22 款已在 Resources/Dress3D/Board25D/ 内的首发棋盘裙（其余 74 款 boardEligible 棋盘裙走 ArtCdn/Board25D/）
        static readonly HashSet<string> ResourcesBoard25DDresses = new HashSet<string>
        {
            "teal_sailor", "black_ribbon", "pink_gingham", "lemon_print", "orange_slice", "ivory_lace",
            "strawberry", "grape_school", "mint_bow", "sky_dot", "cherry_red", "navy_stripe",
            "peach_puff", "lilac_lace", "matcha_pinafore", "coral_sun", "cocoa_check",
            "lavender_star", "cream_cloud", "blueberry", "rose_velvet", "honey_bow",
        };

        static readonly Dictionary<string, (int groupIdx, int beadIdx)> HairLookup = BuildHairLookup();

        static HairStyleGroup MakeHeadGroup(int index, string headModelId, string displayName, bool isArtCdn, string[] variants)
        {
            return new HairStyleGroup
            {
                index = index,
                headModelId = headModelId,
                displayName = displayName,
                isArtCdn = isArtCdn,
                packId = isArtCdn ? headModelId : null,
                iconAssetName = isArtCdn ? headModelId + "_icon" : null,
                variantIds = variants,
            };
        }

        static WingVisual MakeWing(string modelId, bool isArtCdn, bool useOrig, Color tint)
        {
            return new WingVisual
            {
                wingModelId = modelId,
                isArtCdn = isArtCdn,
                packId = isArtCdn ? "wings_wave2" : null,
                useOriginalTex = useOrig,
                tintColor = tint,
            };
        }

        static Dictionary<string, (int, int)> BuildHairLookup()
        {
            var map = new Dictionary<string, (int, int)>(96);
            for (int g = 0; g < HairGroups.Length; g++)
            {
                string[] vars = HairGroups[g].variantIds;
                for (int b = 0; b < vars.Length; b++)
                    map[vars[b]] = (g, b);
            }
            return map;
        }

        // ============================================================ 公共查询 API（供 DressUp 双排选发、PaperDoll3DStage、BoardView 与 LevelCatalog 共享）

        public static HairStyleGroup FindHairGroupByItemId(string itemId, out int colorIndex)
        {
            string id = GameDatabase.CanonicalId(itemId);
            if (!string.IsNullOrEmpty(id) && HairLookup.TryGetValue(id, out var loc))
            {
                colorIndex = loc.beadIdx;
                return HairGroups[loc.groupIdx];
            }
            colorIndex = 0;
            return HairGroups[0];
        }

        public static HairStyleGroup FindHairGroup(string headModelId)
        {
            for (int i = 0; i < HairGroups.Length; i++)
            {
                if (HairGroups[i].headModelId == headModelId)
                    return HairGroups[i];
            }
            return HairGroups[0];
        }

        public static string FindHairItemId(string headModelId, int colorIndex)
        {
            HairStyleGroup group = FindHairGroup(headModelId);
            int idx = Mathf.Clamp(colorIndex, 0, group.variantIds.Length - 1);
            return group.variantIds[idx];
        }

        public static ItemDef FindHairItem(GameDatabase db, string headModelId, int colorIndex)
        {
            if (db == null) return null;
            return db.Find(FindHairItemId(headModelId, colorIndex));
        }

        public static bool TryGetHairDye(string itemId, out HairDyeVisual visual)
        {
            string id = GameDatabase.CanonicalId(itemId);
            if (string.IsNullOrEmpty(id) || !HairLookup.TryGetValue(id, out var loc))
            {
                visual = new HairDyeVisual
                {
                    headModelId = "hair_apricot",
                    isArtCdn = false,
                    packId = null,
                    useOriginalTex = true,
                    baseLuma = 0.820f,
                    dyeMain = Color.white,
                    dyeShadow = Color.gray,
                    groupIndex = 0,
                    beadIndex = 0,
                };
                return false;
            }

            HairStyleGroup group = HairGroups[loc.groupIdx];
            HairColorBead bead = HairBeads[loc.beadIdx];
            float baseLuma = group.headModelId == "hair_milktea_long" ? 0.700f : 0.800f;

            // 10 款新 ArtCdn 头模统一以「暖杏金」为原生贴图基底，因此 bead 0 可直出无损原图！
            bool orig = group.isArtCdn && loc.beadIdx == 0 && !LegacyHairColorOverrides.ContainsKey(id);
            Color mainCol = bead.dyeMain;
            Color shdCol = bead.dyeShadow;

            if (LegacyHairColorOverrides.TryGetValue(id, out var ov))
            {
                orig = ov.orig;
                if (!orig)
                {
                    mainCol = ov.main;
                    shdCol = ov.shadow;
                }
            }

            visual = new HairDyeVisual
            {
                headModelId = group.headModelId,
                isArtCdn = group.isArtCdn,
                packId = group.packId,
                useOriginalTex = orig,
                baseLuma = baseLuma,
                dyeMain = mainCol,
                dyeShadow = shdCol,
                groupIndex = loc.groupIdx,
                beadIndex = loc.beadIdx,
            };
            return true;
        }

        public static bool TryGetWingVisual(string itemId, out WingVisual visual)
        {
            string id = GameDatabase.CanonicalId(itemId);
            if (!string.IsNullOrEmpty(id) && WingCatalog.TryGetValue(id, out visual))
                return true;

            visual = MakeWing("wing_aqua", false, true, Color.white);
            return false;
        }

        public static bool TryGetArtCdnDressVisual(ItemDef dress, out DressVisual visual)
        {
            string id = dress != null && !string.IsNullOrEmpty(dress.id) ? GameDatabase.CanonicalId(dress.id) : "";
            string sil = null;
            bool sleeveless = false;

            if (ArtCdnLolitaIds.Contains(id))            { sil = "dress_lolita_bell";     sleeveless = false; }
            else if (ArtCdnPinaforeIds.Contains(id))     { sil = "dress_pinafore_jumper"; sleeveless = false; }
            else if (ArtCdnTennisIds.Contains(id))       { sil = "dress_tennis_pleat";    sleeveless = false; }
            else if (ArtCdnPrincessIds.Contains(id))     { sil = "dress_princess_gown";   sleeveless = false; }
            else if (ArtCdnWinterCapeIds.Contains(id))   { sil = "dress_winter_cape";     sleeveless = false; }
            else if (ArtCdnCheongsamIds.Contains(id))    { sil = "dress_cheongsam_silk";  sleeveless = false; }

            if (sil == null)
            {
                visual = default;
                return false;
            }

            bool orig = ArtCdnDressOriginalTexIds.Contains(id);
            Color tint = orig ? Color.white : (dress != null ? dress.accent : Color.white);
            visual = new DressVisual
            {
                silhouetteId = sil,
                isArtCdn = true,
                packId = "dresses_wave2",
                sleeveless = sleeveless,
                useOriginalTex = orig,
                tintColor = tint,
                // 旗袍永远使用自带刺绣线稿 albedo；其余 5 套与 tpl_* 共享 6 槽 UV 图集，可直接套 tpl_base_<pattern>
                patternHint = sil == "dress_cheongsam_silk" ? "solid" : PatternKeyOf(id),
            };
            return true;
        }

        /// <summary>
        /// 全 120 款连衣裙共享的面料花纹规则（玩偶 3D 换装与 Blender Board25D/Icons 渲染严格一致）：
        /// 返回 "stripe" | "plaid" | "gingham" | "heart" | "lace" | "polka" | "solid"。
        /// </summary>
        public static string PatternKeyOf(string dressId)
        {
            string id = dressId ?? "";
            if (id.Contains("stripe") || id.Contains("sailor") || id.Contains("navy") || id.Contains("tennis"))
                return "stripe";
            if (id.Contains("plaid"))
                return "plaid";
            if (id.Contains("check") || id.Contains("gingham") || id.Contains("school"))
                return "gingham";
            if (id.Contains("heart") || id.Contains("ruby") || id.Contains("rose") || id.Contains("peach") || id.Contains("cherry"))
                return "heart";
            if (id.Contains("lace") || id.Contains("lilac") || id.Contains("wisteria") || id.Contains("ivory") || id.Contains("pearl"))
                return "lace";
            if (id.Contains("dot") || id.Contains("star") || id.Contains("candy") || id.Contains("berry")
                || id.Contains("sakura") || id.Contains("cat") || id.Contains("cloud") || id.Contains("jewel")
                || id.Contains("fruit"))
                return "polka";
            return "solid";
        }

        /// <summary>返回连衣裙所属 12 大廓形家族键，供 LevelCatalog CIELAB + 廓形多样性挑盘使用！</summary>
        public static string SilhouetteKeyOf(ItemDef dress)
        {
            if (dress == null || string.IsNullOrEmpty(dress.id)) return "sailor_puff";
            if (TryGetArtCdnDressVisual(dress, out DressVisual cdnVis))
                return cdnVis.silhouetteId;
            PaperDoll3DStage.ResolveDressStyle(dress, out string arch, out _, out _, out _, out _, out _, out _);
            return arch;
        }

        public static bool IsResourcesBoard25D(string dressId)
        {
            return !string.IsNullOrEmpty(dressId) && ResourcesBoard25DDresses.Contains(GameDatabase.CanonicalId(dressId));
        }

        /// <summary>
        /// 返回物品卡片图标的颜色修饰。
        /// 全 240 件装扮（120 裙 + 84 染发 + 36 珠光翅膀）均已独立烘焙真实 3D 棚拍配色图与干净白边，
        /// 统一返回纯白避免二次叠色发脏或污染白边贴纸描边。
        /// </summary>
        public static Color ResolveIconTint(ItemDef item) => Color.white;

        /// <summary>
        /// 统一零白闪 UI 图标绑定器（供 DressUp / Workshop / Reward / Quest / CheckIn / CraftCelebrate 全屏共用）：
        /// 全量 240 件装扮 100% 绑定专属 3D 棚拍配色图标（首发资源 0ms 同步兜底，ArtCdn 自动 0.18s 淡入，绝不上屏旧版 2D 简笔画）。
        /// </summary>
        public static void BindItemIconZeroFlash(Image target, ItemDef item) =>
            BindItemIconZeroFlash(target, item, Color.white);

        public static void BindItemIconZeroFlash(Image target, ItemDef item, Color stateTint)
        {
            if (target == null || item == null) return;
            target.color = ResolveIconTint(item) * stateTint;

            if (item.slot == ItemSlot.Dress)
            {
                Sprite immediate = item.ResolveIcon();
                if (IsResourcesBoard25D(item.id) && immediate != null)
                {
                    target.sprite = immediate;
                    return;
                }
                // 只把 3D 棚拍图（Board25D 缓存命中）当作同步兜底；旧版扁平 2D 简笔 item.icon 一律不再上屏。
                Sprite studioFallback = immediate != null && immediate != item.icon ? immediate : null;
                ArtPackLoader.BindDressIcon(target, item.id, studioFallback);
                return;
            }

            if (item.slot == ItemSlot.Hair)
            {
                // 仅首发 2 款原色头模（hair_apricot / hair_milktea_long）可取 Resources 0ms 同步兜底；
                // 其余 82 款发色全部按 item.id 精准拉取专属染发 3D 棚拍图，杜绝串色或闪旧 2D 图！
                Sprite starterFallback = item.id == "hair_apricot" || item.id == "hair_milktea_long"
                    ? Resources.Load<Sprite>("Dress3D/Board25D/head_" + item.id + "_icon")
                    : null;
                ArtPackLoader.BindItemIcon(target, item.id, starterFallback);
                return;
            }

            if (item.slot == ItemSlot.Wings)
            {
                Sprite starterFallback = item.id == "wing_aqua" || item.id == "wing_rose"
                    ? Resources.Load<Sprite>("Dress3D/Board25D/" + item.id + "_icon")
                    : null;
                ArtPackLoader.BindItemIcon(target, item.id, starterFallback);
            }
        }
    }
}
