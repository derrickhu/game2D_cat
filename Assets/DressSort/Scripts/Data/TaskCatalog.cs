using System.Collections.Generic;

namespace DressSort
{
    /// <summary>
    /// 过关任务。前 20 关隔几关就有一份，后面隔得更开。
    /// 礼物可以是衣服、发型、材料或图纸。
    /// </summary>
    public static class TaskCatalog
    {
        public struct Reward
        {
            public int level;
            public string[] items;
            public string blueprint;
            public int[] materials;
        }

        static int[] Mats(int cloth = 0, int hair = 0, int red = 0, int yellow = 0, int blue = 0,
            int black = 0, int lace = 0, int star = 0)
        {
            return new[] { cloth, hair, red, yellow, blue, black, lace, star };
        }

        /// <summary>
        /// 身上穿着的泳池水手裙和奶茶棕头发仍是开局就有。
        /// 过关里程碑全部改为「专属图纸 + 配套材料」（全 30 档保持原有索引与关卡号，100% 兼容老存档 taskClaimed）。
        /// </summary>
        public static readonly Reward[] Track =
        {
            // === 既有 0..10 档（100% 保持原索引与关卡，绝不破坏老存档 taskClaimed！）===
            new Reward { level = 2,   blueprint = "hair_apricot",         materials = Mats(hair: 2, yellow: 1) },
            new Reward { level = 4,   materials = Mats(cloth: 4, yellow: 2) },
            new Reward { level = 6,   blueprint = "grape_school",         materials = Mats(cloth: 2, hair: 2, red: 1, blue: 1) },
            new Reward { level = 8,   materials = Mats(cloth: 4, yellow: 2, black: 1, lace: 1) },
            new Reward { level = 10,  blueprint = "black_ribbon",         materials = Mats(cloth: 3, black: 2) },
            new Reward { level = 15,  blueprint = "hair_wisteria",        materials = Mats(hair: 2, red: 1, blue: 1) },
            new Reward { level = 20,  blueprint = "pink_gingham",         materials = Mats(cloth: 4, red: 2, lace: 1) },
            new Reward { level = 35,  blueprint = "wing_angel_sakura",    materials = Mats(cloth: 6, hair: 3, red: 2, lace: 2, star: 2) },
            new Reward { level = 60,  blueprint = "wing_crystal_emerald", materials = Mats(cloth: 8, hair: 4, blue: 2, lace: 2, star: 2) },
            new Reward { level = 80,  blueprint = "wing_rose",            materials = Mats(cloth: 4, red: 2, lace: 2, star: 2) },
            new Reward { level = 120, blueprint = "wing_lolita_sky",      materials = Mats(cloth: 12, hair: 6, red: 2, yellow: 2, blue: 2, lace: 3, star: 3) },

            // === Phase 1 千关里程碑扩容 11..29 档（全 30 档覆盖 L2–L1000：11 款礼裙图纸 + 2 款发型图纸 + 15 款翅膀图纸！）===
            new Reward { level = 150,  blueprint = "lolita_ink_rose",     materials = Mats(cloth: 8, black: 3, lace: 3) },
            new Reward { level = 180,  blueprint = "wing_plush_matcha",   materials = Mats(cloth: 10, hair: 6, yellow: 3, blue: 2, lace: 3, star: 3) },
            new Reward { level = 220,  blueprint = "pinafore_rose_milk",  materials = Mats(cloth: 8, red: 2, blue: 2, lace: 2) },
            new Reward { level = 250,  blueprint = "wing_plush_honey",    materials = Mats(cloth: 6, lace: 4, star: 4) },
            new Reward { level = 300,  blueprint = "tennis_matcha_leaf",  materials = Mats(cloth: 10, hair: 5, blue: 3, yellow: 3) },
            new Reward { level = 350,  blueprint = "wing_star_rose",      materials = Mats(cloth: 12, hair: 8, red: 3, yellow: 3, blue: 3, lace: 4, star: 4) },
            new Reward { level = 400,  blueprint = "gown_peach_blossom",  materials = Mats(cloth: 10, red: 3, lace: 4, star: 2) },
            new Reward { level = 450,  blueprint = "wing_sakura_lilac",   materials = Mats(cloth: 14, hair: 8, red: 3, blue: 3, black: 3, lace: 4, star: 4) },
            new Reward { level = 500,  blueprint = "wing_star_aurora",    materials = Mats(cloth: 10, hair: 6, lace: 5, star: 5) },
            new Reward { level = 550,  blueprint = "cape_ink_gold",       materials = Mats(cloth: 12, black: 4, lace: 4) },
            new Reward { level = 600,  blueprint = "wing_ice_sapphire",   materials = Mats(cloth: 14, hair: 10, red: 4, yellow: 4, blue: 4, lace: 5, star: 5) },
            new Reward { level = 650,  blueprint = "silk_coral_peach",    materials = Mats(cloth: 12, red: 4, lace: 4) },
            new Reward { level = 700,  blueprint = "wing_butterfly_jade", materials = Mats(cloth: 16, hair: 10, yellow: 4, blue: 4, black: 4, lace: 5, star: 5) },
            new Reward { level = 750,  blueprint = "wing_butterfly_amber", materials = Mats(cloth: 12, hair: 8, lace: 6, star: 6) },
            new Reward { level = 800,  blueprint = "gown_midnight_gold",  materials = Mats(cloth: 14, blue: 4, black: 4, lace: 5) },
            new Reward { level = 850,  blueprint = "wing_cloud_lavender", materials = Mats(cloth: 18, hair: 12, red: 4, yellow: 4, blue: 4, black: 4, lace: 6, star: 6) },
            new Reward { level = 900,  blueprint = "silk_ink_gold",       materials = Mats(cloth: 16, black: 5, lace: 6, star: 4) },
            new Reward { level = 950,  blueprint = "wing_silk_azure",     materials = Mats(cloth: 20, hair: 14, red: 5, yellow: 5, blue: 5, black: 5, lace: 8, star: 8) },
            new Reward { level = 1000, blueprint = "wing_silk_crimson",   materials = Mats(cloth: 24, hair: 16, red: 6, yellow: 6, blue: 6, black: 6, lace: 10, star: 10) },
        };

