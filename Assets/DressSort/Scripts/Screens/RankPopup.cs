using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// Phase 1 3D 休闲通关排行榜弹窗：
    /// 暖瓷奶油 3D 面板 + 耀金折耳丝带 + prop_gold_trophy_ui 英雄奖杯摆件 + 金银铜前三名高光行 + 底部个人置顶卡。
    /// 真机未授权昵称时，保留微信原生透明授权按钮叠加与隐私授权闭环。
    /// </summary>
    public class RankPopup : PopupView
    {
        public RectTransform viewport;
        public RectTransform content;
        public float authSpace = 128f;
        public RankRowView rowPrefab;
        public RankRowView mineRow;
        public float rowStep = 136f;
        public Text statusLabel;
        public Button retryButton;
        public Button authButton;
        public Sprite[] medals = new Sprite[3];
        public Sprite rowIdle;
        public Sprite rowMine;

        Font nameFont;
        RankService.Board data;
        bool failed;
        bool authWait;

        protected override bool BuildUi3D()
        {
            var size = new Vector2(920f, 1320f);
            RectTransform b = BuildShell("排行榜", size, Ui3DKits.Keys.BtnGold);
            float top = size.y * 0.5f;

            // 左上英雄 3D 奖杯摆件（优先加载 ArtCdn prop_gold_trophy_ui，回退 ico_rank）
            Ui3DKits.MakeHeroPropAccent(b, "HeroTrophy", new Vector2(0.5f, 0.5f),
                new Vector2(-334f, top - 16f), new Vector2(126f, 126f),
                "prop_gold_trophy", "props_meta", Ui3DKits.Keys.IcoRank);

            Ui3DKits.MakeText(b, "Sub", "按累计通关数排行", new Vector2(0.5f, 0.5f),
                new Vector2(0f, top - 116f), new Vector2(760f, 44f), Ui3DKits.T3, Ui3DKits.CocoaSoft);

            // 排行榜滚动视口
            var vpGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D),
                typeof(ScrollRect));
            vpGo.transform.SetParent(b, false);
            viewport = (RectTransform)vpGo.transform;
            viewport.anchorMin = new Vector2(0.5f, 0f);
            viewport.anchorMax = new Vector2(0.5f, 1f);
            viewport.pivot = new Vector2(0.5f, 0.5f);
            viewport.sizeDelta = new Vector2(828f, 0f);
            viewport.offsetMin = new Vector2(-414f, 326f);
            viewport.offsetMax = new Vector2(414f, -158f);
            vpGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0f);

            content = UiKit.Rect(viewport, "Content", new Vector2(0.5f, 1f), Vector2.zero, new Vector2(828f, 0f));
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;

            var sr = vpGo.GetComponent<ScrollRect>();
            sr.content = content;
            sr.viewport = viewport;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Elastic;
            sr.scrollSensitivity = 36f;

            rowPrefab = RankRowView.Assemble(content, "RowTemplate", 804f, 122f);
            rowPrefab.gameObject.SetActive(false);

            statusLabel = Ui3DKits.MakeText(viewport, "Status", "排行榜加载中…", new Vector2(0.5f, 0.55f),
                Vector2.zero, new Vector2(740f, 64f), Ui3DKits.T2, Ui3DKits.CocoaSoft);
            retryButton = Ui3DKits.MakeJellyButton(viewport, "Retry", Ui3DKits.Keys.BtnSky, "重新加载",
                new Vector2(0.5f, 0.42f), Vector2.zero, new Vector2(260f, 82f),
                Ui3DKits.T2, Color.white, outlineText: true, pressedScale: 0.93f);
            retryButton.gameObject.SetActive(false);

            // 底部置顶个人行
            mineRow = RankRowView.Assemble(b, "MineRow", 812f, 126f);
            var mineRt = (RectTransform)mineRow.transform;
            mineRt.anchorMin = mineRt.anchorMax = new Vector2(0.5f, 0f);
            mineRt.pivot = new Vector2(0.5f, 0.5f);
            mineRt.anchoredPosition = new Vector2(0f, 238f);

            // 底部微信头像昵称授权钮（仅真机未授权时显示）
            authButton = Ui3DKits.MakeJellyButton(b, "AuthBtn", Ui3DKits.Keys.BtnMint, "使用微信昵称头像上榜",
                new Vector2(0.5f, 0f), new Vector2(0f, 92f), new Vector2(560f, 96f),
                32, Color.white, outlineText: true, pressedScale: 0.94f);
            Ui3DKits.AddSoftShadow(authButton.targetGraphic, new Vector2(0f, -4f));

            return true;
        }

        protected override void OnOpen()
        {
            if (rowPrefab != null) rowPrefab.gameObject.SetActive(false);
            if (retryButton != null)
            {
                retryButton.onClick.RemoveAllListeners();
                Sfx.BindClick(retryButton, Reload);
            }
            bool askProfile = WxBridge.CanAskProfile && !RankService.HasProfile;
            if (authButton != null)
                authButton.gameObject.SetActive(askProfile);
            if (!askProfile && viewport != null && mineRow != null)
            {
                var mine = (RectTransform)mineRow.transform;
                mine.anchoredPosition -= new Vector2(0f, authSpace);
                viewport.offsetMin -= new Vector2(0f, authSpace);
            }
            if (askProfile && authButton != null)
            {
                authButton.onClick.RemoveAllListeners();
                Sfx.BindClick(authButton, OnAuthTap);
                WxBridge.EnsurePrivacy(null);
                StartCoroutine(PlaceWhenReady());
            }

            nameFont = UiKit.Font;
            if (Application.isPlaying)
            {
                WxBridge.SystemFont(f =>
                {
                    if (this == null || f == null || f == nameFont) return;
                    nameFont = f;
                    Fill();
                });
            }
            Reload();
        }

        void OnDestroy()
        {
            WxBridge.HideProfileButton();
        }

        void SetStatus(string text, bool retry)
        {
            if (statusLabel != null)
            {
                statusLabel.gameObject.SetActive(!string.IsNullOrEmpty(text));
                statusLabel.text = text;
            }
            if (retryButton != null)
                retryButton.gameObject.SetActive(retry);
        }

        void Reload()
        {
            data = null;
            failed = false;
            SetStatus("排行榜加载中…", false);
            FillMine(null);
            if (!Application.isPlaying) return;
            RankService.Load(app.Wardrobe.LevelsCleared, (boardData, err) =>
            {
                if (this == null) return;
                if (boardData == null)
                {
                    failed = true;
                    Debug.LogWarning("[Rank] " + err);
                    SetStatus("网络不太好，排行榜没拉下来", true);
                }
                data = boardData;
                Fill();
            });
        }

        /// <summary>编辑器截图自检用：不走网络，直接塞一份榜。</summary>
        public void ShowPreview(RankRow[] list, RankRow mine)
        {
            data = new RankService.Board { List = list, Mine = mine };
            Fill();
        }

        void Fill()
        {
            if (data == null)
            {
                if (failed) FillMine(null);
                return;
            }
            for (int i = content.childCount - 1; i >= 0; i--)
            {
                GameObject child = content.GetChild(i).gameObject;
                if (rowPrefab != null && child == rowPrefab.gameObject) continue;
                if (Application.isPlaying) Destroy(child);
                else DestroyImmediate(child);
            }
            RankRow[] list = data.List ?? new RankRow[0];
            content.sizeDelta = new Vector2(content.sizeDelta.x, list.Length * rowStep + 16f);
            for (int i = 0; i < list.Length; i++)
            {
                RankRowView row = Instantiate(rowPrefab, content);
                row.gameObject.name = "Row" + (i + 1);
                row.gameObject.SetActive(true);
                var rect = (RectTransform)row.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
                rect.pivot = new Vector2(0.5f, 1f);
                rect.anchoredPosition = new Vector2(0f, -(8f + i * rowStep));
                row.Bind(list[i], false, medals, rowIdle, rowMine, nameFont);
            }
            SetStatus(list.Length == 0 ? "还没有人上榜，快去抢第一" : "", false);
            FillMine(data.Mine);
        }

        void FillMine(RankRow mine)
        {
            if (mineRow == null) return;
            if (mine == null)
            {
                mine = new RankRow
                {
                    rank = 0,
                    cleared = app.Wardrobe.LevelsCleared,
                    displayName = RankService.HasProfile ? RankService.Nick : "我",
                    avatarUrl = RankService.Avatar,
                    isMe = true,
                };
            }
            mineRow.Bind(mine, true, medals, rowIdle, rowMine, nameFont);
        }

        void OnAuthTap()
        {
            if (WxBridge.PrivacyAgreed) return;
            WxBridge.EnsurePrivacy(null);
            StartCoroutine(PlaceWhenReady());
        }

        IEnumerator PlaceWhenReady()
        {
            if (authWait) yield break;
            authWait = true;
            if (!WxBridge.PrivacyAgreed)
            {
                bool settled = false, ok = false;
                WxBridge.EnsurePrivacy(agreed => { ok = agreed; settled = true; });
                float until = Time.realtimeSinceStartup + 20f;
                while (!settled && Time.realtimeSinceStartup < until) yield return null;
                if (!ok || this == null)
                {
                    authWait = false;
                    if (this != null) Toast("需同意隐私协议后才能用微信昵称上榜");
                    yield break;
                }
            }
            authWait = false;
            yield return null;
            if (authButton == null) yield break;
            WxBridge.ShowProfileButton(WxBridge.ScreenRect((RectTransform)authButton.transform), OnProfile);
        }

        void OnProfile(string nick, string avatar, string err)
        {
            if (this == null) return;
            if (string.IsNullOrEmpty(nick))
            {
                AuthFailed(err ?? "");
                return;
            }
            if (!RankService.SetProfile(nick, avatar))
            {
                Toast("昵称保存失败，请稍后再试");
                return;
            }
            WxBridge.HideProfileButton();
            if (authButton != null) authButton.gameObject.SetActive(false);
            Reload();
        }

        void AuthFailed(string err)
        {
            string e = err.ToLowerInvariant();
            if (e.Contains("privacy") || e.Contains("not declared") || e.StartsWith("112 "))
            {
                Toast("隐私指引未声明「用户信息」，暂时不能用昵称上榜");
                return;
            }
            if (e.Contains("deny") || e.Contains("auth"))
            {
                WxBridge.AskOpenSetting("之前拒绝过使用微信昵称和头像，去设置里打开「用户信息」后就能上榜。", ok =>
                {
                    if (this == null) return;
                    Toast(ok ? "已允许，再点一次就能上榜" : "没有打开「用户信息」，榜上会显示默认名字");
                });
                return;
            }
            Toast("没有拿到微信昵称");
        }
    }
}
