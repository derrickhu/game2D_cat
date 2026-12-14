using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 过关领奖。RewardHud 创建展示位，这里处理揭晓、试穿和材料翻倍。
    /// 直送弹出衣服；图纸是一张浅色小纸，上面铺裙子小图；材料按个数各弹一个。
    /// </summary>
    public class RewardPanel : Panel
    {
        const float PaperAspect = 607f / 782f;
        static readonly Color GlowGold = new Color(1f, 0.86f, 0.42f, 0.28f);

        static Sprite blueprintPaper;

        RewardHud hud;
        RectTransform gift;
        Image closed;
        Image rays;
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

        ItemDef reward;
        bool isBlueprint;
        bool revealed;

        class Prize
        {
            public RectTransform rect;
            public int quantity;
            public bool card;
            public Vector2 rest;
            public RectTransform glow;
            public Image glowImage;
            public RectTransform[] sparks;
            public Image[] sparkImages;
            public Text times;
            public RectTransform timesBadge;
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
            closed = hud.closed;
            rays = hud.rays;
            plate = hud.plate;
            nameLabel = hud.nameLabel;
            hintLabel = hud.hintLabel;
            takeButton = hud.takeButton;
            takeLabel = hud.takeLabel;
            continueButton = hud.continueButton;
            continueLabel = hud.continueLabel;
            fxLayer = hud.fxLayer;
            hud.Wire(OnTap, OnTake, OnContinue);
        }

        public override void OnShow()
        {
            LevelDef level = app.PendingLevel;
            reward = level != null ? level.reward : null;
            isBlueprint = reward == null && app.PendingNewPrint && level != null && level.blueprint != null;
            if (isBlueprint)
                reward = level.blueprint;
            // 直送的裙子、发型、翅膀都可立即收下并穿戴；新图纸可一键去工坊查看制作。
            canTryOn = !app.GmPlay && !isBlueprint && reward != null;
            bool canGoWorkshop = !app.GmPlay && isBlueprint && reward != null && app.Wardrobe.WorkshopOpen;
            takeLabel.text = canTryOn ? "收下并试穿" : canGoWorkshop ? "去工坊看看" : "回到首页";
            LevelDef next = app.GmPlay
                ? (level != null ? app.LevelAt(level.index + 1) : null)
                : app.NextLevel;
            continueLabel.text = next != null ? "继续第" + next.index + "关" : "回首页";
            if (exitFade == null)
                exitFade = hud.gameObject.AddComponent<CanvasGroup>();
            exitFade.alpha = 1;
            leaving = false;
            revealed = false;
            matsDoubled = false;
            matAdBusy = false;
            hud.ApplyChrome(OfferDouble);
            ClearBits();
            BuildPrizes();
            rays.color = new Color(1, 1, 1, prizes.Count > 1 ? .46f : .82f);
            ResetPose();
            sourceSlot = app.RewardOverGame ? app.PanelOf<GamePanel>(ScreenId.Game).WinGiftSlot : null;
            if (sourceSlot != null) sourceSlot.gameObject.SetActive(false);
            PrepareDoubleButton();
            if (prizes.Count == 0 || !Application.isPlaying)
            {
                ApplyReveal();
                return;
            }
            StartCoroutine(ShowRoutine());
        }

        public override void OnHide()
        {
            if (sourceSlot != null) sourceSlot.gameObject.SetActive(true);
            sourceSlot = null;
            StopAllCoroutines();
            ClearBits();
            ClearPrizes();
        }

        void ResetPose()
        {
            idle = 0f;
            rainLeft = rainClock = 0f;
            hud.ShowStars(app.PendingStars, 0);
            gift.anchoredPosition = Vector2.zero;
            gift.localScale = Vector3.one;
            gift.localRotation = Quaternion.identity;
            closed.gameObject.SetActive(true);
            closed.rectTransform.localScale = Vector3.zero;
            closed.rectTransform.localRotation = Quaternion.identity;
            hud.ribbonRoot.localScale = Vector3.zero;
            rays.gameObject.SetActive(false);
            rays.rectTransform.localScale = Vector3.zero;
            plate.localScale = Vector3.zero;
            hintLabel.text = "";
            nameLabel.text = "";
            takeButton.transform.localScale = Vector3.zero;
            takeButton.gameObject.SetActive(false);
            continueButton.transform.localScale = Vector3.zero;
            continueButton.gameObject.SetActive(false);
            if (doubleButton != null)
            {
                doubleButton.transform.localScale = Vector3.zero;
                doubleButton.gameObject.SetActive(false);
            }
            Vector2 mouth = Vector2.down * 80;
            for (int i = 0; i < prizes.Count; i++)
            {
                prizes[i].rect.gameObject.SetActive(false);
                prizes[i].rect.localScale = Vector3.one * 0.15f;
                prizes[i].rect.anchoredPosition = mouth;
            }
        }

        void OnTap()
        {
            if (revealed || prizes.Count == 0) return;
            ApplyReveal();
        }

        IEnumerator ShowRoutine()
        {
            rainLeft = .6f;
            StartCoroutine(PopIn(hud.ribbonRoot, .32f));
            bool landed = false;
            var box = closed.rectTransform;
            Vector2 start = sourceSlot != null ? (Vector2)gift.InverseTransformPoint(sourceSlot.position) : Vector2.zero;
            const float duration = .62f;
            for (float t = 0; t < duration; t += Time.deltaTime)
            {
                hud.SetBackdrop(app.RewardOverGame, Mathf.SmoothStep(0, 1, t / .16f));
                hud.ShowStars(app.PendingStars, t);
                if (!landed && t >= .21f)
                {
                    Sfx.Play(SfxId.GiftLand);
                    landed = true;
                }
                float k = t / duration;
                float lift = EaseOutBack(Mathf.Min(1, t / .32f));
                box.anchoredPosition = Vector2.LerpUnclamped(start, Vector2.zero, lift);
                float scale = Mathf.LerpUnclamped(sourceSlot != null ? .52f : 0f, 1f, lift) *
                    (1f - Mathf.SmoothStep(0, 1, (k - .79f) / .21f));
                box.localScale = Vector3.one * scale;
                box.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(5 * Mathf.PI * k) * 7f);
                yield return null;
            }
            hud.ShowStars(app.PendingStars, 1);
            closed.gameObject.SetActive(false);
            Sfx.Play(SfxId.GiftPop);
            WxBridge.Vibrate(WxBridge.Buzz.Medium);
            StartCoroutine(GrowRays());
            Celebrate();
            yield return RisePrizes();
            FinishReveal();
            StartCoroutine(PopIn(plate, .24f));
            yield return new WaitForSeconds(.09f);
            if (OfferDouble && doubleButton != null) StartCoroutine(PopIn((RectTransform)doubleButton.transform, .21f));
            StartCoroutine(PopIn((RectTransform)takeButton.transform, .22f));
            yield return new WaitForSeconds(.07f);
            yield return PopIn((RectTransform)continueButton.transform, .24f);
        }

        IEnumerator GrowRays()
        {
            rays.gameObject.SetActive(true);
            const float duration = 0.36f;
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                rays.rectTransform.localScale = Vector3.one * EaseOutBack(t / duration);
                yield return null;
            }
            rays.rectTransform.localScale = Vector3.one;
        }

        IEnumerator RisePrizes()
        {
            for (int i = 0; i < prizes.Count; i++)
                StartCoroutine(RiseOne(prizes[i], i * 0.055f));
            float wait = 0.55f + Mathf.Max(0, prizes.Count - 1) * 0.055f;
            yield return new WaitForSeconds(wait);
        }

        IEnumerator RiseOne(Prize prize, float delay)
        {
            if (delay > 0f)
                yield return new WaitForSeconds(delay);
            if (prize.rect == null) yield break;
            prize.rect.gameObject.SetActive(true);
            Vector2 from = Vector2.down * 55;
            const float duration = 0.5f;
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                float e = EaseOutBack(t / duration);
                prize.rect.anchoredPosition = Vector2.LerpUnclamped(from, prize.rest, e)
                    + Vector2.up * (Mathf.Sin(Mathf.PI * t / duration) * (prizes.Count > 1 ? 74 : 36));
                prize.rect.localScale = Vector3.one * Mathf.LerpUnclamped(0.15f, 1f, e);
                yield return null;
            }
            prize.rect.anchoredPosition = prize.rest;
            prize.rect.localScale = Vector3.one;
        }

        IEnumerator PopIn(RectTransform rect, float duration)
        {
            rect.gameObject.SetActive(true);
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                rect.localScale = Vector3.one * EaseOutBack(t / duration);
                yield return null;
            }
            rect.localScale = Vector3.one;
        }

        /// <summary>自检脚本和点击跳过：直接摆到揭开后的样子。</summary>
        public void ApplyReveal()
        {
            hud.SetBackdrop(app.RewardOverGame);
            bool stillClosed = closed != null && closed.gameObject.activeSelf;
            StopAllCoroutines();
            gift.anchoredPosition = Vector2.zero;
            gift.localScale = Vector3.one;
            gift.localRotation = Quaternion.identity;
            hud.ShowStars(app.PendingStars, 1);
            closed.gameObject.SetActive(false);
            hud.ribbonRoot.localScale = Vector3.one;
            rays.gameObject.SetActive(true);
            rays.rectTransform.localScale = Vector3.one;
            for (int i = 0; i < prizes.Count; i++)
            {
                prizes[i].rect.gameObject.SetActive(true);
                prizes[i].rect.anchoredPosition = prizes[i].rest;
                prizes[i].rect.localScale = Vector3.one;
            }
            if (Application.isPlaying && stillClosed) Celebrate();
            FinishReveal();
            plate.localScale = Vector3.one;
            if (OfferDouble && doubleButton != null)
            {
                doubleButton.gameObject.SetActive(true);
                doubleButton.transform.localScale = Vector3.one;
            }
            else if (doubleButton != null)
            {
                doubleButton.gameObject.SetActive(false);
            }
            takeButton.gameObject.SetActive(true);
            takeButton.transform.localScale = Vector3.one;
            continueButton.gameObject.SetActive(true);
            continueButton.transform.localScale = Vector3.one;
            if (stillClosed)
            {
                Sfx.Play(SfxId.GiftPop);
                WxBridge.Vibrate(WxBridge.Buzz.Medium);
            }
        }

        void FinishReveal()
        {
            if (revealed) return;
            revealed = true;
            string mats = CraftCatalog.Any(app.PendingMaterials) ? "材料已放入工坊" : "";
            if (isBlueprint && reward != null)
            {
                nameLabel.text = reward.slot == ItemSlot.Dress ? "获得新裙装图纸" : "获得图纸「" + reward.displayName + "」";
                hintLabel.text = string.IsNullOrEmpty(mats) ? "材料够了就能在工坊制作" : mats;
            }
            else if (reward != null)
            {
                if (Application.isPlaying && !app.GmPlay)
                    app.Wardrobe.Unlock(reward);
                nameLabel.text = reward.slot == ItemSlot.Dress ? "解锁新裙装" : "解锁了「" + reward.displayName + "」";
                hintLabel.text = reward.slot == ItemSlot.Wings ? "翅膀已收进衣柜" : "已经放进衣柜";
            }
            else
            {
                nameLabel.text = "获得材料";
                hintLabel.text = mats;
            }
        }

        /// <summary>直送一件衣服。图纸是浅色小纸，裙子小图铺在纸上。材料按种类合并。</summary>
        void BuildPrizes()
        {
            ClearPrizes();
            if (isBlueprint && reward != null)
                SpawnPaper(reward);
            else if (reward != null)
                SpawnPrizeForItem(reward);

            if (reward == null || isBlueprint)
                SpawnMaterials();
            LayoutPrizes();
        }

        void SpawnMaterials()
        {
            int[] mats = app.PendingMaterials;
            if (mats == null) return;
            for (int m = 0; m < mats.Length && m < CraftCatalog.MatCount; m++)
            {
                if (mats[m] > 0)
                    SpawnMaterial(CraftView.MatIcon(Db, m), mats[m]);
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

            if (Db != null && Db.rewardSparkle != null)
            {
                prize.sparks = new RectTransform[4];
                prize.sparkImages = new Image[4];
                for (int s = 0; s < 4; s++)
                {
                    Image star = UiKit.Icon(sheet, "Spark", Db.rewardSparkle, new Vector2(0.5f, 0.5f),
                        Vector2.zero, new Vector2(52f, 52f));
                    prize.sparks[s] = star.rectTransform;
                    prize.sparkImages[s] = star;
                }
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

        void SpawnMaterial(Sprite sprite, int quantity)
        {
            // 精品陈列卡座（香槟金细边暖奶油底托 + 内嵌柔影材料图标），告别空悬散落感
            RectTransform cardRt = UiKit.Rect(gift, "Prize", new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(216f, 216f));
            Image pedestal = cardRt.gameObject.AddComponent<Image>();
            pedestal.raycastTarget = false;
            Ui3DKits.ApplySprite(pedestal, "atelier_mat_slot", new Vector2(216f, 216f), null, preserveAspect: false);
            Ui3DKits.AddSoftShadow(pedestal, new Vector2(0f, -8f), new Color(0.42f, 0.22f, 0.14f, 0.26f));

            Image icon = UiKit.Icon(cardRt, "MatIcon", sprite, new Vector2(0.5f, 0.5f),
                Vector2.zero, Vector2.one * 100f);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            RectTransform iconRt = icon.rectTransform;
            iconRt.anchorMin = new Vector2(0.14f, 0.17f);
            iconRt.anchorMax = new Vector2(0.86f, 0.89f);
            iconRt.offsetMin = Vector2.zero;
            iconRt.offsetMax = Vector2.zero;
            Ui3DKits.AddSoftShadow(icon, new Vector2(0f, -5f), new Color(0.36f, 0.18f, 0.12f, 0.24f));

            prizes.Add(new Prize { rect = cardRt, quantity = quantity });
        }

        void LayoutPrizes()
        {
            int n = prizes.Count;
            if (n == 0) return;
            float paperH = n <= 1 ? 422f : n <= 3 ? 395f : n <= 6 ? 345f : 290f;
            float mat = n == 1 ? (reward != null ? 470f : 330f) : paperH * .64f;
            var widths = new float[n];
            float width = 0f;
            for (int i = 0; i < n; i++)
            {
                widths[i] = prizes[i].card ? paperH * PaperAspect : mat;
                width += widths[i];
            }
            float gap = n <= 1 ? 0f : (n <= 3 ? 28f : 18f);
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
            const float lift = 0f;
            for (int i = 0; i < n; i++)
            {
                float h = prizes[i].card ? paperH : mat;
                prizes[i].rect.sizeDelta = new Vector2(widths[i], h);
                if (prizes[i].glow != null)
                {
                    float g = h * 1.65f;
                    prizes[i].glow.sizeDelta = new Vector2(g, g);
                }
                if (prizes[i].sparks != null)
                {
                    float spark = h * 0.22f;
                    for (int s = 0; s < prizes[i].sparks.Length; s++)
                        prizes[i].sparks[s].sizeDelta = new Vector2(spark, spark);
                }
                if (prizes[i].quantity > 0)
                {
                    EnsureTimes(prizes[i]);
                    if (prizes[i].timesBadge != null)
                        prizes[i].timesBadge.localScale = Vector3.one;
                }
                float arc = n <= 1 ? 0f : Mathf.Sin((i + 0.5f) / n * Mathf.PI) * 28f;
                prizes[i].rest = new Vector2(x + widths[i] * 0.5f, lift + arc);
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

        bool OfferDouble => !matsDoubled && !app.GmPlay && CraftCatalog.Any(app.PendingMaterials);

        void PrepareDoubleButton()
        {
            if (!OfferDouble)
            {
                if (doubleButton != null)
                    doubleButton.gameObject.SetActive(false);
                return;
            }
            float y = hud.DoubleButtonY;
            if (doubleButton == null)
            {
                doubleButton = Ui3DKits.MakeJellyButton(hud.content, "DoubleMatsButton",
                    "soft_bar_mango", "看视频 材料翻倍", new Vector2(0.5f, 0.5f),
                    new Vector2(0f, y), new Vector2(616f, 138f), 44, Color.white,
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
                ((RectTransform)doubleButton.transform).anchoredPosition = new Vector2(0f, y);
            }
            doubleButton.interactable = true;
            Text caption = doubleButton.GetComponentInChildren<Text>();
            if (caption != null)
                caption.text = "看视频 材料翻倍";
            doubleButton.transform.localScale = Vector3.zero;
            doubleButton.gameObject.SetActive(false);
            doubleButton.transform.SetAsLastSibling();
        }

        void OnDoubleMaterials()
        {
            if (!OfferDouble || matAdBusy || leaving || !revealed) return;
            int[] mats = app.PendingMaterials;
            matAdBusy = true;
            doubleButton.interactable = false;
            const string scene = "reward_mats";
            Analytics.AdRequest(scene, WxBridge.RewardAdUnitId);
            WxBridge.ShowRewarded(WxBridge.RewardAdUnitId, () =>
            {
                matAdBusy = false;
                matsDoubled = true;
                hud.ApplyChrome(false);
                hud.ShowStars(app.PendingStars, 1);
                if (!app.GmPlay)
                    app.Wardrobe.AddMaterials(mats);
                Analytics.AdShow(scene, WxBridge.RewardAdUnitId);
                Analytics.AdClose(scene, WxBridge.RewardAdUnitId, true);
                if (doubleButton != null)
                    doubleButton.gameObject.SetActive(false);
                if (hintLabel != null)
                    hintLabel.text = "材料已翻倍";
                StartCoroutine(PlayDouble());
            }, earlyClose =>
            {
                matAdBusy = false;
                doubleButton.interactable = true;
                if (earlyClose) Analytics.AdClose(scene, WxBridge.RewardAdUnitId, false);
                else Analytics.AdError(scene, WxBridge.RewardAdUnitId, "load_or_show_failed");
                Sfx.Play(SfxId.Deny);
                if (hintLabel != null)
                    StartCoroutine(FlashHint(hintLabel.text, earlyClose ? "广告没看完" : "广告暂未准备好"));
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
            Text label = EnsureTimes(prize);
            label.text = "×" + (prize.quantity * 2);
            BurstSparkles(prize.rest);
            Image face = prize.rect.GetComponent<Image>();
            Color ink = face != null ? face.color : Color.white;
            float t = 0f;
            const float duration = 0.48f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                float punch = 1f + Mathf.Sin(k * Mathf.PI) * 0.24f;
                prize.rect.localScale = new Vector3(punch, punch, 1f);
                if (prize.timesBadge != null)
                {
                    float pop = EaseOutBack(Mathf.Clamp01((k - 0.08f) / 0.7f));
                    prize.timesBadge.localScale = new Vector3(pop, pop, 1f);
                    prize.timesBadge.anchoredPosition = new Vector2(0f, Mathf.Lerp(-24f, -6f, pop));
                }
                if (face != null)
                    face.color = Color.Lerp(Color.white, ink, Mathf.Clamp01((k - 0.12f) / 0.45f));
                yield return null;
            }
            prize.rect.localScale = Vector3.one;
            if (prize.timesBadge != null)
            {
                prize.timesBadge.localScale = Vector3.one;
                prize.timesBadge.anchoredPosition = new Vector2(0f, -6f);
            }
            if (face != null)
                face.color = ink;
        }

        Text EnsureTimes(Prize prize)
        {
            if (prize.times != null) return prize.times;
            float h = Mathf.Max(120f, prize.rect.sizeDelta.y);
            int size = Mathf.Clamp(Mathf.RoundToInt(h * 0.17f), 28, 36);
            float badgeW = Mathf.Clamp(h * 0.48f, 92f, 120f);
            float badgeH = Mathf.Clamp(size + 20f, 48f, 58f);

            RectTransform badgeRt = UiKit.Rect(prize.rect, "TimesBadge", new Vector2(0.5f, 0f),
                new Vector2(0f, -6f), new Vector2(badgeW, badgeH));
            badgeRt.localScale = Vector3.zero;
            Image badgeImg = badgeRt.gameObject.AddComponent<Image>();
            badgeImg.raycastTarget = false;
            Ui3DKits.ApplySprite(badgeImg, "soft_bar_rose", new Vector2(badgeW, badgeH), null, preserveAspect: false);
            Ui3DKits.AddSoftShadow(badgeImg, new Vector2(0f, -4f), new Color(0.42f, 0.14f, 0.20f, 0.30f));

            Text label = Ui3DKits.MakeText(badgeRt, "Times", "×" + prize.quantity, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 3f), new Vector2(badgeW - 14f, badgeH - 6f), size, Color.white,
                TextAnchor.MiddleCenter, withOutline: false);
            Ui3DKits.ApplyCandyText(label, Ui3DKits.StrokeBerry, 2.2f,
                useGradient: true, topColor: Color.white, bottomColor: new Color32(0xFF, 0xF1, 0xE2, 0xFF),
                bottomLip: 1.08f, shadowAlpha: 0.22f);

            prize.timesBadge = badgeRt;
            prize.times = label;
            return label;
        }

        IEnumerator FlashHint(string restore, string message)
        {
            if (hintLabel == null) yield break;
            hintLabel.text = message;
            yield return new WaitForSeconds(1.2f);
            if (hintLabel != null && !matsDoubled)
                hintLabel.text = restore;
        }

        void OnTake()
        {
            if (leaving || matAdBusy || !revealed) return;
            leaving = true;
            Sfx.Play(SfxId.Claim);
            WxBridge.Vibrate(WxBridge.Buzz.Light);
            if (canTryOn && reward != null)
            {
                app.ShowFitting(reward);
                return;
            }
            if (!app.GmPlay && isBlueprint && reward != null && app.Wardrobe.WorkshopOpen)
            {
                app.PendingPrintSlot = reward.slot;
                app.OpenPrintTab = true;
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
                app.CurrentLevel = next;
                app.Show(ScreenId.Game);
                return;
            }
            app.ContinueAfterClear();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (rays.gameObject.activeSelf)
                rays.rectTransform.Rotate(0f, 0f, -18f * dt);

            if (revealed && prizes.Count > 0)
            {
                idle += dt;
                float bob = Mathf.Sin(idle * 2.2f) * 10f;
                for (int i = 0; i < prizes.Count; i++)
                {
                    Prize prize = prizes[i];
                    if (prize.rect == null) continue;
                    prize.rect.anchoredPosition = prize.rest + new Vector2(0f, bob);
                    if (prize.glow == null && prize.sparks == null) continue;
                    float pulse = 0.5f + 0.5f * Mathf.Sin(idle * 2.6f);
                    if (prize.glow != null)
                        prize.glow.localScale = Vector3.one * Mathf.Lerp(0.9f, 1.08f, pulse);
                    if (prize.glowImage != null)
                    {
                        Color glow = GlowGold;
                        glow.a = Mathf.Lerp(.16f, .32f, pulse);
                        prize.glowImage.color = glow;
                    }
                    if (prize.sparks == null) continue;
                    float rx = prize.rect.sizeDelta.x * 0.64f;
                    float ry = prize.rect.sizeDelta.y * 0.56f;
                    for (int s = 0; s < prize.sparks.Length; s++)
                    {
                        float ang = idle * 1.15f + s * Mathf.PI * 0.5f;
                        prize.sparks[s].anchoredPosition = new Vector2(Mathf.Cos(ang) * rx, Mathf.Sin(ang) * ry);
                        float twinkle = 0.5f + 0.5f * Mathf.Sin(idle * 5.2f + s * 1.4f);
                        prize.sparks[s].localScale = Vector3.one * Mathf.Lerp(0.65f, 1.2f, twinkle);
                        if (prize.sparkImages[s] == null) continue;
                        Color ink = Color.white;
                        ink.a = Mathf.Lerp(0.35f, 1f, twinkle);
                        prize.sparkImages[s].color = ink;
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
            BurstSparkles(Vector2.zero);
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
            var star = Ui3DKits.GetSprite("soft_star_icon");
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
                sprite = UiKit.Rounded;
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
