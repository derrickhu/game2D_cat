using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 过关领奖。RewardHud 创建展示位，这里处理揭晓、试穿和材料翻倍。
    /// 奖励由结算数据生成，飞入、跳过和重复点击都不改发放数量。
    /// </summary>
    public class RewardPanel : Panel
    {
        const float PaperAspect = 607f / 782f;
        static readonly Color GlowGold = new Color(1f, 0.86f, 0.42f, 0.28f);

        static Sprite blueprintPaper;

        RewardHud hud;
        Button shareRecording;
        RectTransform gift;
        bool hasSecondary, showAd, opened;
        bool firstDress;
        int adRequest;
        string title, normalHint;
        ItemDef nextPattern;
        ItemDef readyPattern;
        Vector2 entry;
        RectTransform plate;
        Text nameLabel;
        Text hintLabel;
        Button takeButton;
        Text takeLabel;
        Button continueButton;
        Text continueLabel;
        Button doubleButton;
        bool canTryOn;
        bool matsDoubled;
        bool leaving;
        RectTransform sourceSlot;
        bool matAdBusy;
        RectTransform fxLayer;
        Sprite paperBit;

        ItemDef reward;
        bool isBlueprint;
        bool revealed;

        class Prize
        {
            public RectTransform rect;
            public int quantity;
            public int materialIndex = -1;
            public bool card;
            public Vector2 rest;
            public RectTransform glow;
            public Image glowImage;
            public Text times;
        }

        readonly List<Prize> prizes = new List<Prize>();
        float idle;
        float rainLeft;
        float rainClock;

        class Bit
        {
            public RectTransform rect;
            public Image image;
            public Vector2 velocity;
            public float gravity;
            public float drag;
            public float spin;
            public float age;
            public float life;
            public float sway;
        }

        static readonly Color32[] ConfettiColors =
        {
            new Color32(255, 195, 46, 255), new Color32(245, 75, 128, 255),
            new Color32(68, 221, 255, 255), new Color32(159, 252, 93, 255)
        };

        readonly List<Bit> bits = new List<Bit>();
        readonly Stack<Bit> spare = new Stack<Bit>();

        GameDatabase Db => app.Database;

        protected override void Build()
        {
            Transform frameBg = transform.Find("Backdrop");
            if (frameBg != null)
                frameBg.gameObject.SetActive(false);

            // 直接装配代码化 3D 休闲领奖页，彻底绕过旧 2D RewardScreen 预制体
            hud = RewardHud.Assemble((RectTransform)transform, app.Database);
            if (hud == null)
            {
                Debug.LogError("[一裙又一裙] 领奖页装配失败");
                return;
            }

            var rect = (RectTransform)hud.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.SetAsFirstSibling();

            gift = hud.gift;
            plate = hud.plate;
            nameLabel = hud.nameLabel;
            hintLabel = hud.hintLabel;
            takeButton = hud.takeButton;
            takeLabel = hud.takeLabel;
            continueButton = hud.continueButton;
            continueLabel = hud.continueLabel;
            fxLayer = hud.fxLayer;
            paperBit = Ui3DKits.GetSprite("atelier_mat_slot");
            hud.Wire(OnTap, OnTake, OnContinue);
            if (DouyinBridge.IsDouyin)
            {
                shareRecording = Ui3DKits.MakeJellyButton(hud.content, "ShareRecording", "soft_bar_rose",
                    "拍抖音", Vector2.one * .5f, new Vector2(-375, 752), new Vector2(218,96),
                    40, Color.white, onClick: () => DouyinBridge.ShareRecordedVideo(
                        "一裙又一裙，衣橱整理完成！", "一裙又一裙,换装收纳", null));
                shareRecording.gameObject.SetActive(false);
            }
        }

        public override void OnShow()
        {
            if (shareRecording) shareRecording.gameObject.SetActive(false);
            LevelDef level = app.PendingLevel;
            reward = level != null ? level.reward : null;
            isBlueprint = reward == null && app.PendingNewPrint && level != null && level.blueprint != null;
            if (isBlueprint)
                reward = level.blueprint;
            // 直送的裙子、发型、翅膀都可立即收下并穿戴；新图纸可一键去工坊查看制作。
            canTryOn = !app.GmPlay && !isBlueprint && reward != null;
            firstDress = !app.GmPlay && level != null && level.index == 1
                && app.Wardrobe.FirstOutfit == FirstOutfitStep.Make;
            readyPattern = null;
            RefreshCraftAction();
            LevelDef next = app.GmPlay
                ? (level != null ? app.LevelAt(level.index + 1) : null)
                : app.NextLevel;
            continueLabel.text = firstDress ? "去工坊做裙子" : next != null ? "继续第" + next.index + "关" : "回首页";
            if (exitFade == null)
                exitFade = hud.gameObject.AddComponent<CanvasGroup>();
            exitFade.alpha = 1;
            leaving = false;
            revealed = false;
            matsDoubled = false;
            matAdBusy = false;
            title = level == null ? "整理完成！" : "第 " + level.index + " 关完成！";
            hasSecondary = next != null || CanGoWorkshop || canTryOn;
            showAd = OfferDouble;
            hud.ApplyChrome(showAd, hasSecondary, title);
            ClearBits();
            BuildPrizes();
            var game = app.RewardOverGame ? app.PanelOf<GamePanel>(ScreenId.Game) : null;
            hud.Buttons.Begin(game, hud.WalletY, app.Wardrobe.ButtonBalance, game != null && !app.GmPlay ? app.PendingButtons : 0);
            sourceSlot = game != null ? game.WinGiftSlot : null;
            if (sourceSlot != null) sourceSlot.gameObject.SetActive(false);
            entry = sourceSlot != null ? (Vector2)hud.content.InverseTransformPoint(sourceSlot.position) : Vector2.down * 332;
            PrepareDoubleButton();
            idle = rainLeft = rainClock = 0;
            opened = false;
            nextPattern = null;
            normalHint = null;
            hud.Hint("");
            nameLabel.text = "";
            Sample(0);
            if (prizes.Count == 0 || !Application.isPlaying)
            {
                ApplyReveal();
                return;
            }
            StartCoroutine(ShowRoutine());
        }

        public override void OnHide()
        {
            HideGuide();
            Sfx.FadeCelebration();
            matAdBusy = false;
            if (sourceSlot != null) sourceSlot.gameObject.SetActive(true);
            sourceSlot = null;
            StopAllCoroutines();
            ClearBits();
            ClearPrizes();
        }

        void OnTap()
        {
            if (!revealed && !leaving) ApplyReveal();
        }

        // 所有展示元素使用同一时钟。跳过直接采样终帧，不重播音效、发奖或自动点击。
        void Sample(float t)
        {
            hud.SetBackdrop(app.RewardOverGame, t);
            hud.Show.Pose(t, entry);
            hud.Buttons.Sample(t);
            for (int i = 0; i < prizes.Count; i++)
            {
                Prize prize = prizes[i];
                hud.Show.Prize(prize.rect, prize.rest, t, i, RewardHud.Focus);
                if (prize.times != null)
                    prize.times.rectTransform.localScale = Vector3.one * RewardShow.Pop((t - .81f - i * .064f) / .18f);
            }
            plate.localScale = Vector3.one * RewardShow.Pop((t - .83f) / .22f);
            hud.Actions(t, showAd ? doubleButton : null, hasSecondary);
            if (firstDress && guide == null && t >= RewardShow.Ready)
            {
                guide = FirstOutfitGuide.Create(root);
                guide.Point((RectTransform)continueButton.transform);
            }
        }

        void Unbox()
        {
            if (opened || !Application.isPlaying) return;
            opened = true;
            WxBridge.Vibrate(WxBridge.Buzz.Medium);
            Celebrate();
        }

        IEnumerator ShowRoutine()
        {
            float last = 0;
            for (float t = 0; t < RewardShow.Ready; t += Time.deltaTime)
            {
                if (last < RewardShow.Land && t >= RewardShow.Land && t < RewardShow.Open)
                    Sfx.Play(SfxId.GiftLand);
                if (t >= RewardShow.Open) Unbox();
                // Let the cannons speak first. Only play the flourish if the
                // animation reaches it normally, never in a burst on skip.
                const float glint = RewardShow.Open + .12f;
                if (last >= RewardShow.Open && last < glint && t >= glint && t < .79f)
                    Sfx.Play(SfxId.GiftPop);
                if (last >= glint) RewardShow.Chime(last, t, prizes.Count, .79f, .50f);
                Sample(t);
                if (last < .82f && t >= .82f) FinishReveal();
                if (leaving || matAdBusy || matsDoubled) yield break;
                last = t;
                yield return null;
            }
            Sample(RewardShow.Ready);
            Unbox();
            FinishReveal();
        }

        public void ApplyReveal()
        {
            if (leaving || revealed) return;
            StopAllCoroutines();
            Sample(RewardShow.Ready);
            Unbox();
            FinishReveal();
        }

        bool CanGoWorkshop => !app.GmPlay && app.Wardrobe.WorkshopOpen &&
            (isBlueprint || readyPattern != null || BinFull);

        string ReadyTitle => readyPattern.slot == ItemSlot.Dress ? "裙装材料已齐！" :
            readyPattern.slot == ItemSlot.Hair ? app.Wardrobe.HairRewardKind(readyPattern) + "材料已齐！" : "翅膀材料已齐！";

        void RefreshCraftAction()
        {
            if (!app.GmPlay && readyPattern == null)
                readyPattern = isBlueprint && app.Wardrobe.CanCraft(reward)
                    ? reward : IsHairReward ? null : app.Wardrobe.NewlyCraftable(app.PendingMaterials);
            takeLabel.text = firstDress ? "跳过引导" : canTryOn ? "收下并试穿" : readyPattern != null ? "去工坊制作" :
                CanGoWorkshop ? "去工坊看看" : "回到首页";
        }

        bool IsHairReward => reward != null && reward.slot == ItemSlot.Hair;

        void FinishReveal()
        {
            if (revealed) return;
            revealed = true;
            bool materials = CraftCatalog.Any(app.PendingMaterials);
            if (isBlueprint && reward != null)
                nameLabel.text = reward.slot == ItemSlot.Dress ? "获得新裙装图纸" :
                    IsHairReward ? "获得" + app.Wardrobe.HairRewardKind(reward) + "图纸" : "获得新翅膀图纸";
            else if (reward != null)
            {
                if (Application.isPlaying && !app.GmPlay) app.Wardrobe.Unlock(reward);
                nameLabel.text = reward.slot == ItemSlot.Dress ? "解锁新裙装" :
                    IsHairReward ? "解锁" + app.Wardrobe.HairRewardKind(reward) : "解锁了「" + reward.displayName + "」";
            }
            else
                nameLabel.text = readyPattern != null ? ReadyTitle :
                    materials ? "材料已放入工坊" : "材料库存已满";

            if (firstDress)
            {
                nameLabel.text = "获得" + app.Wardrobe.FirstDress.displayName + "图纸";
                hud.Hint("材料齐啦，去工坊做第一条裙子吧！");
            }
            else if (app.GmPlay) hud.Hint("GM 预览，材料不入库");
            else if (IsHairReward)
                hud.Hint(WardrobeStyleCatalog.ItemName(reward) + (BinFull ? "（部分材料已满）" : ""));
            else if (BinFull) hud.Hint(materials ? "部分材料已满，仅收下图中数量" : "去工坊做件新装吧");
            else if (reward != null && !isBlueprint) hud.Hint("已经放进衣柜");
            else
            {
                // 预告仅查固定表，绝不生成未来关卡或改变掉落。不预告已拥有的图纸。
                int from = app.Wardrobe.LevelsCleared + 1;
                for (int n = from; n <= app.LevelCount; n++)
                {
                    var drop = CraftCatalog.RewardFor(n);
                    if (drop.kind == CraftCatalog.Kind.Gift || string.IsNullOrEmpty(drop.itemId)) continue;
                    var item = Db.Find(drop.itemId);
                    if (item == null || app.Wardrobe.HasBlueprint(item) || app.Wardrobe.IsUnlocked(item)) continue;
                    nextPattern = item;
                    hud.Hint(n == from ? "下一关可得新图纸" : "再过 " + (n - from + 1) + " 关得新图纸", item);
                    return;
                }
                hud.Hint(readyPattern != null ? "去工坊做件新装吧" : "活动也能收集材料");
            }
        }

        void BuildPrizes()
        {
            ClearPrizes();
            if (isBlueprint && reward != null)
                SpawnPaper(reward);
            else if (reward != null)
                SpawnPrizeForItem(reward);

            SpawnMaterials();
            LayoutPrizes();
        }

        void SpawnMaterials()
        {
            int[] mats = app.PendingMaterials;
            if (mats == null) return;
            int[] fixedDrop = BinFull ? CraftCatalog.MaterialsFor(app.PendingLevel.index) : null;
            for (int m = 0; m < mats.Length && m < CraftCatalog.MatCount; m++)
            {
                if (mats[m] <= 0 && (fixedDrop == null || fixedDrop[m] == 0)) continue;
                prizes.Add(new Prize
                {
                    rect = UiKit.Rect(gift, "Prize", Vector2.one * .5f, Vector2.zero, Vector2.zero),
                    materialIndex = m,
                    quantity = mats[m]
                });
            }
        }

        /// <summary>金边证书纸。裙子铺满纸心，发型小图居中，后面一圈会呼吸的金光，支持 Wave-2 零白闪 3D 棚拍图。</summary>
        void SpawnPaper(ItemDef item)
        {
            bool hair = item != null && item.slot == ItemSlot.Hair;
            RectTransform sheet = UiKit.Rect(gift, "Blueprint", new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(220f, 286f));
            var prize = new Prize { rect = sheet, card = true };
            if (Db != null && Db.rewardRays != null)
            {
                Image glow = UiKit.Icon(sheet, "Glow", Db.rewardRays, new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(460f, 460f));
                glow.color = GlowGold;
                prize.glow = glow.rectTransform;
                prize.glowImage = glow;
            }

            Sprite art = BlueprintPaper();
            if (art != null)
            {
                Image face = UiKit.Icon(sheet, "Face", art, new Vector2(0.5f, 0.5f),
                    Vector2.zero, Vector2.one * 100f);
                face.preserveAspect = true;
                Fill(face.rectTransform, 0f);
                Ui3DKits.AddSoftShadow(face, new Vector2(0f, -10f), new Color(0.14f, 0.08f, 0.24f, 0.42f));
            }
            else
            {
                Image cardBg = Ui3DKits.MakeCreamCard(sheet, "Face", new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(220f, 286f), slotStyle: true);
                Fill(cardBg.rectTransform, 0f);
            }

            if (item != null)
            {
                Image mark = UiKit.Icon(sheet, "Dress", null, new Vector2(0.5f, 0.5f),
                    Vector2.zero, Vector2.one * 100f);
                mark.preserveAspect = true;
                mark.raycastTarget = false;
                RectTransform dressRect = mark.rectTransform;
                // 柔软 3D 展开图纸顶部为卷轴折边，装扮图标居中落在下方柔软奶白纸面，避开卷边与右下微卷角。
                dressRect.anchorMin = hair ? new Vector2(0.16f, 0.14f) : new Vector2(0.08f, 0.11f);
                dressRect.anchorMax = hair ? new Vector2(0.84f, 0.72f) : new Vector2(0.90f, 0.75f);
                dressRect.offsetMin = Vector2.zero;
                dressRect.offsetMax = Vector2.zero;
                WardrobeStyleCatalog.BindItemIconZeroFlash(mark, item);
                Ui3DKits.AddSoftShadow(mark, new Vector2(0f, -6f), new Color(0.32f, 0.20f, 0.12f, 0.26f));
            }

            prizes.Add(prize);
        }

        void SpawnPrizeForItem(ItemDef item)
        {
            Image image = UiKit.Icon(gift, "Prize", null, new Vector2(0.5f, 0.5f),
                Vector2.zero, Vector2.one * 200f);
            image.preserveAspect = true;
            image.raycastTarget = false;
            Ui3DKits.AddSoftShadow(image, new Vector2(0f, -6f), Ui3DKits.CocoaShadow);
            if (item != null)
                WardrobeStyleCatalog.BindItemIconZeroFlash(image, item);
            if (image.sprite == null)
            {
                image.sprite = UiKit.Circle;
                image.color = Palette.Lemon;
            }
            prizes.Add(new Prize { rect = image.rectTransform, card = false });
        }

        static Sprite BlueprintPaper()
        {
            if (blueprintPaper == null)
                blueprintPaper = Resources.Load<Sprite>("Ui/blueprint_paper");
            return blueprintPaper;
        }

        static void Fill(RectTransform rect, float inset)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
        }

        void LayoutPrizes()
        {
            int n = prizes.Count;
            if (n == 0) return;
            float paperH = 367f;
            float mat = n == 1 ? 326f : n == 2 ? 276f : 252f;
            var widths = new float[n];
            float width = 0f;
            for (int i = 0; i < n; i++)
            {
                widths[i] = prizes[i].card ? paperH * PaperAspect : mat;
                width += widths[i];
            }
            float gap = n <= 1 ? 0f : (n <= 3 ? 45f : 18f);
            width += gap * (n - 1);
            const float limit = 980f;
            if (n > 1 && width > limit)
            {
                float scale = limit / width;
                paperH *= scale;
                mat *= scale;
                gap *= scale;
                for (int i = 0; i < n; i++)
                    widths[i] *= scale;
                width = limit;
            }
            float x = -width * 0.5f;
            for (int i = 0; i < n; i++)
            {
                float h = prizes[i].card ? paperH : mat;
                prizes[i].rect.sizeDelta = new Vector2(widths[i], h);
                if (prizes[i].glow != null)
                {
                    float g = h * 1.65f;
                    prizes[i].glow.sizeDelta = new Vector2(g, g);
                }
                Prize prize = prizes[i];
                if (prize.materialIndex >= 0)
                    prize.times = CraftView.BuildReward(prize.rect, CraftView.MatIcon(Db, prize.materialIndex), prize.quantity);
                float arc = n <= 1 ? 0f : Mathf.Sin((i + 0.5f) / n * Mathf.PI) * 12f;
                prizes[i].rest = new Vector2(x + widths[i] * 0.5f, arc);
                x += widths[i] + gap;
            }
        }

        void ClearPrizes()
        {
            for (int i = 0; i < prizes.Count; i++)
            {
                if (prizes[i].rect == null) continue;
                if (Application.isPlaying)
                    Destroy(prizes[i].rect.gameObject);
                else
                    DestroyImmediate(prizes[i].rect.gameObject);
            }
            prizes.Clear();
        }

        bool BinFull
        {
            get
            {
                if (app.GmPlay || app.PendingLevel == null || app.PendingMaterials == null) return false;
                int[] fixedDrop = CraftCatalog.MaterialsFor(app.PendingLevel.index);
                for (int m = 0; m < fixedDrop.Length; m++)
                    if (fixedDrop[m] > app.PendingMaterials[m]) return true;
                return false;
            }
        }

        bool OfferDouble => !matsDoubled && !app.GmPlay && !BinFull && app.Wardrobe.Fits(app.PendingMaterials);

        void PrepareDoubleButton()
        {
            if (!OfferDouble)
            {
                if (doubleButton != null)
                    doubleButton.gameObject.SetActive(false);
                return;
            }

            if (doubleButton == null)
            {
                doubleButton = Ui3DKits.MakeJellyButton(hud.content, "DoubleMatsButton",
                    "soft_bar_mango", "材料翻倍", new Vector2(0.5f, 0.5f),
                    hud.DoublePosition, new Vector2(418f, 129f), 43, Color.white,
                    leadingIconKey: Ui3DKits.Keys.IcoAdPlay, iconSize: 60f,
                    outlineText: true, pressedScale: 0.91f, onClick: OnDoubleMaterials);
                Ui3DKits.AddSoftShadow(doubleButton.targetGraphic, new Vector2(0f, -7f), new Color(0.45f, 0.24f, 0.10f, 0.28f));

                Text label = doubleButton.GetComponentInChildren<Text>();
                if (label != null)
                {
                    label.alignment = TextAnchor.MiddleCenter;
                    label.resizeTextForBestFit = true;
                    label.resizeTextMinSize = Ui3DKits.T3;
                    label.resizeTextMaxSize = 44;
                }
            }
            else
            {
                ((RectTransform)doubleButton.transform).anchoredPosition = hud.DoublePosition;
            }
            doubleButton.interactable = true;
            Text caption = doubleButton.GetComponentInChildren<Text>();
            if (caption != null)
                caption.text = "材料翻倍";
            doubleButton.transform.localScale = Vector3.zero;
            doubleButton.gameObject.SetActive(false);
            doubleButton.transform.SetAsLastSibling();
        }

        void OnDoubleMaterials()
        {
            if (matAdBusy || leaving || !revealed || !OfferDouble) return;
            Sample(RewardShow.Ready);
            int[] mats = app.PendingMaterials;
            if (normalHint == null) normalHint = hintLabel.text;
            matAdBusy = true;
            int request = ++adRequest;
            doubleButton.interactable = false;
            const string scene = "reward_mats";
            Analytics.AdRequest(scene, WxBridge.RewardAdUnitId);
            WxBridge.ShowRewarded(WxBridge.RewardAdUnitId, () =>
            {
                if (this == null || app == null || request != adRequest || mats != app.PendingMaterials || !matAdBusy) return;
                matAdBusy = false;
                matsDoubled = true;
                showAd = false;
                if (!app.GmPlay)
                    app.Wardrobe.AddMaterials(mats);
                RefreshCraftAction();
                if (readyPattern != null && reward == null) nameLabel.text = ReadyTitle;
                hasSecondary |= CanGoWorkshop;
                hud.ApplyChrome(false, hasSecondary, title);
                Analytics.AdShow(scene, WxBridge.RewardAdUnitId);
                Analytics.AdClose(scene, WxBridge.RewardAdUnitId, true);
                if (doubleButton != null)
                    doubleButton.gameObject.SetActive(false);
                if (hintLabel != null)
                    StartCoroutine(FlashHint(request, "材料已翻倍"));
                StartCoroutine(PlayDouble());
            }, earlyClose =>
            {
                if (this == null || app == null || request != adRequest || mats != app.PendingMaterials || !matAdBusy) return;
                matAdBusy = false;
                doubleButton.interactable = true;
                if (earlyClose) Analytics.AdClose(scene, WxBridge.RewardAdUnitId, false);
                else Analytics.AdError(scene, WxBridge.RewardAdUnitId, "load_or_show_failed");
                Sfx.Play(SfxId.Deny);
                if (hintLabel != null)
                    StartCoroutine(FlashHint(request, earlyClose ? "广告没看完" : "广告暂未准备好"));
            });
        }

        /// <summary>翻倍后按实际发放总数更新每种材料。</summary>
        IEnumerator PlayDouble()
        {
            Sfx.Play(SfxId.Confetti);
            int shown = 0;
            for (int i = 0; i < prizes.Count; i++)
            {
                Prize prize = prizes[i];
                if (prize.quantity <= 0 || prize.rect == null) continue;
                StartCoroutine(PopTimes(prize, shown * 0.07f));
                shown++;
            }
            if (shown == 0)
                yield break;
            yield return new WaitForSeconds(shown * 0.07f + 0.5f);
        }

        IEnumerator PopTimes(Prize prize, float delay)
        {
            if (delay > 0f)
                yield return new WaitForSeconds(delay);
            if (prize.rect == null) yield break;
            prize.times.text = "×" + (prize.quantity * 2);
            RectTransform count = prize.times.rectTransform;
            BurstSparkles(prize.rest);
            const float duration = .42f;
            for (float t = 0; t < duration; t += Time.deltaTime)
            {
                float k = t / duration;
                // 数字先弹出，材料轻轻跟随，给相邻图纸和下方箱口留空。
                count.localScale = Vector3.one * (.68f + .32f * EaseOutBack(Mathf.Clamp01(k * 1.8f)));
                prize.rect.localScale = Vector3.one * (1f + Mathf.Sin(k * Mathf.PI) * .105f);
                yield return null;
            }
            prize.rect.localScale = Vector3.one;
            count.localScale = Vector3.one;
        }

        IEnumerator FlashHint(int request, string message)
        {
            if (hintLabel == null) yield break;
            hud.Hint(message);
            yield return new WaitForSeconds(1.2f);
            if (request == adRequest && hintLabel != null)
                hud.Hint(normalHint, nextPattern);
        }

        void OnTake()
        {
            if (leaving || matAdBusy || !revealed) return;
            leaving = true;
            Sfx.Play(SfxId.Claim);
            WxBridge.Vibrate(WxBridge.Buzz.Light);
            if (firstDress)
            {
                app.Wardrobe.SkipFirstOutfit();
                app.Show(ScreenId.Home);
                return;
            }
            if (canTryOn && reward != null)
            {
                app.ShowFitting(reward);
                return;
            }
            if (CanGoWorkshop)
            {
                var target = readyPattern != null ? readyPattern : reward;
                app.OpenPrintTab = target != null;
                if (app.OpenPrintTab) app.PendingPrintSlot = target.slot;
                app.PendingPrint = target != null && target.slot == ItemSlot.Hair ? target : null;
                app.Show(ScreenId.Workshop);
                return;
            }
            app.Show(ScreenId.Home);
        }

        void OnContinue()
        {
            if (leaving || matAdBusy || !revealed) return;
            leaving = true;
            Sfx.Play(SfxId.Claim);
            WxBridge.Vibrate(WxBridge.Buzz.Light);
            if (firstDress)
            {
                app.OpenFirstWorkshop();
                return;
            }
            if (Application.isPlaying && app.RewardOverGame)
                StartCoroutine(FoldReward());
            else Advance();
        }

        CanvasGroup exitFade;

        IEnumerator FoldReward()
        {
            var content = hud.content;
            Vector3 scale = content.localScale;
            Vector2 origin = content.anchoredPosition;
            for (float elapsed = 0; elapsed < .21f; elapsed += Time.unscaledDeltaTime)
            {
                float t = elapsed / .21f;
                float close = Mathf.SmoothStep(0, 1, (t - .16f) / .84f);
                for (int i = 0; i < prizes.Count; i++)
                {
                    var prize = prizes[i];
                    prize.rect.anchoredPosition = Vector2.Lerp(prize.rest, Vector2.down * 239, close);
                    prize.rect.localScale = Vector3.one * (1 - close * .92f);
                }
                content.localScale = scale * (1 + .035f * Mathf.Sin(t * Mathf.PI) - .21f * close);
                content.anchoredPosition = origin + Vector2.up * (100f * close);
                exitFade.alpha = 1 - close;
                yield return null;
            }
            content.localScale = scale;
            content.anchoredPosition = origin;
            Advance();
        }

        void Advance()
        {
            if (app.GmPlay)
            {
                LevelDef done = app.PendingLevel;
                LevelDef next = done != null ? app.LevelAt(done.index + 1) : null;
                if (next == null)
                {
                    app.Notice = done != null ? "GM 第 " + done.index + " 关过了" : "GM 过关";
                    app.Show(ScreenId.Home);
                    return;
                }
                app.StartGm(next);
                return;
            }
            app.ContinueAfterClear();
        }

        void Update()
        {
            if (shareRecording)
            {
                bool canShare = revealed && !leaving && !app.GmPlay &&
                    DouyinBridge.HasRecordedVideo && DouyinBridge.RecordedDurationMs >= 3000;
                if (shareRecording.gameObject.activeSelf != canShare)
                    shareRecording.gameObject.SetActive(canShare);
            }
            float dt = Time.deltaTime;


            if (revealed && !leaving)
            {
                idle += dt;
                if (idle > .42f) hud.Show.Idle(.82f + idle);
                for (int i = 0; i < prizes.Count; i++)
                {
                    Prize prize = prizes[i];
                    if (prize.rect == null) continue;
                    if (idle > .42f) prize.rect.anchoredPosition = prize.rest + Vector2.up * (Mathf.Sin((idle - .42f) * 2.2f + i * .91f) * 7f);
                    if (prize.glow == null) continue;
                    float pulse = 0.5f + 0.5f * Mathf.Sin(idle * 2.6f);
                    if (prize.glow != null)
                        prize.glow.localScale = Vector3.one * Mathf.Lerp(0.9f, 1.08f, pulse);
                    if (prize.glowImage != null)
                    {
                        Color glow = GlowGold;
                        glow.a = Mathf.Lerp(.16f, .32f, pulse);
                        prize.glowImage.color = glow;
                    }
                }
            }

            if (rainLeft > 0f)
            {
                rainLeft -= dt;
                rainClock -= dt;
                if (rainClock <= 0f)
                {
                    rainClock = .052f;
                    SpawnRain();
                }
            }
            StepBits(dt);
        }

        // ---------- 礼花 ----------

        void Celebrate()
        {
            float x = PageRect().width * .42f;
            for (int i = 0; i < 17; i++)
            {
                Shoot(new Vector2(-x, -165), Random.Range(62f, 90f));
                Shoot(new Vector2(x, -165), Random.Range(90f, 118f));
            }
            BurstSparkles(Vector2.down * 225);
            Sfx.Play(SfxId.Confetti);
            rainLeft = 1.3f;
        }

        void Shoot(Vector2 from, float degrees)
        {
            Bit bit = Spawn(from);
            if (bit == null) return;
            float speed = Random.Range(1770f, 2650f);
            float rad = degrees * Mathf.Deg2Rad;
            bit.velocity = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * speed;
            bit.gravity = 1900f;
            bit.drag = 1.6f;
            bit.life = Random.Range(2.2f, 3f);
            bit.sway = Random.Range(20f, 60f);
        }

        void SpawnRain()
        {
            Rect area = PageRect();
            Vector2 from = new Vector2(Random.Range(-0.48f, 0.48f) * area.width, area.height * 0.5f + 40f);
            Bit bit = Spawn(from);
            if (bit == null) return;
            bit.velocity = new Vector2(Random.Range(-60f, 60f), -Random.Range(260f, 420f));
            bit.gravity = 60f;
            bit.drag = 0f;
            bit.life = 6f;
            bit.sway = Random.Range(40f, 90f);
        }

        void BurstSparkles(Vector2 center)
        {
            var star = Ui3DKits.GetSprite("stage_spark");
            Vector2 at = (Vector2)fxLayer.InverseTransformPoint(gift.TransformPoint(center));
            for (int i = 0; i < 8; i++)
            {
                Bit bit = Spawn(at, star, Random.Range(42f, 66f));
                if (bit == null) continue;
                float rad = (i / 8f) * Mathf.PI * 2f;
                bit.velocity = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * Random.Range(500f, 760f);
                bit.gravity = 0f;
                bit.drag = 3.2f;
                bit.spin = 0f;
                bit.life = 0.8f;
                bit.sway = 0f;
            }
        }

        Bit Spawn(Vector2 at, Sprite sprite = null, float size = 0f)
        {
            bool confetti = sprite == null;
            if (confetti)
            {
                sprite = paperBit;
                size = Random.Range(23f, 39f);
            }
            Bit bit = spare.Count > 0 ? spare.Pop() : null;
            if (bit == null || bit.rect == null)
            {
                Image image = UiKit.Icon(fxLayer, "Bit", sprite, new Vector2(0.5f, 0.5f), at, Vector2.one * size);
                bit = new Bit { rect = image.rectTransform, image = image };
            }
            bit.rect.gameObject.SetActive(true);
            bit.image.sprite = sprite;
            bit.image.type = Image.Type.Simple;
            bit.image.preserveAspect = !confetti;
            bit.image.color = confetti ? ConfettiColors[Random.Range(0, ConfettiColors.Length)] : Color.white;
            bit.rect.sizeDelta = new Vector2(confetti ? size * .55f : size, size);
            bit.rect.anchoredPosition = at;
            bit.rect.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            bit.rect.localScale = Vector3.one;
            bit.spin = Random.Range(-420f, 420f);
            bit.age = 0f;
            bits.Add(bit);
            return bit;
        }

        void StepBits(float dt)
        {
            float floor = -PageRect().height * 0.5f - 80f;
            for (int i = bits.Count - 1; i >= 0; i--)
            {
                Bit bit = bits[i];
                bit.age += dt;
                bit.velocity.y -= bit.gravity * dt;
                bit.velocity *= Mathf.Exp(-bit.drag * dt);
                Vector2 pos = bit.rect.anchoredPosition + bit.velocity * dt;
                pos.x += Mathf.Sin(bit.age * 3.1f + i) * bit.sway * dt;
                bit.rect.anchoredPosition = pos;
                bit.rect.Rotate(0f, 0f, bit.spin * dt);
                // 翻面感：x 方向缩放来回摆
                float flip = Mathf.Cos(bit.age * 6f + i);
                bit.rect.localScale = new Vector3(bit.sway > 0f ? Mathf.Max(0.25f, Mathf.Abs(flip)) : 1f, 1f, 1f);
                float fade = Mathf.Clamp01((bit.life - bit.age) / 0.5f);
                Color color = bit.image.color;
                color.a = fade;
                bit.image.color = color;
                if (bit.age >= bit.life || pos.y < floor)
                {
                    bit.rect.gameObject.SetActive(false);
                    bits.RemoveAt(i);
                    spare.Push(bit);
                }
            }
        }

        Rect PageRect()
        {
            var page = hud != null ? hud.transform as RectTransform : root;
            return page != null ? page.rect : new Rect(0f, 0f, 1080f, 1920f);
        }

        void ClearBits()
        {
            foreach (Bit bit in bits)
            {
                if (bit.rect == null) continue;
                bit.rect.gameObject.SetActive(false);
                spare.Push(bit);
            }
            bits.Clear();
        }

        static float EaseOutBack(float k)
        {
            k = Mathf.Clamp01(k);
            const float s = 1.55f;
            k -= 1f;
            return k * k * ((s + 1f) * k + s) + 1f;
        }
    }
}
