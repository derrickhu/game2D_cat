using System;
using System.Collections.Generic;
using UnityEngine;

namespace DressSort
{
    /// <summary>
    /// 全部关卡。前 30 关手排，教会规则、逐个引入机制；之后按关卡号推出参数。
    /// 每关的种子固定，同一关永远是同一盘，不存关卡资产。
    /// </summary>
    public static class LevelCatalog
    {
        public const int Count = 1000;

        struct Plan
        {
            public int columns;
            public int height;
            public int scramble;
            public int limit;
            public int parcels;
            public int alarms;
            public int[] covers;
            public int[] locks;
            public int[] targets;
        }

        static Plan P(int columns, int height, int scramble, int limit,
            int parcels = 0, int[] covers = null, int[] locks = null, int[] targets = null, int alarms = 0)
        {
            return new Plan
            {
                columns = columns,
                height = height,
                scramble = scramble,
                limit = limit,
                parcels = parcels,
                covers = covers,
                locks = locks,
                targets = targets,
                alarms = alarms,
            };
        }

        // 第 6 关包裹，第 11 关防尘罩，第 14 关专属列，第 19 关锁和钥匙，第 23 关限时闹钟。
        // 前 9 关循序渐进保护新手，第 10 关起穿插难关（10、16、21、25、30）。
        static readonly Plan[] Authored =
        {
            P(3, 3, 4, 20),
            P(4, 4, 8, 28),
            P(4, 5, 14, 36),
            P(5, 5, 18, 42),
            P(5, 5, 20, 40),
            P(5, 5, 20, 44, parcels: 4),
            P(5, 6, 26, 54, parcels: 6),
            P(5, 6, 26, 48),
            P(6, 6, 30, 62, parcels: 6),
            P(6, 6, 34, 46, parcels: 8),
            P(5, 5, 24, 52, covers: new[] { 0, 0, 1, 0, 0 }),
            P(5, 5, 28, 56, covers: new[] { 2, 0, 1, 0, 0 }),
            P(7, 6, 38, 48),
            P(5, 6, 24, 64, targets: new[] { 1, 0, 0, 0, 1 }),
            P(6, 6, 32, 64, parcels: 6, targets: new[] { 0, 1, 0, 0, 1, 0 }),
            P(7, 7, 42, 52),
            P(6, 6, 34, 66, covers: new[] { 0, 1, 0, 0, 2, 0 }),
            P(7, 7, 40, 50, parcels: 8, targets: new[] { 1, 0, 0, 1, 0, 0, 1 }),
            P(5, 6, 26, 58, locks: new[] { 0, 0, 1, 0, 0 }),
            P(6, 6, 32, 66, parcels: 6, locks: new[] { 0, 1, 0, 0, 0, 0 }),
            P(8, 7, 46, 58),
            P(6, 7, 38, 74, locks: new[] { 0, 0, 1, 0, 1, 0 }),
            P(5, 6, 28, 60, alarms: 1),
            P(6, 6, 32, 66, parcels: 4, alarms: 1),
            P(7, 7, 42, 52, covers: new[] { 0, 0, 0, 1, 0, 0, 0 }, targets: new[] { 0, 1, 0, 0, 0, 1, 0 }),
            P(6, 7, 38, 74, alarms: 2),
            P(7, 7, 44, 82, locks: new[] { 0, 0, 0, 1, 0, 0, 0 }, alarms: 1),
            P(8, 8, 52, 64, parcels: 12),
            P(7, 8, 50, 90, parcels: 8, locks: new[] { 0, 0, 1, 0, 0, 0, 0 }, targets: new[] { 1, 0, 0, 0, 0, 0, 1 }),
            P(8, 8, 56, 74, parcels: 8, covers: new[] { 0, 0, 1, 0, 0, 2, 0, 0 }, alarms: 1),
        };

        /// <summary>棋盘展示款独立于衣柜解锁。首关取前三款，后续按实图主色和廓形选款。</summary>
        static readonly string[] DressOrder =
        {
            "cherry_red", "teal_sailor", "honey_bow", "grape_school",
            "black_ribbon", "sky_dot", "strawberry", "matcha_pinafore",
        };

        public static void CopyBoardDressIds(List<string> dst)
        {
            for (int i = 0; i < DressOrder.Length; i++)
                dst.Add(DressOrder[i]);
        }

        static readonly Dictionary<int, LevelDef> cache = new Dictionary<int, LevelDef>();
        static GameDatabase cachedFor;