        public static int Count => Track.Length;

        public static bool ContainsItem(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            for (int i = 0; i < Track.Length; i++)
            {
                if (Track[i].blueprint == id) return true;
                string[] items = Track[i].items;
                if (items == null) continue;
                for (int n = 0; n < items.Length; n++)
                {
                    if (items[n] == id) return true;
                }
            }
            return false;
        }

        static readonly string[] ShortMatNames = { "布匹", "发丝", "莓红", "柠黄", "湖蓝", "墨黑", "蕾丝", "星砂" };

        public static string Describe(Reward reward, GameDatabase db)
        {
            var parts = new List<string>();
            if (reward.items != null)
            {
                for (int i = 0; i < reward.items.Length; i++)
                    parts.Add(NameOf(db, reward.items[i]));
            }
            if (!string.IsNullOrEmpty(reward.blueprint))
                parts.Add(NameOf(db, reward.blueprint) + "图纸");
            string mats = DescribeShortMats(reward.materials, parts.Count > 0 ? 2 : 4);
            if (!string.IsNullOrEmpty(mats))
                parts.Add(mats);
            return string.Join(" · ", parts);
        }

        static string DescribeShortMats(int[] mats, int maxShow)
        {
            if (mats == null) return "";
            var shown = new List<string>(maxShow);
            int totalKinds = 0;
            for (int m = 0; m < CraftCatalog.MatCount && m < mats.Length; m++)
            {
                if (mats[m] <= 0) continue;
                totalKinds++;
                if (shown.Count < maxShow)
                    shown.Add(ShortMatNames[m] + "×" + mats[m]);
            }
            if (totalKinds == 0) return "";
            string joined = string.Join(" ", shown);
            return totalKinds > maxShow ? joined + " 等" + totalKinds + "种" : joined;
        }

        public static void Icons(Reward reward, GameDatabase db, List<SpriteSlot> into)
        {
            into.Clear();
            if (reward.items != null)
            {
                for (int i = 0; i < reward.items.Length; i++)
                {
                    ItemDef def = db != null ? db.Find(reward.items[i]) : null;
                    into.Add(new SpriteSlot { item = def, sprite = def != null ? def.ResolveIcon() : null });
                }
            }
            if (!string.IsNullOrEmpty(reward.blueprint))
            {
                ItemDef bp = db != null ? db.Find(reward.blueprint) : null;
                into.Add(new SpriteSlot { item = bp, isBlueprint = true, sprite = bp != null ? bp.ResolveIcon() : null });
            }
            int[] mats = reward.materials;
            if (mats != null)
            {
                for (int m = 0; m < mats.Length && m < CraftCatalog.MatCount; m++)
                {
                    if (mats[m] <= 0) continue;
                    into.Add(new SpriteSlot { sprite = CraftView.MatIcon(db, m), count = mats[m] });
                    if (into.Count >= 3) break;
                }
            }
        }

        static string NameOf(GameDatabase db, string id)
        {
            ItemDef item = db != null ? db.Find(id) : null;
            return item != null && !string.IsNullOrEmpty(item.displayName) ? item.displayName : id;
        }

        public struct SpriteSlot
        {
            public ItemDef item;
            public bool isBlueprint;
            public UnityEngine.Sprite sprite;
            public int count;
        }
    }
}
