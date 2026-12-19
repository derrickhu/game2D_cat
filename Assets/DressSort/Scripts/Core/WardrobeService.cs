using System.Collections.Generic;
using UnityEngine;
using Gp.PublishSdk;

namespace DressSort
{
    public enum FirstOutfitStep { None, Sort, Make, Wear, Save }

    /// <summary>
    /// 存档：已解锁的物品、当前装扮、关卡进度和材料。
    /// 本地仍写 PlayerPrefs；播放中每次 Save 会标脏，由 CloudSync 整份上行。
    /// </summary>
    public partial class WardrobeService
    {
        internal const string Key = CloudConfig.Local + ".save.v2";
        internal const string Backup = Key + "_bak";

        [System.Serializable]
        class SaveData
        {
            public bool received3DWelcome;
            public List<string> newHair = new List<string>();
            public List<string> unlocked = new List<string>();
            public string equippedDress;
            public string equippedWings;
            public string equippedHair;
            public int levelsCleared;
            public int stars;
            public int buttonBalance;
            public StudioSave studio;
            public string equippedShoes;
            public int ribbonPages;
            public bool ribbonWorn;
            public int energy;
            public long energyUtc;
            public int checkRun;
            public int checkDay;
            /// <summary>第一次七日签到领到甜美侧尾樱粉图纸的日期。0 表示还没领过。</summary>
            public int checkPrizeDay;
            /// <summary>今天的签到材料已经看广告翻过倍。0 表示还没翻。</summary>
            public int checkDoubleDay;
            public int clubDay;
            public int clubOfferDay;
            public int clubMat0;
            public int clubMat1;
            public int clubCount0;
            public int clubCount1;
            public bool clubRefreshed;
            public int packDay;
            public int shareDay;
            public int packPlays;
            public int packStageMask;
            public string packCheckpoint;
            public int[] packCredits;
            public List<string> blueprints = new List<string>();
            public bool seriesApplied;
            public int[] materials = new int[CraftCatalog.MatCount];
            public int dailyTaskDay, dailyTaskMask, dailyGiftMask;
            public int sidebarClaimDay;
            public bool desktopClaimed;
            public bool gmWorkshop;
            public bool tutorialEntered;
            public bool firstOutfitActive;
            public int lessonsSeen;
            public int equippedBg = 4;
            public bool bgSet;
        }

        readonly GameDatabase database;
        SaveData data;

        public WardrobeService(GameDatabase database)
        {
            this.database = database;
            Load();
        }

        public const int MaxEnergy = 5;
        public const int StarterEnergy = 10;
        public const int EnergyPerLevel = 1;
        /// <summary>看一条体力广告加的点数。可以超过自然恢复上限。</summary>
        public const int EnergyAdReward = 5;
        const long RecoverTicks = 5L * 60L * 10000000L;

        public int LevelsCleared => data.levelsCleared;
        public int Stars => data.stars;
        public int Energy => data.energy;

        // Two designs award one clip. The bonus puzzle has no inventory or energy effects.
        public int RibbonPages => Mathf.Clamp(data.ribbonPages, 0, 2);
        public bool OwnsRibbon => RibbonPages == 2;
        public bool RibbonWorn => OwnsRibbon && data.ribbonWorn;

        internal void CompleteRibbon(int page)
        {
            if (page != RibbonPages || OwnsRibbon) return;
            data.ribbonPages = page + 1;
            Save();
        }

        public void WearRibbon(bool wear)
        {
            if (!OwnsRibbon || data.ribbonWorn == wear) return;
            data.ribbonWorn = wear;
            Save();
        }
        public int UnlockedCount => data.unlocked.Count + (OwnsRibbon ? 1 : 0);
        public int TotalCount => database.items.Count + StudioCatalog.Count + 1;

        public bool IsUnlocked(ItemDef item)
        {
            if (item == null) return false;
            return item.unlockedFromStart || data.unlocked.Contains(item.id);
        }

        public ItemDef EquippedDress => database.Find(data.equippedDress) ?? database.defaultDress;
        public ItemDef EquippedWings => database.Find(data.equippedWings);
        public ItemDef EquippedHair => database.Find(data.equippedHair) ?? database.defaultHair;

        public ItemDef Equipped(ItemSlot slot)
        {
            if (slot == ItemSlot.Headwear) return null;
            if (slot == ItemSlot.Shoes) return EquippedShoes;
            if (slot == ItemSlot.Dress) return EquippedDress;
            if (slot == ItemSlot.Hair) return EquippedHair;
            return EquippedWings;
        }

        public bool HasNewHair => data.newHair.Count > 0;
        public bool IsNewHair(ItemDef item) => item != null && data.newHair.Contains(item.id);

        // 根据实际拥有的同款判断。图纸、预告和本次拿到的单品都不算已有发型。
        public bool IsNewHairColor(ItemDef item)
        {
            if (item == null || item.slot != ItemSlot.Hair ||
                !WardrobeStyleCatalog.TryGetHairDye(item.id, out var dye)) return false;
            foreach (var id in WardrobeStyleCatalog.HairGroups[dye.groupIndex].variantIds)
                if (id != item.id && IsUnlocked(database.Find(id))) return true;
            return false;
        }

        public string HairRewardKind(ItemDef item) => IsNewHairColor(item) ? "新发色" : "新发型";

