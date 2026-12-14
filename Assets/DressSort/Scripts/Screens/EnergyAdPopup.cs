using System;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// Phase 1 3D 休闲体力恢复弹窗：
    /// 暖瓷奶油 3D 面板 + 耀金折耳标题 + 立体金色闪电徽章 + 高光泽翡翠绿视频大钮。
    /// </summary>
    public class EnergyAdPopup : PopupView
    {
        public Button watchButton;

        public Action Follow { get; set; }

        Text bodyLabel;

        protected override bool BuildUi3D()
        {
            var size = new Vector2(820f, 760f);
            RectTransform b = BuildShell("体力不够", size, Ui3DKits.Keys.BtnGold);

            // 居中立体暖奶油徽章 + 3D 金色闪电图标
            Image halo = Ui3DKits.MakeCreamCard(b, "EnergyWell", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 108f), new Vector2(216f, 216f), slotStyle: true);
            Ui3DKits.ApplySprite(halo, "lobby_slot", halo.rectTransform.sizeDelta);
            Ui3DKits.AddSoftShadow(halo, new Vector2(0f, -5f));

            Sprite boltSp = Ui3DKits.GetSpriteOr("lobby_energy",
                app != null && app.Database != null ? app.Database.iconHomeEnergy : null, out _);
            Image bolt = UiKit.Icon(halo.transform, "EnergyIcon", boltSp, new Vector2(0.5f, 0.5f),
                new Vector2(-12f, 4f), new Vector2(142f, 142f));
            bolt.preserveAspect = true;
            bolt.raycastTarget = false;
            Ui3DKits.AddSoftShadow(bolt, new Vector2(0f, -5f));

            Image plusPill = UiKit.Icon(halo.transform, "PlusBadge", null, new Vector2(1f, 0f),
                new Vector2(-24f, 34f), new Vector2(96f, 52f));
            Ui3DKits.ApplySprite(plusPill, "soft_bar_rose", new Vector2(96f, 52f), null, preserveAspect: false);
            Ui3DKits.MakeText(plusPill.transform, "Text", "+" + WardrobeService.EnergyAdReward,
                new Vector2(0.5f, 0.5f), new Vector2(0f, 3f), new Vector2(88f, 44f),
                Ui3DKits.T2, Color.white, TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.StrokeBerry);

            bodyLabel = Ui3DKits.MakeBodyText(b, "Body",
                "看完一条视频，恢复 " + WardrobeService.EnergyAdReward + " 点体力",
                new Vector2(0.5f, 0.5f), new Vector2(0f, -68f), new Vector2(700f, 64f),
                Ui3DKits.T2, Ui3DKits.Cocoa);

            watchButton = Ui3DKits.MakeJellyButton(b, "WatchBtn", "soft_bar_lime", "看视频领体力",
                new Vector2(0.5f, 0.5f), new Vector2(0f, -214f), new Vector2(520f, 114f),
                Ui3DKits.T1, Color.white, leadingIconKey: Ui3DKits.Keys.IcoAdPlay, iconSize: 54f,
                outlineText: true, pressedScale: 0.94f);
            Ui3DKits.AddSoftShadow(watchButton.targetGraphic, new Vector2(0f, -6f));
            watchButton.gameObject.AddComponent<Ui3DBreathe>();

            return true;
        }

        protected override void OnOpen()
        {
            if (watchButton != null)
            {
                watchButton.onClick.RemoveAllListeners();
                Sfx.BindClick(watchButton, OnWatch);
            }
            if (bodyLabel != null)
                bodyLabel.text = "看完一条视频，恢复 " + WardrobeService.EnergyAdReward + " 点体力";
        }

        void OnWatch()
        {
            if (watchButton != null)
                watchButton.interactable = false;
            Analytics.AdRequest("energy", WxBridge.EnergyAdUnitId);
            WxBridge.ShowRewarded(WxBridge.EnergyAdUnitId, () =>
            {
                Analytics.AdShow("energy", WxBridge.EnergyAdUnitId);
                Analytics.AdClose("energy", WxBridge.EnergyAdUnitId, true);
                app.Wardrobe.GainEnergy(WardrobeService.EnergyAdReward);
                FlyEnergy();
                changed?.Invoke();
                Action follow = Follow;
                Close(false);
                follow?.Invoke();
            }, earlyClose =>
            {
                if (earlyClose) Analytics.AdClose("energy", WxBridge.EnergyAdUnitId, false);
                else Analytics.AdError("energy", WxBridge.EnergyAdUnitId, "load_or_show_failed");
                if (watchButton != null)
                    watchButton.interactable = true;
                Sfx.Play(SfxId.Deny);
                Toast(earlyClose ? "看完视频才能恢复体力" : "广告暂未准备好");
            });
        }

        void FlyEnergy()
        {
            Sprite sprite = Ui3DKits.GetSpriteOr(Ui3DKits.Keys.IcoEnergy,
                app.Database != null ? app.Database.iconHomeEnergy : null, out _);
            Vector3 world = watchButton != null ? watchButton.transform.position : transform.position;
            RewardFly.Play(this, new[]
            {
                new RewardFly.Bit
                {
                    sprite = sprite,
                    count = WardrobeService.EnergyAdReward,
                    world = world,
                    energy = true,
                },
            }, app.Database);
        }
    }
}
