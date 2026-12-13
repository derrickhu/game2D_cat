using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// Phase 0 全 3D 休闲首页 HUD：
    /// 纯透明前景叠于 3D 精品屋舞台之上（零不透明 2D 幕布）；
    /// 顶栏严格避让微信右上胶囊（720x1280 与 1170x2532 双分辨率右侧留空 >=32%）；
    /// 左右 3+3 无框 3D 精雕悬浮大图标；底部黄金拇指区超大呼吸薄荷翡翠主 CTA + 玫瑰粉装扮 CTA + 收集进度胶囊。
    /// 完整保留 HomePanel 所需的全部公开字段与方法签名。
    /// </summary>
    public class HomeHud : MonoBehaviour
    {
        public RectTransform dollSlot;
        public Text starLabel;
        public Text energyLabel;
        public Image energyIcon;
        public Image energyFill;
        public Text progressLabel;
        public Text toastLabel;
        public Button startButton;
        public Button dressButton;
        public Button gearButton;
        public Button wipeButton;
        public Button gmButton;
        public Button energyPlus;
        public Button shareButton;
        public Text shareLabel;
        public HomeSideEntry[] sideButtons;

        // Phase 0 3D Casual HUD 扩展引用
        public Button profileButton;
        public Image starRibbon;
        public Image progressPill;
        public Image toastPill;

        static readonly string[] LeftIds = { "rank", "checkin", "circle" };
        static readonly string[] LeftNames = { "排行榜", "签到", "游戏圈" };
        static readonly string[] LeftIconKeys =
        {
            "lobby_rank", "lobby_checkin", "lobby_circle"
        };

        static readonly string[] RightIds = { "workshop", "quest", "event" };
        static readonly string[] RightNames = { "工坊", "任务", "活动" };
        static readonly string[] RightIconKeys =
        {
            "lobby_workshop", "lobby_quest", "lobby_event"
        };

        // 左右入口各自使用浅色底，末行留出猫和镜子的活动范围
        static readonly float[] SideYs = { 460f, 265f, 70f };

        const float WingOffsetX = 108f;
        const float WingIconSize = 109f;
        const float TopRowY = -62f;
        const float StagePodiumY = 0.258f;
        const float DollHeightFrac = 0.42f;
        const float PortraitAspect = 864f / 1084f;
        const float StageAspect = 1080f / 1920f;

        bool builtUi3D;
        App cachedApp;
        Image energyPlate;
        Image starIcon;

        public static HomeHud Assemble(RectTransform parent, GameDatabase db)
        {
            var go = new GameObject("HomeScreen", typeof(RectTransform), typeof(HomeHud));
            go.transform.SetParent(parent, false);
            Ui3DKits.Stretch((RectTransform)go.transform);
            var hud = go.GetComponent<HomeHud>();
            hud.BuildChildren(db);
            return hud;
        }

        void BuildChildren(GameDatabase db)
        {
            builtUi3D = true;

            // 透明立绘槽（Mode A 同步 Option B RT 贴合 3D 圆台；Mode B 直渲时完全透明无遮挡）
            dollSlot = UiKit.Rect(transform, "DollSlot", new Vector2(0.5f, 0.5f),
                Vector2.zero, Vector2.zero);
            ConfigureDefaultDollSlot();

            BuildTopBar(db);
            BuildWingIcons(db);
            BuildBottomThumbZone(db);
            BuildToast();
            EnsureGmButton();
        }

        void ConfigureDefaultDollSlot()
        {
            if (dollSlot == null) return;
            dollSlot.pivot = new Vector2(0.5f, 0f);
            dollSlot.anchorMin = new Vector2(0.14f, 0.25f);
            dollSlot.anchorMax = new Vector2(0.86f, 0.77f);
            dollSlot.offsetMin = Vector2.zero;
            dollSlot.offsetMax = Vector2.zero;
            dollSlot.anchoredPosition = Vector2.zero;
        }

        void BuildTopBar(GameDatabase db)
        {
            // 全部顶栏元素严格约束在 x ∈ [24, 728] 内（右侧 352px = 32.6% 绝对避让微信右上胶囊）
            RectTransform profileRect = UiKit.Rect(transform, "ProfileBadge", new Vector2(0f, 1f),
                new Vector2(68f, TopRowY), new Vector2(86f, 86f));
            var profileImg = profileRect.gameObject.AddComponent<Image>();
            profileImg.raycastTarget = true;
            Ui3DKits.ApplySprite(profileImg, "lobby_cat", new Vector2(86f, 86f),
                null, preserveAspect: true);
            Ui3DKits.AddSoftShadow(profileImg, new Vector2(0f, -4f));
            profileButton = profileRect.gameObject.AddComponent<Button>();
            profileButton.targetGraphic = profileImg;
            profileButton.transition = Selectable.Transition.None;
            Ui3DPressSquish.Attach(profileButton, 0.93f);

            // 糖果体力胶囊（x ∈ [126, 374]）+ 翡翠绿 "+" 按钮（x ∈ [377, 439]）
            Sprite legacyEnergyIcon = db != null ? db.iconHomeEnergy : null;
            Sprite legacyPill = db != null ? db.btnGameSteps : null;
            energyPlate = Ui3DKits.MakeHudPill(transform, "EnergyPill", new Vector2(0f, 1f),
                new Vector2(250f, TopRowY), new Vector2(248f, 80f),
                "lobby_energy", "5/5", 38,
                out energyLabel, out energyIcon, Ui3DKits.CreamLight,
                "lobby_ink", legacyPill, legacyEnergyIcon);

            Sprite legacyPlus = db != null && db.adBtn != null ? db.adBtn : (db != null ? db.craftBtnMint : null);
            energyPlus = Ui3DKits.MakeJellyButton(transform, "EnergyPlus", "lobby_lime", "+",
                new Vector2(0f, 1f), new Vector2(408f, TopRowY), new Vector2(62f, 62f),
                Ui3DKits.T1, Color.white, outlineText: true, pressedScale: 0.92f, legacyFallback: legacyPlus);

            // 星数收集丝带胶囊（x ∈ [460, 728]，右缘距屏右留足 352px 给微信胶囊）
            Sprite legacyStar = db != null ? db.iconStar : null;
            starRibbon = Ui3DKits.MakeHudPill(transform, "StarRibbon", new Vector2(0f, 1f),
                new Vector2(594f, TopRowY), new Vector2(268f, 80f),
                "lobby_star", "0", 38,
                out starLabel, out starIcon, Ui3DKits.AmberWarn,
                "lobby_ink", legacyPill, legacyStar);
        }

        void BuildWingIcons(GameDatabase db)
        {
            var sides = new List<HomeSideEntry>(6);
            for (int i = 0; i < 3; i++)
            {
                sides.Add(MakeWingEntry(LeftIds[i], LeftNames[i], LeftIconKeys[i],
                    LegacySideSprite(db, LeftIds[i]),
                    new Vector2(0f, 0.5f), new Vector2(WingOffsetX, SideYs[i])));

                sides.Add(MakeWingEntry(RightIds[i], RightNames[i], RightIconKeys[i],
                    LegacySideSprite(db, RightIds[i]),
                    new Vector2(1f, 0.5f), new Vector2(-WingOffsetX, SideYs[i])));
            }
            sideButtons = sides.ToArray();
        }

        HomeSideEntry MakeWingEntry(string id, string caption, string iconKey, Sprite legacyFallback,
            Vector2 anchor, Vector2 offset)
        {
            var size = new Vector2(164f, 180f);
            RectTransform cell = UiKit.Rect(transform, "Side_" + id, anchor, offset, size);
            var tile = cell.gameObject.AddComponent<Image>();
            Ui3DKits.ApplySprite(tile, "lobby_tile", size);
            Ui3DKits.AddSoftShadow(tile, new Vector2(0, -5), new Color(.33f,.16f,.35f,.23f));
            var btn = cell.gameObject.AddComponent<Button>();
            btn.targetGraphic = tile;
            btn.transition = Selectable.Transition.None;
            Ui3DPressSquish.Attach(btn, .91f);
            Image icon = UiKit.Icon(cell, "Icon", Ui3DKits.GetSprite(iconKey) ?? legacyFallback,
                new Vector2(.5f,.5f), new Vector2(0, 24), Vector2.one * WingIconSize);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            Text label = Ui3DKits.MakeText(cell, "Label", caption, new Vector2(.5f,.5f),
                new Vector2(0,-44), new Vector2(158,48), 34, new Color32(66, 40, 92, 255));
            return new HomeSideEntry
            {
                id = id,
                caption = caption,
                button = btn,
                icon = icon,
                label = label,
            };
        }

        void BuildBottomThumbZone(GameDatabase db)
        {
            // 主入口独占一行，下排归拢装扮与收藏进度。
            Sprite legacyStart = db != null ? db.btnHomeStart : UiKit.SpriteOf(Chip.Teal);
            startButton = Ui3DKits.MakeJellyButton(transform, "Cta_Start", "soft_bar_lime", "开始第 1 关",
                new Vector2(0.5f, 0f), new Vector2(0f, 346f), new Vector2(740f, 192f),
                40, Color.white, outlineText: true, pressedScale: 0.94f, legacyFallback: legacyStart);
            if (startButton.GetComponent<Ui3DBreathe>() == null)
                startButton.gameObject.AddComponent<Ui3DBreathe>();

            Sprite legacyDress = db != null ? db.btnHomeDress : UiKit.SpriteOf(Chip.Pink);
            dressButton = Ui3DKits.MakeJellyButton(transform, "Cta_Dress", "soft_bar_rose", "装扮",
                new Vector2(.5f, 0f), new Vector2(0, 138), new Vector2(550, 130),
                44, Color.white, pressedScale: .94f, legacyFallback: legacyDress);
            var dressText = dressButton.GetComponentInChildren<Text>().rectTransform;
            dressText.sizeDelta = new Vector2(138, 76);
            dressText.anchoredPosition = new Vector2(-107, 7);
            var hanger = UiKit.Icon(dressButton.transform, "Hanger", Ui3DKits.GetSprite("berry_hanger"),
                Vector2.one * .5f, new Vector2(-202, 8), Vector2.one * 88);
            hanger.raycastTarget = false;
            progressPill = UiKit.Icon(dressButton.transform, "ProgressPill", Ui3DKits.GetSprite("soft_counter"),
                Vector2.one * .5f, new Vector2(98, 5), new Vector2(280, 80));
            progressPill.preserveAspect = false;
            progressPill.raycastTarget = false;
            progressLabel = Ui3DKits.MakeText(progressPill.transform, "Progress", "", Vector2.one * .5f,
                new Vector2(0, 4), new Vector2(270, 58), 32, Color.white, TextAnchor.MiddleCenter);
            progressLabel.raycastTarget = false;

            // GM / 重置按钮仅开发态显示，绝不与进度胶囊重叠
            gmButton = Ui3DKits.MakeJellyButton(transform, "Btn_GM", "lobby_ink", "GM",
                new Vector2(0f, 0f), new Vector2(80f, 56f), new Vector2(116f, 56f),
                Ui3DKits.T4, Ui3DKits.CreamLight, outlineText: false, pressedScale: 0.94f);
            wipeButton = Ui3DKits.MakeJellyButton(transform, "Btn_Wipe", "lobby_ink", "重置",
                new Vector2(1f, 0f), new Vector2(-80f, 56f), new Vector2(116f, 56f),
                Ui3DKits.T4, Ui3DKits.CreamLight, outlineText: false, pressedScale: 0.94f);
        }

        void BuildToast()
        {
            toastPill = Ui3DKits.MakeCreamCard(transform, "ToastPill", new Vector2(0.5f, 0f),
                new Vector2(0f, 486f), new Vector2(640f, 68f), slotStyle: false);
            toastLabel = Ui3DKits.MakeText(toastPill.transform, "Toast", "", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(600f, 56f), Ui3DKits.T3, Ui3DKits.Cocoa,
                TextAnchor.MiddleCenter, withOutline: false);
            toastPill.gameObject.SetActive(false);
        }

        /// <summary>
        /// 兼容旧 HomeScreen.prefab 实例化与新 3D Assemble：
        /// 若检测到旧 2D 预制体结构，自动重建为全 3D 休闲 HUD，彻底杜绝旧 UI 残留。
        /// </summary>
        public void ApplyChromeLayout()
        {
            if (!builtUi3D)
            {
                RebuildFromLegacy(UiKit.Skin);
                return;
            }

            // Keep the play action close to the runway on tall devices.
            float lift = Mathf.Clamp((ScreenFit.CanvasH - ScreenFit.DesignH) * .15f, 0f, 64f);
            if (startButton) ((RectTransform)startButton.transform).anchoredPosition = new Vector2(0, 346 + lift);
            if (dressButton) ((RectTransform)dressButton.transform).anchoredPosition = new Vector2(0, 138 + lift * .65f);
            if (toastPill) toastPill.rectTransform.anchoredPosition = new Vector2(0, 486 + lift);

            HideNamed("Title");
            HideNamed("Gear");
            if (gearButton != null)
                gearButton.gameObject.SetActive(false);

            EnsureShare(UiKit.Skin);
            RefreshGm();
            SyncStarsFromApp();
        }

        void RebuildFromLegacy(GameDatabase db)
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                UiKit.Discard(child);
            }
            dollSlot = null;
            starLabel = null;
            energyLabel = null;
            energyIcon = null;
            energyFill = null;
            progressLabel = null;
            toastLabel = null;
            startButton = null;
            dressButton = null;
            gearButton = null;
            wipeButton = null;
            gmButton = null;
            energyPlus = null;
            shareButton = null;
            shareLabel = null;
            sideButtons = null;
            profileButton = null;
            starRibbon = null;
            progressPill = null;
            toastPill = null;

            BuildChildren(db);
        }

        /// <summary>
        /// 绑定人偶舞台槽位。在 3D 精品屋模式下（frame.Find("Backdrop") 不存在或已禁用）安全保持透明前景槽位，
        /// 绝不盖任何不透明 2D 幕布。
        /// </summary>
        public void BindStage(RectTransform frame)
        {
            if (dollSlot == null) return;
            if (frame == null)
            {
                ConfigureDefaultDollSlot();
                return;
            }

            Transform bgT = frame.Find("Backdrop");
            Image bgImg = bgT != null ? bgT.GetComponent<Image>() : null;
            bool legacy2DBackdropActive = bgT != null && bgT.gameObject.activeSelf && bgImg != null && bgImg.enabled;
            if (!legacy2DBackdropActive)
            {
                if (dollSlot.parent != transform)
                    dollSlot.SetParent(transform, false);
                dollSlot.SetAsFirstSibling();
                ConfigureDefaultDollSlot();
                return;
            }

            var bg = (RectTransform)bgT;
            bg.anchorMin = new Vector2(0.5f, 0.5f);
            bg.anchorMax = new Vector2(0.5f, 0.5f);
            bg.pivot = new Vector2(0.5f, 0.5f);
            bg.anchoredPosition = Vector2.zero;
            bgImg.preserveAspect = false;

            var fitter = bg.GetComponent<AspectRatioFitter>();
            if (fitter == null)
                fitter = bg.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = StageAspect;

            dollSlot.SetParent(bg, false);
            float h = DollHeightFrac;
            float w = h * PortraitAspect / StageAspect;
            dollSlot.pivot = new Vector2(0.5f, 0f);
            dollSlot.anchorMin = new Vector2(0.5f - w * 0.5f, StagePodiumY);
            dollSlot.anchorMax = new Vector2(0.5f + w * 0.5f, StagePodiumY + h);
            dollSlot.offsetMin = Vector2.zero;
            dollSlot.offsetMax = Vector2.zero;
            dollSlot.anchoredPosition = Vector2.zero;
        }

        public void Wire(UnityAction onStart, UnityAction onDress, UnityAction onEnergyPlus,
            UnityAction onWipe, UnityAction onGm, Action<string, string> onSide)
        {
            Bind(startButton, onStart);
            Bind(dressButton, onDress);
            Bind(energyPlus, onEnergyPlus);
            Bind(wipeButton, onWipe);
            Bind(gmButton, onGm);
            if (sideButtons == null) return;
            for (int i = 0; i < sideButtons.Length; i++)
            {
                HomeSideEntry entry = sideButtons[i];
                if (entry == null || entry.button == null) continue;
                string id = entry.id;
                string title = entry.Caption;
                Bind(entry.button, () => onSide?.Invoke(id, title));
            }
        }

        static void Bind(Button button, UnityAction action)
        {
            Sfx.BindClick(button, action);
        }

        public void RefreshGm() => EnsureGmButton();

        void EnsureGmButton()
        {
            bool show = WxBridge.AllowGm;
            if (wipeButton != null)
                wipeButton.gameObject.SetActive(show);
            if (gmButton != null)
                gmButton.gameObject.SetActive(show);
        }

        public void SetStartCaption(string caption)
        {
            if (startButton == null) return;
            Text label = startButton.GetComponentInChildren<Text>();
            if (label == null) return;
            string formatted = caption ?? "开始游戏";
            if (formatted.StartsWith("第", StringComparison.Ordinal) && !formatted.StartsWith("开始", StringComparison.Ordinal))
                formatted = "开始" + formatted;
            label.text = formatted;
            label.fontSize = formatted.Length > 7 ? 60 : 72;
            var outline = label.GetComponent<Outline>();
            if (outline)
            {
                outline.effectColor = new Color32(44, 99, 10, 255);
                outline.effectDistance = new Vector2(4, -4);
            }
        }

        public void SetEnergy(int current, int max)
        {
            if (energyLabel != null)
                energyLabel.text = current + "/" + max;
            SyncStarsFromApp();
        }

        public void SetStars(int stars)
        {
            if (starLabel != null)
                starLabel.text = Mathf.Max(0, stars).ToString();
        }

        void SyncStarsFromApp()
        {
            if (starLabel == null) return;
            if (cachedApp == null)
                cachedApp = GetComponentInParent<App>();
            if (cachedApp != null && cachedApp.Wardrobe != null)
                starLabel.text = cachedApp.Wardrobe.Stars.ToString();
        }

        /// <summary>分享领道具暂关；如旧预制残留该按钮直接隐藏。</summary>
        public void EnsureShare(GameDatabase db)
        {
            if (shareButton == null)
            {
                Transform existing = transform.Find("Btn_分享得道具");
                if (existing != null)
                    shareButton = existing.GetComponent<Button>();
            }
            if (shareButton != null)
                shareButton.gameObject.SetActive(false);
        }

        public void SetSideBadge(string id, bool showDot, string countText = null)
        {
            if (sideButtons == null) return;
            for (int i = 0; i < sideButtons.Length; i++)
            {
                HomeSideEntry entry = sideButtons[i];
                if (entry == null || entry.id != id || entry.button == null) continue;
                Ui3DKits.ApplyBadge(entry.button.transform, showDot, countText, new Vector2(string.IsNullOrEmpty(countText) ? 63f : 44f, 70f));
            }
        }

        public void SetDressBadge(bool showDot)
        {
            if (dressButton == null) return;
            Ui3DKits.ApplyBadge(dressButton.transform, showDot, null, new Vector2(240f, 47f));
        }

        public void ShowToast(string message)
        {
            if (toastLabel == null) return;
            bool show = !string.IsNullOrEmpty(message);
            toastLabel.text = message ?? "";
            if (toastPill != null)
            {
                toastPill.gameObject.SetActive(show);
                if (show) toastPill.transform.SetAsLastSibling();
            }
            else
            {
                toastLabel.gameObject.SetActive(show);
            }
        }

        void HideNamed(string child)
        {
            Transform found = transform.Find(child);
            if (found != null)
                found.gameObject.SetActive(false);
        }

        static Sprite LegacySideSprite(GameDatabase db, string id)
        {
            if (db == null) return null;
            switch (id)
            {
                case "circle": return db.iconHomeCircle;
                case "rank": return db.iconHomeRank;
                case "checkin": return db.iconHomeCheckin;
                case "workshop": return db.iconHomeWorkshop;
                case "quest": return db.iconHomeQuest;
                case "event": return db.iconHomeEvent;
                default: return null;
            }
        }
    }

    [Serializable]
    public class HomeSideEntry
    {
        public string id;
        public string caption;
        public Button button;
        public Image icon;
        public Text label;

        public string Caption => !string.IsNullOrEmpty(caption) ? caption
            : label != null ? label.text : "";
    }
}
