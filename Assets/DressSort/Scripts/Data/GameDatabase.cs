using System.Collections.Generic;
using UnityEngine;

namespace DressSort
{
    /// <summary>
    /// 全部内容的索引。所有资源引用集中在这一个资产上，
    /// 以后换成 Addressables 只要改这里的取图方式。
    /// </summary>
    [CreateAssetMenu(menuName = "一裙又一裙/数据库", fileName = "GameDatabase")]
    public class GameDatabase : ScriptableObject
    {
        public List<ItemDef> items = new List<ItemDef>();

        [Tooltip("棋盘上的问号，过关时手里剩下的那件，不进衣柜")]
        public ItemDef mysteryItem;
        public ItemDef defaultDress;
        public ItemDef defaultHair;

        [Header("界面切图")]
        public Sprite uiBtnTeal;
        public Sprite uiBtnPink;
        public Sprite uiBtnWhite;
        public Sprite uiCard;
        public Sprite uiCardOn;

        [Header("UI 图标")]
        public Sprite iconLock;
        public Sprite iconCheck;
        public Sprite iconHanger;

        [Header("首页按钮")]
        public Sprite btnHomeStart;
        public Sprite btnHomeDress;
        public Sprite iconHomeCircle;
        public Sprite iconHomeRank;
        public Sprite iconHomeCheckin;
        public Sprite iconHomeWorkshop;
        public Sprite iconHomeQuest;
        public Sprite iconHomeEvent;
        public Sprite iconHomeEnergy;

        [Header("对局")]
        public Sprite btnGameUndo;
        public Sprite btnGameShuffle;
        public Sprite btnGameSteps;
        public Sprite btnGameGear;
        public Sprite btnGameSwap;
        public Sprite gameBadge;
        public Sprite gameRod;
        public Sprite gamePauseBoard;
        public Sprite gameParcel;
        public Sprite gameDustCover;
        public Sprite gameCoverTag;
        public Sprite gameLock;
        public Sprite gameKey;
        public Sprite gameAlarm;
        public Sprite gameBubble;

        [Header("通用弹窗框")]
        public Sprite socialBoardStar;
        public Sprite socialRibbonPink;
        public Sprite socialRibbonRose;
        public Sprite socialClose;
        public Sprite socialRowMine;
        public Sprite packLock;
        public Sprite packAd;
        public Sprite packCheck;
        public List<Sprite> boardHangers = new List<Sprite>();
        public List<Sprite> boardRods = new List<Sprite>();
        [Tooltip("工坊材料图标，顺序同 CraftMat")]
        public List<Sprite> craftMats = new List<Sprite>();
        public Sprite craftCard;
        public Sprite craftBg;
        public Sprite craftBtnMint;
        [Tooltip("看广告按钮。薄荷绿胶囊，和金色主按钮分开")]
        public Sprite adBtn;
        [Header("过关领奖页")]
        public Sprite rewardGiftClosed;
        public Sprite rewardGiftBase;
        public Sprite rewardGiftLid;
        public Sprite rewardRays;
        public Sprite rewardBtn;
        public Sprite rewardRibbon;
        public Sprite rewardPlate;
        public Sprite rewardPopper;
        [Tooltip("彩纸碎片，随机挑着撒")]
        public List<Sprite> rewardConfetti = new List<Sprite>();
        public Sprite rewardSparkle;
        public Sprite boardLaneSolved;
        public Sprite boardCheckSolved;
        public Sprite boardPuff;
        public Sprite boardBurst;
        public int boardBgBand = 20;

        /// <summary>棋盘主题按这个顺序每 boardBgBand 关换一次，走完一轮从头再来。</summary>
        public static readonly string[] BoardThemes = { "shop", "seaside", "garden", "night", "autumn", "winter" };

        [Header("装扮")]
        public Sprite dressupSave;
        public Sprite dressupBtnCream;
        public Sprite dressupBtnPeach;
        public Sprite dressupCard;
        public Sprite dressupCardOn;

        public Sprite BoardHangerFor(int levelIndex)
        {
            Sprite hanger = PickBoardTheme(boardHangers, levelIndex, null);
            return hanger != null ? hanger : iconHanger;
        }

        public Sprite BoardRodFor(int levelIndex) => PickBoardTheme(boardRods, levelIndex, gameRod);

        public ChapterCatalog.ChapterDef ChapterFor(int levelIndex) => ChapterCatalog.ForLevel(levelIndex);

        public Color BoardTintFor(int levelIndex) => ChapterCatalog.AtmosphereTintForLevel(levelIndex);

        Sprite PickBoardTheme(List<Sprite> list, int levelIndex, Sprite fallback)
        {
            if (list == null || list.Count == 0)
                return fallback;
            int idx = levelIndex <= ChapterCatalog.LevelsPerChapter
                ? (Mathf.Max(1, levelIndex) - 1) / Mathf.Max(1, boardBgBand)
                : ChapterCatalog.ForLevel(levelIndex).boardThemeIndex;
            Sprite picked = list[idx % list.Count];
            return picked != null ? picked : fallback;
        }

        static readonly Dictionary<string, string> IdAliases = new Dictionary<string, string>
        {
            { "rose_puff", "teal_sailor" },
            { "lemon_overall", "black_ribbon" },
            { "aqua_sailor", "pink_gingham" },
            { "lime_cami", "lemon_print" },
            { "cream_offshoulder", "orange_slice" },
            { "coral_square", "ivory_lace" },
            { "lilac_dot", "strawberry" },
            { "mint_high", "grape_school" },
        };

        Dictionary<string, ItemDef> lookup;

        public static string CanonicalId(string id)
        {
            if (string.IsNullOrEmpty(id)) return id;
            return IdAliases.TryGetValue(id, out string mapped) ? mapped : id;
        }

        public ItemDef Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (lookup == null)
            {
                lookup = new Dictionary<string, ItemDef>();
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i] != null && !string.IsNullOrEmpty(items[i].id))
                        lookup[items[i].id] = items[i];
                }
            }
            if (lookup.TryGetValue(id, out ItemDef def))
                return def;
            int spool = StudioCatalog.Index(id);
            if (spool >= 0) return StudioCatalog.Find(spool);
            return lookup.TryGetValue(CanonicalId(id), out def) ? def : null;
        }

        public List<ItemDef> ItemsInSlot(ItemSlot slot)
        {
            var list = new List<ItemDef>();
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null && items[i].slot == slot)
                    list.Add(items[i]);
            }
            return list;
        }
    }
}