        public List<ItemDef> OwnedHairNewestFirst()
        {
            var items = new List<ItemDef>();
            for (int i = data.unlocked.Count - 1; i >= 0; i--)
            {
                var item = database.Find(data.unlocked[i]);
                if (item != null && item.slot == ItemSlot.Hair && !items.Contains(item)) items.Add(item);
            }
            return items;
        }

        void Collect(ItemDef item)
        {
            data.unlocked.Add(item.id);
            if (item.slot == ItemSlot.Hair) data.newHair.Add(item.id);
        }

        public bool Unlock(ItemDef item)
        {
            if (item == null || IsUnlocked(item)) return false;
            Collect(item);
            Save();
            return true;
        }

        // GM 发成品，包含独立于主线数据库的扭蛋款、迎新鞋和集齐赠礼。
        public int GrantAllOutfits()
        {
            if (!GmAccess.Grants) return 0;
            var all = new List<ItemDef>(TotalCount);
            all.AddRange(database.items);
            for (int i = 0; i < StudioCatalog.Count; i++)
                all.Add(StudioCatalog.Find(i));
            int ribbon = OwnsRibbon ? 0 : 1;
            data.ribbonPages = 2;
            int added = GrantUnlocked(all);
            if (added == 0 && ribbon != 0) Save();
            return added + ribbon;
        }

        /// <summary>GM 一次解锁多件装饰。已经有的跳过，只存一次档。</summary>
        public int GrantUnlocked(List<ItemDef> items)
        {
            if (!GmAccess.Grants || items == null) return 0;
            int added = 0;
            for (int i = 0; i < items.Count; i++)
            {
                ItemDef item = items[i];
                if (item == null || string.IsNullOrEmpty(item.id) || IsUnlocked(item)) continue;
                data.unlocked.Add(item.id);
                added++;
            }
            if (added > 0) Save();
            return added;
        }

        public void Equip(ItemDef item)
        {
            if (item == null || item.slot == ItemSlot.Headwear || !IsUnlocked(item)) return;
            if (item.slot == ItemSlot.Dress)
                data.equippedDress = item.id;
            else if (item.slot == ItemSlot.Hair)
            {
                data.equippedHair = item.id;
                data.newHair.Remove(item.id);
            }
            else if (item.slot == ItemSlot.Shoes)
                data.equippedShoes = item.id;
            else
                data.equippedWings = item.id;
            Save();
        }

        /// <summary>翅膀允许脱下，裙子必须一直穿着一件。</summary>
        public void Unequip(ItemSlot slot)
        {
            if (slot == ItemSlot.Headwear) { WearRibbon(false); return; }
            if (slot == ItemSlot.Shoes) { data.equippedShoes = null; Save(); return; }
            if (slot == ItemSlot.Wings)
            {
                data.equippedWings = null;
                Save();
            }
        }

        public int[] ReportCleared(int levelIndex) => ReportCleared(levelIndex, out _);

        // 通关时每列恰好点亮一颗。按固定关卡列数入账，与进度和材料一起保存。
        // 不按飞行动画次数累计，撤回、重新凑列或跳过演出都不改变所得。
        public int[] ReportCleared(int levelIndex, out int earnedButtons)
        {
            earnedButtons = 0;
            if (levelIndex < 1 || levelIndex <= data.levelsCleared || levelIndex > LevelCatalog.Count)
                return new int[CraftCatalog.MatCount];
            int[] credit = Storable(CraftCatalog.MaterialsFor(levelIndex));
            earnedButtons = CreditButtons(LevelCatalog.Get(database, levelIndex).columns);
            data.levelsCleared = levelIndex;
            MarkGoal(TaskCatalog.Goal.Clear);
            ReceiveAll(credit);
            Save();
            return credit;
        }

        public int RecoverEnergy()
        {
            long now = System.DateTime.UtcNow.Ticks;
            if (data.energyUtc <= 0)
            {
                data.energy = StarterEnergy;
                data.energyUtc = now;
                Save();
                return data.energy;
            }

            if (data.energy >= MaxEnergy)
            {
                data.energyUtc = now;
                return data.energy;
            }

            long gained = (now - data.energyUtc) / RecoverTicks;
            if (gained > 0)
            {
                data.energy = Mathf.Min(MaxEnergy, data.energy + (int)gained);
                data.energyUtc += gained * RecoverTicks;
                if (data.energy >= MaxEnergy)
                    data.energyUtc = now;
                Save();
            }
            return data.energy;
        }

        public bool HasSeen(LevelCatalog.Lesson lesson) => (data.lessonsSeen & (1 << (int)lesson)) != 0;

        public void RememberLesson(LevelCatalog.Lesson lesson)
        {
            if (lesson == LevelCatalog.Lesson.None || HasSeen(lesson)) return;
            data.lessonsSeen |= 1 << (int)lesson;
            Save();
        }

        public bool HasEnteredTutorial => data.tutorialEntered || data.levelsCleared > 0;

        // 只有新档主动开始引导。旧档没有这个标记，不能从通关数反推为新手。
        // 进度以真实发奖、扣料、穿戴结果为准，重启不重放结算或自动制作。
        public ItemDef FirstDress => database.Find(CraftCatalog.RewardFor(1).itemId);