        public static LevelDef Get(GameDatabase db, int index)
        {
            if (db == null || index < 1 || index > Count) return null;
            if (cachedFor != db)
            {
                cache.Clear();
                cachedFor = db;
            }
            if (cache.TryGetValue(index, out LevelDef level) && level != null)
                return level;

            Plan plan = PlanFor(index);
            level = ScriptableObject.CreateInstance<LevelDef>();
            level.hideFlags = HideFlags.DontSave;
            level.name = "Level" + index;
            level.index = index;
            level.columns = plan.columns;
            level.columnHeight = plan.height;
            level.scrambleMoves = plan.scramble;
            level.moveLimit = plan.limit;
            level.seed = index * 7349 + 101;
            level.parcels = plan.parcels;
            level.alarms = plan.alarms;
            level.dustCovers = plan.covers != null ? new List<int>(plan.covers) : new List<int>();
            level.locks = plan.locks != null ? new List<int>(plan.locks) : new List<int>();
            level.targets = plan.targets != null ? new List<int>(plan.targets) : new List<int>();
            level.palette = BuildPalette(db, index, plan.columns);
            level.mystery = db.mysteryItem;
            CraftCatalog.LevelReward reward = CraftCatalog.RewardFor(index);
            ItemDef item = reward.itemId != null ? db.Find(reward.itemId) : null;
            level.reward = reward.kind == CraftCatalog.Kind.Gift ? item : null;
            level.blueprint = reward.kind != CraftCatalog.Kind.Gift ? item : null;
            cache[index] = level;
            return level;
        }

        /// <summary>
        /// 前十关用基础八色，之后从完整棋盘款中按章节、色差与廓形选款。
        /// 不读存档。同一关重开、换装或换账号时，牌面保持一致。
        /// </summary>
        static List<ItemDef> BuildPalette(GameDatabase db, int index, int columns)
        {
            var result = new List<ItemDef>(columns);
            if (index <= 2)
            {
                for (int i = 0; i < columns; i++)
                    result.Add(db.Find(DressOrder[i]));
                return result;
            }

            var pool = new List<ItemDef>();
            var seen = new HashSet<string>();
            for (int i = 0; i < DressOrder.Length; i++)
            {
                ItemDef baseDress = db.Find(DressOrder[i]);
                if (baseDress != null && seen.Add(baseDress.id))
                    pool.Add(baseDress);
            }
            int extraCount = index > 10 ? db.items.Count : 0;
            for (int i = 0; i < extraCount; i++)
            {
                ItemDef candidate = db.items[i];
                if (candidate == null || candidate.slot != ItemSlot.Dress || !candidate.boardEligible) continue;
                if (candidate.id == "mystery") continue;
                if (seen.Add(candidate.id))
                    pool.Add(candidate);
            }

            var rng = new System.Random(index * 131071 + pool.Count * 37);
            ChapterCatalog.ChapterDef chapter = ChapterCatalog.ForLevel(index);

            // 预计算候选池的 CIELAB 坐标与廓形家族键（零 GC 内循环）
            var labs = new Vector3[pool.Count];
            var sils = new string[pool.Count];
            for (int i = 0; i < pool.Count; i++)
            {
                labs[i] = RgbToLab(BoardFabric.ColorOf(pool[i]));
                sils[i] = WardrobeStyleCatalog.SilhouetteKeyOf(pool[i]);
            }

            // 优先让当前章节招牌廓形或进阶裙子登场第一件
            int seedIdx = -1;
            if (chapter != null && chapter.signatureSilhouettes != null)
            {
                int scanOff = rng.Next(pool.Count);
                for (int i = 0; i < pool.Count; i++)
                {
                    int idx = (scanOff + i) % pool.Count;
                    if (idx < DressOrder.Length) continue;
                    if (MatchesAnySilhouette(sils[idx], chapter.signatureSilhouettes))
                    {
                        seedIdx = idx;
                        break;
                    }
                }
            }
            if (seedIdx < 0)
                seedIdx = pool.Count > DressOrder.Length
                    ? DressOrder.Length + index % (pool.Count - DressOrder.Length)
                    : (index * 3) % pool.Count;

            var pickedIndices = new List<int>(columns) { seedIdx };
            result.Add(pool[seedIdx]);

            while (result.Count < columns)
            {
                int bestIdx = -1;
                float bestScore = -1f;
                int offset = rng.Next(pool.Count);
                for (int i = 0; i < pool.Count; i++)
                {
                    int idx = (offset + i) % pool.Count;
                    if (pickedIndices.Contains(idx)) continue;

                    float minDeltaE = float.MaxValue;
                    bool sharesSilhouette = false;
                    for (int j = 0; j < pickedIndices.Count; j++)
                    {
                        int pj = pickedIndices[j];
                        float de = Vector3.Distance(labs[idx], labs[pj]);
                        if (de < minDeltaE) minDeltaE = de;
                        if (sils[idx] == sils[pj]) sharesSilhouette = true;
                    }

                    // 廓形差异加分 (+18 ΔE) + 章节签名廓形轻微亲和 (+4 ΔE)
                    float score = minDeltaE + (sharesSilhouette ? 0f : 18f);
                    if (chapter != null && MatchesAnySilhouette(sils[idx], chapter.signatureSilhouettes))
                        score += 4f;

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestIdx = idx;
                    }
                }
                if (bestIdx < 0) break;
                pickedIndices.Add(bestIdx);
                result.Add(pool[bestIdx]);
            }
            return result;
        }

