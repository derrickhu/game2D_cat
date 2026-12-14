using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// Phase 1 3D 休闲过关任务弹窗（贯通 L2–L1000 全 30 档里程碑）：
    /// </summary>
    public class QuestPopup : PopupView
    {
        public RectTransform content;
        public ScrollRect scroll;
        public Text progressLabel;
        public Text footerLabel;
        public Sprite rowSprite;
        public Sprite badgeSprite;
        public Sprite claimSprite;
        public Sprite doneSprite;

        const float RowW = 812f;
        const float RowH = 176f;
        const float Gap = 16f;

        readonly List<TaskCatalog.SpriteSlot> icons = new List<TaskCatalog.SpriteSlot>();

        protected override bool BuildUi3D()
        {
            var size = new Vector2(920f, 1280f);
            RectTransform b = Salon("闯关任务", size, "soft_bar_blue", "salon_quest");
            float top = size.y * .5f;

            Ui3DKits.MakeHudPill(b, "ProgressPill", new Vector2(0.5f, 0.5f),
                new Vector2(0f, top - 130f), new Vector2(406f, 72f),
                "soft_star_icon", "已通关 0 关", Ui3DKits.T2,
                out progressLabel, out _, Ink, "soft_counter");

            // 中间滚动列表视口
            var vpGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D),
                typeof(ScrollRect));
            vpGo.transform.SetParent(b, false);
            var vp = (RectTransform)vpGo.transform;
            vp.anchorMin = vp.anchorMax = new Vector2(0.5f, 0.5f);
            vp.pivot = new Vector2(0.5f, 0.5f);
            vp.sizeDelta = new Vector2(RowW + 24f, 968f);
            vp.anchoredPosition = new Vector2(0f, -26f);
            vpGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0f);

            content = UiKit.Rect(vp, "Content", new Vector2(0.5f, 1f), Vector2.zero, new Vector2(RowW + 24f, 0f));
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;

            scroll = vpGo.GetComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = vp;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.scrollSensitivity = 36f;

            // 底部柔和提示胶囊
            Image foot = Ui3DKits.MakeCreamCard(b, "Footer", new Vector2(0.5f, 0f),
                new Vector2(0f, 83f), new Vector2(780f, 68f), slotStyle: false);
            foot.enabled = false;
            footerLabel = Ui3DKits.MakeText(foot.transform, "Text", "", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(740f, 52f), Ui3DKits.T3, Ink,
                TextAnchor.MiddleCenter, withOutline: false);
            footerLabel.resizeTextForBestFit = true;
            footerLabel.resizeTextMinSize = Ui3DKits.MinFontSize;
            footerLabel.resizeTextMaxSize = Ui3DKits.T3;

            return true;
        }

        protected override void OnOpen()
        {
            Fill();
        }

        void Fill()
        {
            WardrobeService wardrobe = app.Wardrobe;
            if (progressLabel != null)
                progressLabel.text = "已通关 " + wardrobe.LevelsCleared + " 关";

            int gap = wardrobe.NextTaskGap();
            if (footerLabel != null)
            {
                if (gap < 0) footerLabel.text = "礼物都领完啦";
                else if (gap == 0) footerLabel.text = "有奖励可领取";
                else footerLabel.text = "距离下一份礼物还差 " + gap + " 关";
            }

            if (content == null) return;
            for (int i = content.childCount - 1; i >= 0; i--)
                UiKit.Discard(content.GetChild(i));

            int count = TaskCatalog.Count;
            content.sizeDelta = new Vector2(content.sizeDelta.x, 16f + count * (RowH + Gap));
            int focus = 0;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                BuildRow(i);
                if (!found && !wardrobe.TaskClaimed(i))
                {
                    focus = i;
                    found = true;
                }
            }
            if (scroll != null)
            {
                scroll.StopMovement();
                float limit = Mathf.Max(0, content.sizeDelta.y - scroll.viewport.rect.height);
                content.anchoredPosition = new Vector2(0, Mathf.Min(limit, focus * (RowH + Gap)));
            }
        }

        void BuildRow(int index)
        {
            TaskCatalog.Reward reward = TaskCatalog.Track[index];
            bool claimed = app.Wardrobe.TaskClaimed(index);
            bool ready = app.Wardrobe.CanClaimTask(index);
            int left = Mathf.Max(0, reward.level - app.Wardrobe.LevelsCleared);

            float y = -12f - RowH * 0.5f - index * (RowH + Gap);
            Image plate = Ui3DKits.MakeCreamCard(content, "Row" + index, new Vector2(0.5f, 1f),
                new Vector2(0f, y), new Vector2(RowW, RowH), slotStyle: !claimed);
            Ui3DKits.ApplySprite(plate, "atelier_card", new Vector2(RowW, RowH));
            plate.color = ready ? new Color32(255, 246, 204, 255)
                : claimed ? new Color32(234, 244, 236, 255) : Color.white;
            Ui3DKits.AddSoftShadow(plate, new Vector2(0f, -4f));
            plate.raycastTarget = true;
            RectTransform row = plate.rectTransform;

            // 左侧关卡徽章（兼容 L2–L1000 四位数）
            string badgeKey = ready ? "soft_bar_mango"
                : claimed ? "soft_bar_slate" : "soft_bar_rose";
            Image badge = UiKit.Icon(row, "Badge", null, new Vector2(0f, 0.5f),
                new Vector2(74f, 6f), new Vector2(126f, 88f));
            Ui3DKits.ApplySprite(badge, badgeKey, new Vector2(126f, 88f), null, preserveAspect: false);
            badge.raycastTarget = false;

            Ui3DKits.ResolveCandyTextStyle(badgeKey, out Color badgeStroke, out _);
            Text level = Ui3DKits.MakeText(badge.rectTransform, "Level", "第" + reward.level + "关",
                new Vector2(0.5f, 0.5f), new Vector2(0f, 4f), new Vector2(96f, 56f),
                Ui3DKits.T4, Color.white, TextAnchor.MiddleCenter, withOutline: true, outlineColor: badgeStroke);
            level.resizeTextForBestFit = true;
            level.resizeTextMinSize = Ui3DKits.MinFontSize;
            level.resizeTextMaxSize = 30;

            TaskCatalog.Icons(reward, app.Database, icons);
            int shown = Mathf.Min(3, icons.Count);
            string title = TaskCatalog.Describe(reward, app.Database);

            if (shown <= 1)
            {
                const float iconSize = 100f;
                Image icon = UiKit.Icon(row, "Icon0", shown == 1 && icons[0].item == null ? icons[0].sprite : null, new Vector2(0f, 0.5f),
                    new Vector2(204f, 6f), new Vector2(iconSize, iconSize));
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                if (shown == 1 && icons[0].item != null)
                    WardrobeStyleCatalog.BindItemIconZeroFlash(icon, icons[0].item);

                Text name = Ui3DKits.MakeText(row, "Name", title, new Vector2(0f, 0.5f),
                    new Vector2(424f, 6f), new Vector2(310f, 76f), Ui3DKits.T2, Ink,
                    TextAnchor.MiddleLeft, withOutline: false);
                name.horizontalOverflow = HorizontalWrapMode.Wrap;
                name.verticalOverflow = VerticalWrapMode.Truncate;
                name.resizeTextForBestFit = true;
                name.resizeTextMinSize = Ui3DKits.MinFontSize;
                name.resizeTextMaxSize = Ui3DKits.T2;
            }
            else
            {
                const float iconSize = 72f;
                float span = shown * iconSize + (shown - 1) * 14f;
                float origin = 380f - span * 0.5f + iconSize * 0.5f;
                for (int n = 0; n < shown; n++)
                {
                    Image icon = UiKit.Icon(row, "Icon" + n, icons[n].item == null ? icons[n].sprite : null, new Vector2(0f, 0.5f),
                        new Vector2(origin + n * (iconSize + 14f), 32f), new Vector2(iconSize, iconSize));
                    icon.preserveAspect = true;
                    icon.raycastTarget = false;
                    if (icons[n].item != null)
                        WardrobeStyleCatalog.BindItemIconZeroFlash(icon, icons[n].item);
                }
                Text name = Ui3DKits.MakeText(row, "Name", title, new Vector2(0f, 0.5f),
                    new Vector2(380f, -40f), new Vector2(452f, 52f), 24, Ink,
                    TextAnchor.MiddleCenter, withOutline: false);
                name.horizontalOverflow = HorizontalWrapMode.Wrap;
                name.verticalOverflow = VerticalWrapMode.Truncate;
                name.resizeTextForBestFit = true;
                name.resizeTextMinSize = 18;
                name.resizeTextMaxSize = 24;
            }

            // 右侧操作状态按钮
            if (claimed)
            {
                Button doneBtn = Ui3DKits.MakeJellyButton(row, "Claim", "atelier_tab_track", "已领",
                    new Vector2(1f, 0.5f), new Vector2(-104f, 6f), new Vector2(176f, 90f),
                    Ui3DKits.T3, Ink, outlineText: false, pressedScale: 1f);
                doneBtn.interactable = false;
                return;
            }
            if (ready)
            {
                int captured = index;
                Button btn = Ui3DKits.MakeJellyButton(row, "Claim", "soft_bar_lime", "领取",
                    new Vector2(1f, 0.5f), new Vector2(-104f, 6f), new Vector2(164f, 82f),
                    Ui3DKits.T2, Color.white, outlineText: true, pressedScale: 0.93f);
                Sfx.BindClick(btn, () => OnClaim(captured));
                return;
            }
            Image waitPill = Ui3DKits.MakeCreamCard(row, "WaitPill", new Vector2(1f, 0.5f),
                new Vector2(-104f, 6f), new Vector2(168f, 64f), slotStyle: false);
            Ui3DKits.ApplySprite(waitPill, "atelier_tab_track", waitPill.rectTransform.sizeDelta);
            Ui3DKits.MakeText(waitPill.transform, "Wait", "再过" + left + "关", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(154f, 46f), Ui3DKits.T4, Ink);
        }

        void OnClaim(int index)
        {
            if (!app.Wardrobe.ClaimTask(index))
            {
                Sfx.Play(SfxId.Deny);
                return;
            }
            TaskCatalog.Reward reward = TaskCatalog.Track[index];
            Analytics.QuestClaim(index, reward.level);
            FlyReward(index, reward);
            if (reward.items != null)
            {
                for (int i = 0; i < reward.items.Length; i++)
                {
                    ItemDef item = app.Database.Find(reward.items[i]);
                    if (item != null)
                        app.Wardrobe.Equip(item);
                }
            }
            changed?.Invoke();
            Fill();
        }

        void FlyReward(int index, TaskCatalog.Reward reward)
        {
            TaskCatalog.Icons(reward, app.Database, icons);
            int shown = Mathf.Min(3, icons.Count);
            if (shown == 0)
            {
                Sfx.Play(SfxId.Claim);
                return;
            }
            Transform row = content != null ? content.Find("Row" + index) : null;
            var bits = new RewardFly.Bit[shown];
            for (int n = 0; n < shown; n++)
            {
                Transform icon = row != null ? row.Find("Icon" + n) : null;
                Image iconImg = icon != null ? icon.GetComponent<Image>() : null;
                Sprite flySprite = iconImg != null && iconImg.sprite != null && iconImg.sprite != ArtPackLoader.TransparentSprite
                    ? iconImg.sprite
                    : (icons[n].item != null ? ArtPackLoader.TryGetItemIconCached(icons[n].item.id) : null) ?? icons[n].sprite;
                bits[n] = new RewardFly.Bit
                {
                    sprite = flySprite,
                    count = icons[n].count,
                    world = icon != null ? icon.position : transform.position,
                    nudge = icon != null ? 0f : (n - (shown - 1) * 0.5f) * 90f,
                };
            }
            RewardFly.Play(this, bits, app.Database);
        }
    }
}