        public FirstOutfitStep FirstOutfit
        {
            get
            {
                if (!data.firstOutfitActive || data.levelsCleared > 1) return FirstOutfitStep.None;
                if (data.levelsCleared == 0) return FirstOutfitStep.Sort;
                var dress = FirstDress;
                if (dress == null || dress.slot != ItemSlot.Dress) return FirstOutfitStep.None;
                if (IsUnlocked(dress))
                    return EquippedDress == dress ? FirstOutfitStep.Save : FirstOutfitStep.Wear;
                return WorkshopOpen && CanCraft(dress) ? FirstOutfitStep.Make : FirstOutfitStep.None;
            }
        }

        public void MarkTutorialEntered()
        {
            if (HasEnteredTutorial) return;
            data.tutorialEntered = true;
            data.firstOutfitActive = true;
            Save();
        }

        public void SkipFirstOutfit()
        {
            if (!data.firstOutfitActive) return;
            data.firstOutfitActive = false;
            Save();
        }

        // Every playable deal, including a retry, pays once before the board changes.
        public bool TryEnterLevel(LevelDef level)
        {
            if (level == null || !level.IsValid) return false;
            const int cost = EnergyPerLevel;
            RecoverEnergy();
            if (data.energy < cost) return false;
            data.energy -= cost;
            Save();
            return true;
        }

        /// <summary>签到、游戏圈这类奖励可以把体力加到上限以上，自然恢复只补到上限。</summary>
        public void GainEnergy(int amount)
        {
            if (amount <= 0) return;
            RecoverEnergy();
            data.energy += amount;
            Save();
        }

        // ------------------------------------------------------------ 签到与游戏圈

        /// <summary>七日签到每天一种材料，各 1 份。第 7 天平时是蕾丝；第一次签满改送甜美侧尾樱粉图纸。</summary>
        public static readonly int[] CheckInMats =
        {
            (int)CraftMat.Cloth, (int)CraftMat.Hair, (int)CraftMat.DyeRed, (int)CraftMat.DyeYellow,
            (int)CraftMat.DyeBlue, (int)CraftMat.DyeBlack, (int)CraftMat.Lace,
        };
        public static readonly int[] CheckInCounts = { 1, 1, 1, 1, 1, 1, 1 };
        public const int CheckInDays = 7;
        public const string CheckInPrizeId = "hair_pink";

        public struct CheckInGrant
        {
            public int mat;
            public int count;
            public bool blueprint;
        }

        public bool CheckInPrizePending => data.checkPrizeDay == 0;

        /// <summary>这一天卡片上该显示什么。第一次的第 7 天是甜美侧尾樱粉图纸。</summary>
        public CheckInGrant PreviewCheckIn(int day)
        {
            bool prize = day == CheckInDays && (CheckInPrizePending || data.checkPrizeDay == Today);
            if (prize) return new CheckInGrant { blueprint = true };
            int i = Mathf.Clamp(day, 1, CheckInDays) - 1;
            return new CheckInGrant { mat = CheckInMats[i], count = CheckInCounts[i] };
        }

        public CheckInGrant LastCheckIn { get; private set; }

        static int DayKey(System.DateTime d) => d.Year * 10000 + d.Month * 100 + d.Day;
        static int Today => DayKey(System.DateTime.Now);
        static int Yesterday => DayKey(System.DateTime.Now.AddDays(-1));

        public bool ClaimedDouyin(bool sidebar) => sidebar ? data.sidebarClaimDay == Today : data.desktopClaimed;

        public bool CanClaimDouyin(bool sidebar) =>
            DouyinBridge.IsDouyin && !ClaimedDouyin(sidebar) &&
            (sidebar ? DouyinBridge.SidebarSupported && DouyinBridge.LaunchedFromSidebar &&
                DouyinBridge.SidebarVisitDay == Today : DouyinBridge.ShortcutAdded && Fits(CraftCatalog.DesktopGift()));

        public bool ClaimDouyin(bool sidebar)
        {
            if (!CanClaimDouyin(sidebar)) return false;
            if (sidebar)
            {
                data.sidebarClaimDay = Today;
                GainEnergy(1);
            }
            else
            {
                // 全部装得下才核销首礼，和材料一起写入同一份存档。
                data.desktopClaimed = true;
                AddMaterials(CraftCatalog.DesktopGift());
            }
            return true;
        }

        public bool CheckedInToday => data.checkDay == Today;

        public bool CheckInDoubledToday => data.checkDoubleDay == Today;

        /// <summary>把今天签到的材料再发一份。图纸不翻倍。今天没签、已经翻过、或今天是图纸，返回 false。</summary>
        public bool CanDoubleCheckIn
        {
            get
            {
                CheckInGrant grant = PreviewCheckIn(CheckedInToday ? CheckInRun : CheckInRun + 1);
                return !grant.blueprint && !CheckInDoubledToday && grant.count > 0
                    && Room(grant.mat) >= grant.count * (CheckedInToday ? 1 : 2);
            }
        }

        public bool DoubleCheckIn()
        {
            if (!CheckedInToday || !CanDoubleCheckIn) return false;
            CheckInGrant grant = PreviewCheckIn(data.checkRun);
            if (grant.blueprint || grant.count <= 0) return false;
            grant.count = Receive(grant.mat, grant.count);
            data.checkDoubleDay = Today;
            LastCheckIn = grant;
            Save();
            return true;
        }

