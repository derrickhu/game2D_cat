using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// Phase 1 3D 休闲排行榜单行视图：
    /// 暖奶油 3D 立体卡 + 金/银/铜前三名徽章 + 猫耳/柔框头像 + 可可大字号昵称与关数胶囊。
    /// 保留全部公开字段，兼容 SocialPrefabBuilder 与 RankPopup。
    /// </summary>
    public class RankRowView : MonoBehaviour
    {
        public Image plate;
        public Image medal;
        public Image numberPlate;
        public Text numberLabel;
        public Image avatarPicture;
        public Text avatarInitial;
        public Text nameLabel;
        public Text tipLabel;
        public Text countLabel;
        public GameObject meStamp;

        static readonly Color GoldMedal = new Color32(0xFF, 0xB8, 0x30, 0xFF);
        static readonly Color SilverMedal = new Color32(0xB8, 0xC8, 0xDC, 0xFF);
        static readonly Color BronzeMedal = new Color32(0xDF, 0x94, 0x62, 0xFF);

        public static RankRowView Assemble(Transform parent, string name, float width = 804f, float height = 122f)
        {
            Image card = Ui3DKits.MakeCreamCard(parent, name, new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(width, height), slotStyle: true);
            Ui3DKits.AddSoftShadow(card, new Vector2(0f, -3f));
            RectTransform r = card.rectTransform;

            var view = r.gameObject.AddComponent<RankRowView>();
            view.plate = card;

            // 名次勋章（前 3 名）+ 普榜序号圆牌
            Image medalImg = UiKit.Icon(r, "Medal", Ui3DKits.GetSprite("salon_rank", true),
                new Vector2(0f, 0.5f), new Vector2(68f, 0f), new Vector2(76f, 76f));
            medalImg.preserveAspect = true;
            medalImg.raycastTarget = false;
            view.medal = medalImg;

            Image numPlate = UiKit.Icon(r, "NumPlate", UiKit.Circle, new Vector2(0f, 0.5f),
                new Vector2(68f, 0f), new Vector2(72f, 72f));
            numPlate.color = Ui3DKits.Cocoa;
            numPlate.raycastTarget = false;
            view.numberPlate = numPlate;

            view.numberLabel = Ui3DKits.MakeText(numPlate.rectTransform, "Num", "-", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(68f, 48f), Ui3DKits.T3, Color.white,
                TextAnchor.MiddleCenter, withOutline: false);
            view.numberLabel.resizeTextForBestFit = true;
            view.numberLabel.resizeTextMinSize = Ui3DKits.MinFontSize;
            view.numberLabel.resizeTextMaxSize = 30;

            // 头像框
            Image avFrame = UiKit.Icon(r, "AvatarFrame", Ui3DKits.GetSprite("lobby_tile", true),
                new Vector2(0f, 0.5f), new Vector2(168f, 0f), new Vector2(86f, 86f));
            avFrame.preserveAspect = true;
            avFrame.raycastTarget = false;

            var maskGo = new GameObject("AvatarMask", typeof(RectTransform), typeof(Image), typeof(Mask));
            maskGo.transform.SetParent(avFrame.transform, false);
            var maskRt = (RectTransform)maskGo.transform;
            maskRt.anchorMin = maskRt.anchorMax = new Vector2(0.5f, 0.5f);
            maskRt.anchoredPosition = new Vector2(0f, -4f);
            maskRt.sizeDelta = new Vector2(62f, 62f);
            var maskImg = maskGo.GetComponent<Image>();
            maskImg.sprite = UiKit.Circle;
            maskImg.color = Ui3DKits.CreamWarm;
            maskGo.GetComponent<Mask>().showMaskGraphic = true;

            view.avatarPicture = UiKit.Icon(maskRt, "Pic", null, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(64f, 64f));
            view.avatarPicture.preserveAspect = false;
            view.avatarPicture.gameObject.SetActive(false);

            view.avatarInitial = Ui3DKits.MakeText(maskRt, "Init", "我", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(56f, 48f), Ui3DKits.T2, Ui3DKits.Cocoa);

            // 玩家昵称与副提示
            view.nameLabel = Ui3DKits.MakeText(r, "Name", "裙友", new Vector2(0f, 0.5f),
                new Vector2(390f, 0f), new Vector2(320f, 50f), Ui3DKits.T2, Ui3DKits.Cocoa,
                TextAnchor.MiddleLeft);
            view.nameLabel.resizeTextForBestFit = true;
            view.nameLabel.resizeTextMinSize = Ui3DKits.MinFontSize;
            view.nameLabel.resizeTextMaxSize = Ui3DKits.T2;

            view.tipLabel = Ui3DKits.MakeText(r, "Tip", "", new Vector2(0f, 0.5f),
                new Vector2(390f, -26f), new Vector2(330f, 38f), Ui3DKits.T4, Ui3DKits.CocoaSoft,
                TextAnchor.MiddleLeft);
            view.tipLabel.gameObject.SetActive(false);

            // 右侧关数胶囊
            Image countPill = UiKit.Icon(r, "CountPill", null, new Vector2(1f, 0.5f),
                new Vector2(-106f, 0f), new Vector2(168f, 64f));
            Ui3DKits.ApplySprite(countPill, "soft_counter", new Vector2(168f, 64f), null, preserveAspect: false);
            countPill.raycastTarget = false;
            view.countLabel = Ui3DKits.MakeText(countPill.transform, "Count", "0 关", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(150f, 46f), Ui3DKits.T3, Ui3DKits.AmberWarn,
                TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CocoaOutline);

            // 「我」小印章
            Image meBadge = UiKit.Icon(r, "MeStamp", null, new Vector2(0f, .5f),
                new Vector2(575f, 0f), new Vector2(56f, 36f));
            Ui3DKits.ApplySprite(meBadge, "soft_bar_rose", new Vector2(56f, 36f), null, preserveAspect: false);
            Ui3DKits.MakeText(meBadge.transform, "MeTxt", "我", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(48f, 32f), Ui3DKits.T4, Color.white);
            meBadge.gameObject.SetActive(false);
            view.meStamp = meBadge.gameObject;

            return view;
        }

        public void Bind(RankRow r, bool pinned, Sprite[] medals, Sprite idlePlate, Sprite minePlate, Font nameFont)
        {
            bool isMeRow = pinned || r.isMe;
            if (plate != null)
            {
                string key = "atelier_card";
                Ui3DKits.ApplySprite(plate, key, plate.rectTransform.sizeDelta,
                    isMeRow ? minePlate : idlePlate, preserveAspect: false);
                plate.color = pinned ? new Color32(199, 255, 227, 255)
                    : isMeRow ? new Color32(255,210,232,255)
                    : r.rank == 1 ? new Color32(255,232,145,255)
                    : r.rank == 2 ? new Color32(216,236,255,255)
                    : r.rank == 3 ? new Color32(255,222,190,255) : Color.white;
            }

            bool podium = r.rank >= 1 && r.rank <= 3;
            if (medal != null)
            {
                medal.gameObject.SetActive(podium && r.rank == 1);
            }
            if (numberPlate != null)
            {
                numberPlate.gameObject.SetActive(!(podium && r.rank == 1));
                numberPlate.color = r.rank == 1 ? GoldMedal
                    : r.rank == 2 ? SilverMedal
                    : r.rank == 3 ? BronzeMedal
                    : new Color32(81,84,151,255);
            }
            if (numberLabel != null)
            {
                numberLabel.text = r.rank <= 0 ? "-" : r.rank.ToString();
                numberLabel.color = r.rank == 2 || r.rank == 3 ? Ui3DKits.Cocoa : Color.white;
            }

            string display = string.IsNullOrEmpty(r.displayName) ? "裙友" : r.displayName;
            if (nameLabel != null)
            {
                nameLabel.text = pinned && r.rank > 0 ? "我的排名" : Clip(display, 8);
                if (nameFont != null) nameLabel.font = nameFont;
            }
            if (avatarInitial != null)
            {
                if (nameFont != null) avatarInitial.font = nameFont;
                avatarInitial.text = FirstChar(display);
                avatarInitial.gameObject.SetActive(true);
            }
            if (avatarPicture != null)
                avatarPicture.gameObject.SetActive(false);

            bool waiting = pinned && r.rank <= 0;
            if (tipLabel != null)
            {
                tipLabel.gameObject.SetActive(waiting);
                if (waiting)
                    tipLabel.text = r.cleared > 0 ? "上榜中，稍后再看" : "通关第一关即可上榜";
            }
            if (nameLabel != null)
            {
                RectTransform nameRect = nameLabel.rectTransform;
                nameRect.anchoredPosition = new Vector2(nameRect.anchoredPosition.x, waiting ? 18f : 0f);
            }

            if (countLabel != null)
                countLabel.text = r.cleared + " 关";
            if (meStamp != null)
                meStamp.SetActive(r.isMe && !pinned);

            if (!Application.isPlaying) return;
            RankService.AvatarOf(r.avatarUrl, sprite =>
            {
                if (sprite == null || this == null || avatarPicture == null) return;
                avatarPicture.sprite = sprite;
                avatarPicture.gameObject.SetActive(true);
                if (avatarInitial != null) avatarInitial.gameObject.SetActive(false);
            });
        }

        static string Clip(string s, int max)
        {
            var info = new StringInfo(s);
            if (info.LengthInTextElements <= max) return s;
            return info.SubstringByTextElements(0, max - 1) + "…";
        }

        static string FirstChar(string s)
        {
            return new StringInfo(s).SubstringByTextElements(0, 1);
        }
    }
}