        static bool MatchesAnySilhouette(string sil, string[] targets)
        {
            if (string.IsNullOrEmpty(sil) || targets == null) return false;
            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i] == sil) return true;
            }
            return false;
        }

        /// <summary>将 sRGB 转为 D65 CIELAB (L*, a*, b*)，确保关卡挑盘与人眼色觉区分度严格一致。</summary>
        public static Vector3 RgbToLab(Color c)
        {
            float r = SrgbToLinear(c.r);
            float g = SrgbToLinear(c.g);
            float b = SrgbToLinear(c.b);

            float x = (r * 0.4124564f + g * 0.3575761f + b * 0.1804375f) / 0.95047f;
            float y = (r * 0.2126729f + g * 0.7151522f + b * 0.0721750f) / 1.00000f;
            float z = (r * 0.0193339f + g * 0.1191920f + b * 0.9503041f) / 1.08883f;

            float fx = LabF(x);
            float fy = LabF(y);
            float fz = LabF(z);
            return new Vector3(116f * fy - 16f, 500f * (fx - fy), 200f * (fy - fz));
        }

        static float SrgbToLinear(float v)
        {
            return v <= 0.04045f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
        }

        static float LabF(float t)
        {
            return t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : (7.787f * t + 16f / 116f);
        }

        /// <summary>首次出现的机制。数值用于已读存档。</summary>
        public enum Lesson { None = 0, Parcel = 1, Cover = 2, Target = 3, Lock = 4, Alarm = 5 }

        public static Lesson FirstLesson(int index)
        {
            if (index == FirstWith(p => p.parcels > 0)) return Lesson.Parcel;
            if (index == FirstWith(p => Any(p.covers))) return Lesson.Cover;
            if (index == FirstWith(p => Any(p.targets))) return Lesson.Target;
            if (index == FirstWith(p => Any(p.locks))) return Lesson.Lock;
            if (index == FirstWith(p => p.alarms > 0)) return Lesson.Alarm;
            return Lesson.None;
        }

        public static string IntroFor(LevelDef def)
        {
            if (def == null) return "";
            if (IsHard(def))
                return "难关来了，善用临时挂钩和道具";
            return "";
        }

        public static bool IsHard(LevelDef def) => def != null && IsChallenge(def.index);

        // Each peak has exactly one fixed bonus. Mechanic introductions are kept clear.
        public static CraftMat? ChallengeBonus(int index)
        {
            if (index < 1 || index > Count) return null;
            if (index <= 30)
            {
                switch (index)
                {
                    case 10: return CraftMat.DyeRed;
                    case 16: return CraftMat.DyeBlack;
                    case 21: return CraftMat.Stardust;
                    case 25: return CraftMat.Cloth;
                    case 30: return CraftMat.Stardust;
                    default: return null;
                }
            }
            switch (index % 100)
            {
                case 5: case 25: case 45: case 50: case 80: return CraftMat.Cloth;
                case 10: case 40: case 70: case 85: return CraftMat.Hair;
                case 20: case 60: case 90: return CraftMat.Lace;
                case 30: case 65: return CraftMat.Stardust;
                case 0: return CraftMat.DyeYellow;
                default: return null;
            }
        }

        public static bool IsChallenge(int index) => ChallengeBonus(index).HasValue;

        // Leave room above a verified no-tool solution. A first +5 video covers a small detour.
        static int ChallengeSpare(int index) => index <= 30 ? 7 : index <= 200 ? 6 : 5;

        static int FirstWith(Predicate<Plan> match)
        {
            for (int i = 0; i < Authored.Length; i++)
            {
                if (match(Authored[i])) return i + 1;
            }
            return -1;
        }

        static bool Any(int[] flags)
        {
            if (flags == null) return false;
            for (int i = 0; i < flags.Length; i++)
            {
                if (flags[i] > 0) return true;
            }
            return false;
        }

        static Plan PlanFor(int index)
        {
            if (index > Authored.Length) return Procedural(index);
            Plan plan = Authored[index - 1];
            plan.limit = IsChallenge(index)
                ? plan.scramble + ChallengeSpare(index)
                : Math.Max(plan.limit, plan.scramble + 16);
            return plan;
        }

        /// <summary>
        /// 后续每 100 关提高一档。难关后的第一关放松，整十关后再多留一关。
        /// </summary>
        static Plan Procedural(int index)
        {
            var rng = new System.Random(index * 92821 + 17);
            int tier = Math.Min(9, (index - Authored.Length - 1) / 100);
            bool hard = IsChallenge(index);
            bool relax = IsChallenge(index - 1) || index % 10 == 2;

            float d = 0.4f + tier * 0.058f;
            if (hard) d += 0.2f;
            else if (relax) d -= 0.15f;
            d += (float)(rng.NextDouble() - 0.5) * 0.12f;
            d = Mathf.Clamp(d, 0.1f, 1f);

            int columns = Mathf.Clamp(5 + Mathf.RoundToInt(d * 3f + (float)(rng.NextDouble() - 0.5)), 5, 8);
            int height = Mathf.Clamp(5 + Mathf.RoundToInt(d * 3f + (float)(rng.NextDouble() - 0.5)), 5, 8);
            int cells = columns * height;
            int scramble = Mathf.RoundToInt(cells * (0.8f + 0.4f * d));
            int spare = hard ? ChallengeSpare(index)
                : Mathf.RoundToInt(scramble * (relax ? 0.9f : 0.66f - 0.24f * d)) + 6;
            int limit = scramble + spare;

            int want = hard ? 2 : relax ? 0 : 1;
            if (rng.NextDouble() < 0.15 + tier * 0.06) want++;
            if (relax && rng.NextDouble() < 0.5) want++;
            want = Mathf.Clamp(want, 0, 3);

            var kinds = new List<int> { 0, 1, 2, 3, 4 };
            for (int i = kinds.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (kinds[i], kinds[j]) = (kinds[j], kinds[i]);
            }

            var plan = P(columns, height, scramble, limit);
            var taken = new bool[columns];
            for (int k = 0; k < want; k++)
            {
                switch (kinds[k])
                {
                    case 0:
                        plan.parcels = Mathf.RoundToInt(cells * (0.1f + 0.2f * d));
                        break;
                    case 1:
                    {
                        int count = 1 + (d > 0.55f ? 1 : 0) + (columns >= 8 && d > 0.8f ? 1 : 0);
                        plan.covers = new int[columns];
                        var needs = new List<int>();
                        for (int n = 1; n <= count; n++) needs.Add(n);
                        foreach (int need in needs)
                        {
                            int c = PickFree(rng, taken);
                            if (c < 0) break;
                            plan.covers[c] = need;
                        }
                        break;
                    }
                    case 2:
                    {
                        int count = 1 + Mathf.FloorToInt(d * 2.5f);
                        plan.targets = new int[columns];
                        for (int n = 0; n < count; n++)
                            plan.targets[rng.Next(columns)] = 1;
                        break;
                    }
                    case 3:
                    {
                        int count = 1 + (d > 0.6f && columns >= 6 ? 1 : 0);
                        plan.locks = new int[columns];
                        for (int n = 0; n < count; n++)
                        {
                            int c = PickFree(rng, taken);
                            if (c < 0) break;
                            plan.locks[c] = 1;
                        }
                        break;
                    }
                    default:
                        plan.alarms = 1 + (d > 0.55f ? 1 : 0) + (d > 0.85f ? 1 : 0);
                        break;
                }
            }
            // 气泡和锁、防尘罩都挂在衣架上，同一列只留一个。
            if (plan.targets != null)
            {
                for (int c = 0; c < columns; c++)
                {
                    if (taken[c]) plan.targets[c] = 0;
                }
            }
            return plan;
        }

        /// <summary>挑一列给防尘罩或锁，至少留三列空着，开局才有地方走。</summary>
        static int PickFree(System.Random rng, bool[] taken)
        {
            int free = 0;
            for (int i = 0; i < taken.Length; i++)
            {
                if (!taken[i]) free++;
            }
            if (free <= 3) return -1;
            int skip = rng.Next(free);
            for (int i = 0; i < taken.Length; i++)
            {
                if (taken[i]) continue;
                if (skip-- > 0) continue;
                taken[i] = true;
                return i;
            }
            return -1;
        }
    }
}