        /// <summary>这一轮已经签了几天。断签一天或七天签满后，从第 1 天重新开始。</summary>
        public int CheckInRun
        {
            get
            {
                if (CheckedInToday) return data.checkRun;
                if (data.checkDay == Yesterday && data.checkRun < CheckInDays) return data.checkRun;
                return 0;
            }
        }

        /// <summary>签到成功返回当天是第几天（1~7），今天已签返回 0。发的东西在 LastCheckIn。</summary>
        public int CheckIn()
        {
            if (CheckedInToday) return 0;
            int run = CheckInRun + 1;
            data.checkRun = run;
            data.checkDay = Today;
            bool prize = run == CheckInDays && data.checkPrizeDay == 0;
            if (prize)
            {
                data.checkPrizeDay = Today;
                ItemDef item = database.Find(CheckInPrizeId);
                if (AddBlueprint(item))
                {
                    LastCheckIn = new CheckInGrant { blueprint = true };
                    return run;
                }
                int lace = (int)CraftMat.Lace;
                LastCheckIn = new CheckInGrant { mat = lace, count = Receive(lace, CheckInCounts[CheckInDays - 1]) };
            }
            else
            {
                CheckInGrant grant = PreviewCheckIn(run);
                grant.count = Receive(grant.mat, grant.count);
                LastCheckIn = grant;
            }
            Save();
            return run;
        }

        public bool ClubClaimedToday => data.clubDay == Today;

        public struct ClubOffer
        {
            public int mat0;
            public int count0;
            public int mat1;
            public int count1;
            public bool ready;
            public bool refreshed;
        }

        public bool ClubRefreshUsed => data.clubOfferDay == Today && data.clubRefreshed;

        /// <summary>今天的游戏圈奖励。两格各抽一次，可能是 1 份材料，也可能是 1 或 2 点体力。</summary>
        public ClubOffer EnsureClubOffer()
        {
            if (data.clubOfferDay != Today || data.clubCount0 < 1 || data.clubCount1 < 1)
            {
                if (!ClubClaimedToday)
                {
                    RollClubOffer();
                    data.clubOfferDay = Today;
                    data.clubRefreshed = false;
                    Save();
                }
            }
            // If a bin filled since the roll, show the replacement energy before claiming.
            if (!ClubClaimedToday)
            {
                if (data.clubMat0 >= 0 && Room(data.clubMat0) < data.clubCount0) data.clubMat0 = -1;
                int reserved = data.clubMat0 == data.clubMat1 ? data.clubCount0 : 0;
                if (data.clubMat1 >= 0 && Room(data.clubMat1) < reserved + data.clubCount1) data.clubMat1 = -1;
            }
            return ReadClubOffer();
        }

        /// <summary>看广告后重抽一次。今天已经换过或已经领过就不动。</summary>
        public bool RefreshClubOffer()
        {
            if (ClubClaimedToday || ClubRefreshUsed) return false;
            EnsureClubOffer();
            RollClubOffer();
            data.clubOfferDay = Today;
            data.clubRefreshed = true;
            Save();
            return true;
        }

        /// <summary>领走今天已经抽好的两格奖励。</summary>
        public bool ClaimClub()
        {
            if (ClubClaimedToday) return false;
            ClubOffer offer = EnsureClubOffer();
            if (!offer.ready) return false;
            data.clubDay = Today;
            int energy = 0;
            energy += GrantClubSlot(offer.mat0, offer.count0);
            energy += GrantClubSlot(offer.mat1, offer.count1);
            if (energy > 0)
                GainEnergy(energy);
            else
                Save();
            return true;
        }

        public string DescribeClubOffer(ClubOffer offer)
        {
            return DescribeClubSlot(offer.mat0, offer.count0) + "、" + DescribeClubSlot(offer.mat1, offer.count1);
        }

        static string DescribeClubSlot(int mat, int count)
        {
            if (mat < 0) return "体力 +" + count;
            return CraftCatalog.MatNames[mat] + " ×" + count;
        }

        /// <summary>材料返回 0。体力返回点数，由调用方一次加上。</summary>
        int GrantClubSlot(int mat, int count)
        {
            if (mat < 0) return count;
            Receive(mat, count);
            return 0;
        }

        void RollClubOffer()
        {
            RollClubSlot(out data.clubMat0, out data.clubCount0);
            RollClubSlot(out data.clubMat1, out data.clubCount1);
        }

        static void RollClubSlot(out int mat, out int count)
        {
            if (Random.Range(0, 2) == 0)
            {
                mat = -1;
                count = Random.Range(1, 3);
                return;
            }
            mat = Random.Range(0, CraftCatalog.MatCount);
            count = 1;
        }

        ClubOffer ReadClubOffer()
        {
            bool ready = data.clubOfferDay == Today && data.clubCount0 >= 1 && data.clubCount1 >= 1;
            return new ClubOffer
            {
                mat0 = data.clubMat0,
                count0 = data.clubCount0,
                mat1 = data.clubMat1,
                count1 = data.clubCount1,
                ready = ready,
                refreshed = ready && data.clubRefreshed,
            };
        }

        /// <summary>每日免费次数。看完加赛广告另开一局，均不扣体力。</summary>
        public const int PackPlaysPerDay = PackOrder.FreeTrips;

        public int[] PackReward(int stage) => CraftCatalog.PackMaterials(PlaysToday, stage);

        public int PackTrip => PlaysToday;
        public long PackTicket => (long)Today * 10 + PlaysToday;
        public bool HasPackInProgress => PlaysToday > 0 && !string.IsNullOrEmpty(data.packCheckpoint)
            && !PackStageClaimed(PackBoard.CarCount - 1);
        public string PackCheckpoint => HasPackInProgress ? data.packCheckpoint : null;

        public void SavePackCheckpoint(long ticket, PackBoard board)
        {
            // BoardAll advances before the reward decision. Do not skip an unsettled car on resume.
            if (board == null || board.Won || ticket != PackTicket || !HasPackInProgress ||
                (board.Car > 0 && !PackStageClaimed(board.Car - 1))) return;
            string next = board.Checkpoint;
            if (next == data.packCheckpoint || next.Length > 4096) return;
            if (board.Moves > 0 || board.Refills > 0 || board.SeatsFilled > 0 || board.Car > 0)
                MarkGoal(TaskCatalog.Goal.Pack);
            data.packCheckpoint = next;
            Save();
        }

        // 入场时已扣次数。结束只作废本局断点，保留已送达车辆的奖励和任务记录。
        public bool EndPack(long ticket)
        {
            if (ticket != PackTicket || !HasPackInProgress) return false;
            data.packCheckpoint = null;
            Save();
            return true;
        }

        int PlaysToday => data.packDay == Today ? data.packPlays : 0;

        public int PackPlaysLeft => Mathf.Max(0, PackPlaysPerDay - PlaysToday);

        public bool CanWatchForPack => PlaysToday == PackPlaysPerDay && !HasPackInProgress;

        public bool TryBeginPack()
        {
            int played = PlaysToday;
            if (HasPackInProgress || played >= PackPlaysPerDay) return false;
            BeginPack(played + 1);
            return true;
        }

        // Only a completed video for today's finished second trip can start the bonus trip.
        // Save its initial checkpoint with the counter so a restart can resume immediately.
        public bool TryBeginBonusPack(long ticket)
        {
            if (ticket != PackTicket || !CanWatchForPack) return false;
            BeginPack(PackOrder.BonusTrip);
            return true;
        }

        void BeginPack(int trip)
        {
            data.packDay = Today;
            data.packPlays = trip;
            data.packStageMask = 0;
            data.packCredits = new int[PackBoard.CarCount];
            data.packCheckpoint = PackBoard.DailyStart;
            Save();
        }

        int PackMaskToday => data.packDay == Today ? data.packStageMask : 0;

        public bool PackStageClaimed(int stage) => stage >= 0 && stage < PackBoard.CarCount &&
            (PackMaskToday & (1 << stage)) != 0;

        public int PackCredit(int stage) => PackStageClaimed(stage) && data.packCredits != null &&
            stage < data.packCredits.Length ? data.packCredits[stage] : 0;

        /// <summary>领第 stage 辆车的材料，times 是倍数（看广告翻倍）。这一局领过返回 false。</summary>
        public bool ClaimPackStage(int stage, int times)
        {
            if (stage < 0 || stage >= PackBoard.CarCount || !HasPackInProgress || PackStageClaimed(stage)) return false;
            if (times != 1 && times != 2) return false;
            if (stage > 0 && !PackStageClaimed(stage - 1)) return false;
            int[] mats = PackReward(stage);
            if (times == 2 && !Fits(mats, times)) return false;
            if (data.packCredits == null || data.packCredits.Length != PackBoard.CarCount)
                System.Array.Resize(ref data.packCredits, PackBoard.CarCount);
            data.packCredits[stage] = Fits(mats, times) ? times : 0;
            MarkGoal(TaskCatalog.Goal.Pack);
            if (stage == 0) MarkGoal(TaskCatalog.Goal.Dispatch);
            data.packStageMask = PackMaskToday | (1 << stage);
            if (stage == PackBoard.CarCount - 1) data.packCheckpoint = null;
            ReceiveAll(mats, times);
            Save();
            return true;
        }

        // ------------------------------------------------------------ 工坊

        /// <summary>通关第 1 关后开放工坊并掉落首张图纸。GM 也可以单独放开。</summary>
        public bool WorkshopOpen => data.levelsCleared >= CraftCatalog.WorkshopLevel || (data.gmWorkshop && GmAccess.Grants);

        /// <summary>GM 放开工坊。不改关卡进度，重置存档后恢复上锁。</summary>
        public void UnlockWorkshop()
        {
            if (!GmAccess.Grants) return;
            if (data.gmWorkshop) return;
            data.gmWorkshop = true;
            Save();
        }

        // 与签到、活动共用本地日界线。读取进度不写档，避免刷新红点时触发云同步。
        public static int TaskDay => Today;

        void BeginTaskDay(int day)
        {
            if (data.dailyTaskDay == day) return;
            data.dailyTaskDay = day;
            data.dailyTaskMask = data.dailyGiftMask = 0;
        }

        bool MarkGoal(TaskCatalog.Goal goal)
        {
            BeginTaskDay(Today);
            int bit = 1 << (int)goal;
            if ((data.dailyTaskMask & bit) != 0) return false;
            data.dailyTaskMask |= bit;
            return true;
        }

        public void ReportOutfitSaved()
        {
            bool changed = MarkGoal(TaskCatalog.Goal.Dress);
            if (FirstOutfit == FirstOutfitStep.Save)
            {
                data.firstOutfitActive = false;
                changed = true;
            }
            if (changed) Save();
        }

        public void ReportToolUsed()
        {
            if (MarkGoal(TaskCatalog.Goal.Tool)) Save();
        }

        bool Recorded(int slot) => data.dailyTaskDay == Today && (data.dailyTaskMask & (1 << slot)) != 0;

        public TaskCatalog.Goal DailyGoal(int slot)
        {
            if (LevelsCleared == LevelCatalog.Count && !Recorded(slot))
            {
                if (slot == (int)TaskCatalog.Goal.Clear) return TaskCatalog.Goal.CheckIn;
                if (slot == (int)TaskCatalog.Goal.Tool) return TaskCatalog.Goal.Dispatch;
            }
            return (TaskCatalog.Goal)slot;
        }

        public bool DailyDone(int slot)
        {
            if (slot < 0 || slot >= TaskCatalog.GoalCount) return false;
            if (Recorded(slot)) return true;
            switch (DailyGoal(slot))
            {
                case TaskCatalog.Goal.CheckIn: return CheckedInToday;
                case TaskCatalog.Goal.Pack:
                case TaskCatalog.Goal.Dispatch: return Recorded((int)TaskCatalog.Goal.Dispatch) || PackStageClaimed(0);
                default: return false;
            }
        }

        public int DailyCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < TaskCatalog.GoalCount; i++)
                    if (DailyDone(i)) count++;
                return count;
            }
        }

        public bool DailyClaimed(int tier) => tier >= 0 && tier < TaskCatalog.TierCount &&
            data.dailyTaskDay == Today && (data.dailyGiftMask & (1 << tier)) != 0;

        public bool CanClaimDaily(int tier) => tier >= 0 && tier < TaskCatalog.TierCount &&
            !DailyClaimed(tier) && DailyCount >= TaskCatalog.Required(tier) &&
            ButtonBalance <= int.MaxValue - TaskCatalog.ButtonsFor(tier);

        public bool TryClaimDaily(int tier, int shownDay, out int earnedButtons)
        {
            earnedButtons = 0;
            if (shownDay != Today || !CanClaimDaily(tier)) return false;

            // 两档可任意顺序领取，余额和领取标记同时保存。
            BeginTaskDay(shownDay);
            earnedButtons = CreditButtons(TaskCatalog.ButtonsFor(tier));
            data.dailyGiftMask |= 1 << tier;
            Save();
            return true;
        }

        public int MaterialCount(CraftMat mat) => data.materials[(int)mat];

        // Old above-cap balances remain spendable. No path may increase them.
        public int Room(int m) => Mathf.Max(0, CraftCatalog.Capacity(m) - data.materials[m]);

        public bool Fits(int[] gained, int times = 1)
        {
            if (!CraftCatalog.Any(gained) || gained.Length > CraftCatalog.MatCount || times < 1 || times > 2) return false;
            for (int m = 0; m < gained.Length; m++)
                if (gained[m] > Room(m) / times) return false;
            return true;
        }

        int Receive(int m, int amount)
        {
            int taken = Mathf.Clamp(amount, 0, Room(m));
            data.materials[m] += taken;
            return taken;
        }

        void ReceiveAll(int[] gained, int times = 1)
        {
            if (gained == null) return;
            for (int m = 0; m < CraftCatalog.MatCount && m < gained.Length; m++)
                Receive(m, gained[m] * times);
        }

        public void AddMaterials(int[] gained)
        {
            ReceiveAll(gained);
            Save();
        }

        public void AddMaterial(CraftMat mat, int amount)
        {
            if (Receive((int)mat, amount) > 0) Save();
        }

        // Preview only the part that fits. Never reroll or substitute a different material.
        public int[] Storable(int[] reward)
        {
            var credit = new int[CraftCatalog.MatCount];
            if (reward == null) return credit;
            for (int m = 0; m < credit.Length && m < reward.Length; m++)
                credit[m] = Mathf.Clamp(reward[m], 0, Room(m));
            return credit;
        }

        public bool HasBlueprint(ItemDef item) => item != null && data.blueprints.Contains(item.id);

        public bool AddBlueprint(ItemDef item)
        {
            if (item == null || HasBlueprint(item)) return false;
            data.blueprints.Add(item.id);
            Save();
            return true;
        }

        /// <summary>GM 一次发多张有配方的图纸。已经有的跳过，只存一次档。</summary>
        public int GrantBlueprints(List<ItemDef> items)
        {
            if (!GmAccess.Grants || items == null) return 0;
            int added = 0;
            for (int i = 0; i < items.Count; i++)
            {
                ItemDef item = items[i];
                if (item == null || string.IsNullOrEmpty(item.id) || HasBlueprint(item)) continue;
                if (CraftCatalog.RecipeOf(item.id) == null) continue;
                data.blueprints.Add(item.id);
                added++;
            }
            if (added > 0) Save();
            return added;
        }

        /// <summary>默认保留完整收集记录。工坊只查询还没做成装扮的图纸。</summary>
        public List<ItemDef> Blueprints(ItemSlot slot, bool includeCompleted = true)
        {
            var open = new List<ItemDef>();
            var done = includeCompleted ? new List<ItemDef>() : null;
            foreach (string id in data.blueprints)
            {
                ItemDef item = database.Find(id);
                if (item == null || item.slot != slot) continue;
                if (IsUnlocked(item)) done?.Add(item);
                else open.Add(item);
            }
            if (done != null) open.AddRange(done);
            return open;
        }

        public bool CanCraft(ItemDef item)
        {
            if (item == null || !HasBlueprint(item) || IsUnlocked(item)) return false;
            int[] need = CraftCatalog.RecipeOf(item.id);
            if (!CraftCatalog.Any(need)) return false;
            for (int m = 0; m < CraftCatalog.MatCount; m++)
            {
                if (data.materials[m] < need[m]) return false;
            }
            return true;
        }

        // 只提示本次入库刚好凑齐的配方。查询不参与材料发放，也不消耗库存。
        public ItemDef NewlyCraftable(int[] credit)
        {
            if (credit == null || !WorkshopOpen) return null;
            foreach (string id in data.blueprints)
            {
                int[] need = CraftCatalog.RecipeOf(id);
                if (need == null || data.unlocked.Contains(id)) continue;
                bool fits = true, crossed = false;
                for (int i = 0; i < need.Length; i++)
                {
                    if (data.materials[i] < need[i]) { fits = false; break; }
                    if (i < credit.Length && data.materials[i] - credit[i] < need[i]) crossed = true;
                }
                if (fits && crossed) return database.Find(id);
            }
            return null;
        }

        public bool Craft(ItemDef item) => Craft(item, out _);

        public bool Craft(ItemDef item, out ItemDef newPattern)
        {
            newPattern = null;
            if (!CanCraft(item)) return false;
            int[] need = CraftCatalog.RecipeOf(item.id);
            for (int m = 0; m < CraftCatalog.MatCount; m++)
                data.materials[m] -= need[m];
            Collect(item);
            // 扣料、入衣柜和开放进阶图纸一起存，关卡或广告回调不重复发。
            newPattern = LearnPattern(CraftCatalog.NextStyle(item.id));
            Save();
            return true;
        }

        ItemDef LearnPattern(string id)
        {
            if (id == null || data.blueprints.Contains(id) || data.unlocked.Contains(id)) return null;
            ItemDef pattern = database.Find(id);
            if (pattern != null) data.blueprints.Add(id);
            return pattern;
        }

        public bool AnyCraftReady
        {
            get
            {
                if (!WorkshopOpen || data.blueprints == null) return false;
                for (int i = 0; i < data.blueprints.Count; i++)
                {
                    ItemDef item = database.Find(data.blueprints[i]);
                    if (CanCraft(item)) return true;
                }
                return false;
            }
        }

        public bool AnyTaskReady => CanClaimDaily(0) || CanClaimDaily(1);

        public enum SourceJump
        {
            None,
            PlayLevel,
            Workshop,
            CheckIn,
        }

        /// <summary>未解锁物品的获取途径文案与一键跳转目标，衣柜锁态预览用。</summary>
        public string DescribeSource(ItemDef item, out SourceJump jump)
        {
            jump = SourceJump.PlayLevel;
            if (item == null) return "";
            if (item.id == CheckInPrizeId)
            {
                jump = HasBlueprint(item) ? SourceJump.Workshop : SourceJump.CheckIn;
                return HasBlueprint(item) ? "已有图纸 · 去工坊制作" : "七日签到第 7 天送图纸 · 去签到";
            }
            if (HasBlueprint(item))
            {
                jump = SourceJump.Workshop;
                return CanCraft(item) ? "材料已齐！去工坊制作" : "已有图纸 · 去工坊查看配方";
            }
            string first = CraftCatalog.BaseStyle(item.id);
            ItemDef baseItem = first == null ? null : database.Find(first);
            if (baseItem != null && HasBlueprint(baseItem))
            {
                jump = SourceJump.Workshop;
                return "制作「" + baseItem.displayName + "」可得图纸";
            }
            for (int lv = 1; lv <= LevelCatalog.Count; lv++)
            {
                CraftCatalog.LevelReward lr = CraftCatalog.RewardFor(lv);
                if (lr.itemId != (first ?? item.id)) continue;
                if (baseItem != null)
                    return "第 " + lv + " 关后制作「" + baseItem.displayName + "」";
                if (lr.kind == CraftCatalog.Kind.Gift)
                {
                    jump = SourceJump.PlayLevel;
                    return "通关第 " + lv + " 关直接解锁 · 去闯关";
                }
                jump = SourceJump.PlayLevel;
                return "通关第 " + lv + " 关获得图纸 · 去闯关";
            }
            if (CraftCatalog.RecipeOf(item.id) != null)
            {
                jump = WorkshopOpen ? SourceJump.Workshop : SourceJump.PlayLevel;
                return "闯关获得工坊图纸制作 · 去闯关";
            }
            return "继续闯关收集解锁";
        }

        // ------------------------------------------------------------ 读写

        public const int WelcomeDyeCount = 5;
        public static readonly CraftMat[] WelcomeDyes =
            { CraftMat.DyeRed, CraftMat.DyeYellow, CraftMat.DyeBlue, CraftMat.DyeBlack };

        // Both clients used save.v2. Inspect the original fields before Load()
        // can normalise the wardrobe, grant patterns or write energy recovery.
        public static bool IsLegacy2D(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return false;
            bool Field(string key)
            {
                int i = raw.IndexOf("\"" + key + "\"", System.StringComparison.Ordinal);
                if (i < 0) return false;
                i += key.Length + 2;
                while (i < raw.Length && char.IsWhiteSpace(raw[i])) i++;
                return i < raw.Length && raw[i] == ':';
            }
            if (Field("received3DWelcome") || Field("firstOutfitActive") || Field("seriesApplied") ||
                Field("newHair") || Field("packCheckpoint") || Field("dailyTaskDay")) return false;
            if (!Field("levelsCleared") || !Field("unlocked") ||
                !(Field("starterGranted") || Field("toolDay") || Field("swapsToday") ||
                  (Field("equippedDress") && Field("energyUtc") && !Field("tutorialEntered")))) return false;
            try { return JsonUtility.FromJson<SaveData>(raw)?.unlocked != null; }
            catch (System.ArgumentException) { return false; }
        }

        // Build the replacement off disk. Receipt and all four dyes are one write.
        public static string Prepare3DWelcome(string expected)
        {
            if (RawLocal != expected || !IsLegacy2D(expected)) return null;
            var fresh = new SaveData { received3DWelcome = true };
            foreach (CraftMat dye in WelcomeDyes) fresh.materials[(int)dye] = WelcomeDyeCount;
            return JsonUtility.ToJson(fresh);
        }

        void Load()
        {
            string json = RawLocal;
            data = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<SaveData>(json);
            if (data == null)
                data = new SaveData();

            PrepareStudio();
            data.buttonBalance = Mathf.Max(0, data.buttonBalance);
            data.equippedDress = GameDatabase.CanonicalId(data.equippedDress);
            data.equippedWings = GameDatabase.CanonicalId(data.equippedWings);
            data.equippedHair = GameDatabase.CanonicalId(data.equippedHair);
            if (data.unlocked == null)
                data.unlocked = new List<string>();
            for (int i = 0; i < data.unlocked.Count; i++)
                data.unlocked[i] = GameDatabase.CanonicalId(data.unlocked[i]);

            for (int i = 0; i < database.items.Count; i++)
            {
                ItemDef item = database.items[i];
                if (item == null || !item.unlockedFromStart) continue;
                if (!data.unlocked.Contains(item.id))
                    data.unlocked.Add(item.id);
            }

            // 老存档没有未试穿记录，不给已有的颜色补发角标。
            if (data.newHair == null) data.newHair = new List<string>();
            data.newHair.RemoveAll(id => !data.unlocked.Contains(id) || database.Find(id)?.slot != ItemSlot.Hair);
            if (data.blueprints == null)
                data.blueprints = new List<string>();
            if (data.materials == null || data.materials.Length != CraftCatalog.MatCount)
            {
                var resized = new int[CraftCatalog.MatCount];
                if (data.materials != null)
                    System.Array.Copy(data.materials, resized, Mathf.Min(data.materials.Length, resized.Length));
                data.materials = resized;
            }

            if (string.IsNullOrEmpty(data.equippedDress) && database.defaultDress != null)
                data.equippedDress = database.defaultDress.id;
            if (string.IsNullOrEmpty(data.equippedHair) && database.defaultHair != null)
                data.equippedHair = database.defaultHair.id;

            if (!data.seriesApplied)
            {
                // 旧档保留所有原图纸。只补已过关的新节点和已做成的基础款，不补发材料或星星。
                int end = System.Math.Min(data.levelsCleared, LevelCatalog.Count);
                for (int lv = 1; lv <= end; lv++)
                    LearnPattern(CraftCatalog.RewardFor(lv).itemId);
                foreach (string id in data.unlocked)
                    LearnPattern(CraftCatalog.NextStyle(id));
                data.seriesApplied = true;
                if (!string.IsNullOrEmpty(json)) Save();
            }
            RecoverEnergy();
        }

        void Save()
        {
            WriteRaw(JsonUtility.ToJson(data));
            if (Application.isPlaying) CloudSync.Touch();
            PlayerPrefs.Save();
        }

        public static bool HasLocal => PlayerPrefs.HasKey(Key) || PlayerPrefs.HasKey(Backup);

        public static string RawLocal => LocalDualSlotStore.ReadWithBackupFallback(null, Key, Backup) ?? "";

        /// <summary>云端下行用，不标脏。内存里的衣柜要再 Reload。</summary>
        public static void WriteRaw(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                LocalDualSlotStore.RemoveBoth(null, Key, Backup);
                return;
            }
            LocalDualSlotStore.WriteWithBackupRotation(null, Key, Backup, json);
        }

        public void Reload() => Load();

#if UNITY_EDITOR
        public void Wipe()
        {
            LocalDualSlotStore.RemoveBoth(null, Key, Backup);
            ResetFreshSave();
        }
#endif
        internal void ResetFreshSave()
        {
            data = null;
            Load();
            Save();
        }
    }
}
