using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// Phase 1 统一 3D 休闲弹窗基类：
    /// 所有子类覆盖 BuildUi3D() 直接组装高光泽暖瓷奶油 3D 面板、立体折耳标题丝带与宝石红 × 关闭钮，
    /// 自动适配 720x1280 与 1170x2532 双分辨率安全区（彻底告别旧 2D 预制体与暗紫死灰框）。
    /// 保留原有公开字段以确保编辑器 SocialPrefabBuilder 零报错兼容。
    /// </summary>
    public class PopupView : MonoBehaviour
    {
        public RectTransform board;
        public Button closeButton;
        public Image toastPlate;
        public Text toastLabel;

        protected App app;
        protected Action changed;
        protected Image headerRibbon;
        protected Text headerTitle;
        Coroutine toastRoutine;

        public static T Open<T>(string prefabName, RectTransform layer, App app, Action changed) where T : PopupView
        {
            var go = new GameObject(prefabName, typeof(RectTransform), typeof(T));
            go.transform.SetParent(layer, false);
            var rect = (RectTransform)go.transform;
            Ui3DKits.Stretch(rect);
            rect.SetAsLastSibling();

            var view = go.GetComponent<T>();
            view.app = app;
            view.changed = changed;

            if (!view.BuildUi3D())
            {
                // 兼容未迁移至 BuildUi3D 的旧预制弹窗
                if (Application.isPlaying) Destroy(go);
                else DestroyImmediate(go);

                GameObject prefab = Resources.Load<GameObject>("Prefabs/" + prefabName);
                if (prefab == null)
                {
                    Debug.LogError("[一裙又一裙] 缺少弹窗预制 Resources/Prefabs/" + prefabName);
                    return null;
                }
                go = Instantiate(prefab, layer);
                go.name = prefabName;
                rect = (RectTransform)go.transform;
                Ui3DKits.Stretch(rect);
                rect.SetAsLastSibling();
                view = go.GetComponent<T>();
                view.app = app;
                view.changed = changed;
            }

            if (view.closeButton != null)
            {
                view.closeButton.onClick.RemoveAllListeners();
                Sfx.BindClick(view.closeButton, view.Close);
            }
            if (view.toastPlate != null)
                view.toastPlate.gameObject.SetActive(false);

            view.OnOpen();
            view.PlayOpenPop();
            Sfx.Play(SfxId.Popup);
            return view;
        }

        /// <summary>子类覆盖并返回 true 即跳过旧 2D 预制，以全 3D 休闲糖果风在代码中构建。</summary>
        protected virtual bool BuildUi3D() => false;

        protected RectTransform BuildShell(string title, Vector2 boardSize, string ribbonKey)
        {
            board = Ui3DKits.MakeModalShell(transform, "Shell", title, boardSize, ribbonKey,
                out closeButton, out headerTitle, out headerRibbon, out toastPlate, out toastLabel);
            return board;
        }

        // The frame extends outside the content bounds so the list and native
        // WeChat touch anchors share the same coordinate system.
        protected RectTransform Salon(string title, Vector2 size, string bar, string art)
        {
            var mid = Vector2.one * .5f;
            var layer = UiKit.Stretch(transform, "Shell");
            var shade = layer.gameObject.AddComponent<Image>();
            shade.color = new Color32(46, 28, 26, 158);
            shade.raycastTarget = true;
            board = UiKit.Rect(layer, "Board", mid, Vector2.zero, size);
            var frame = UiKit.Icon(board, "Frame", Ui3DKits.GetSprite("salon_frame"), mid,
                new Vector2(0, -10), size + new Vector2(92, 144));
            frame.preserveAspect = false;
            Ui3DKits.AddSoftShadow(frame, new Vector2(0, -14), new Color(0.24f, 0.13f, 0.12f, 0.34f));
            var top = new Vector2(.5f, 1);
            var hero = UiKit.Icon(board, "Hero", Ui3DKits.GetSprite(art), top,
                new Vector2(0, 146), Vector2.one * 236);
            hero.raycastTarget = false;
            string ribbonKey = Ui3DKits.ResolveModalRibbonKey(bar);
            headerRibbon = UiKit.Icon(board, "Title", Ui3DKits.GetSprite(ribbonKey), top,
                new Vector2(0, -10), new Vector2(620, 192));
            headerRibbon.preserveAspect = true;
            Ui3DKits.AddSoftShadow(headerRibbon, new Vector2(0, -8), new Color(0.28f, 0.14f, 0.12f, 0.30f));
            Ui3DKits.ResolveCandyTextStyle(ribbonKey, out Color barStroke, out Color barGradBot);
            headerTitle = Ui3DKits.MakeText(headerRibbon.transform, "Caption", title, mid,
                new Vector2(0, 18), new Vector2(420, 86), 54, Color.white,
                TextAnchor.MiddleCenter, withOutline: false);
            Ui3DKits.ApplyCandyText(headerTitle, barStroke, 3.2f,
                useGradient: true, topColor: Color.white, bottomColor: barGradBot,
                bottomLip: 1.18f, shadowAlpha: 0.26f);
            closeButton = Ui3DKits.MakeJellyButton(board, "Close", "btn_close_rose", "", Vector2.one,
                new Vector2(-34, -28), Vector2.one * 96, 56, Color.white, outlineText: false);
            if (closeButton.targetGraphic is Image cImg) cImg.preserveAspect = true;
            Text closeLbl = closeButton.GetComponentInChildren<Text>();
            if (closeLbl != null) closeLbl.rectTransform.anchoredPosition = new Vector2(0f, 2f);
            Ui3DKits.AddSoftShadow(closeButton.targetGraphic, new Vector2(0, -5), new Color(0.32f, 0.14f, 0.14f, 0.30f));
            toastPlate = UiKit.Icon(layer, "Toast", Ui3DKits.GetSprite("soft_counter"), mid,
                Vector2.zero, new Vector2(740, 104));
            toastPlate.preserveAspect = false;
            toastLabel = Ui3DKits.MakeText(toastPlate.transform, "Text", "", mid,
                new Vector2(0, 2), new Vector2(680, 80), 36, Ink,
                TextAnchor.MiddleCenter, withOutline: false);
            toastLabel.resizeTextForBestFit = true;
            toastLabel.resizeTextMinSize = 24;
            toastLabel.resizeTextMaxSize = 36;
            Ui3DKits.FitBoardToSafeArea(board, size + new Vector2(70, 120), 210);
            board.anchoredPosition -= new Vector2(0, 38 * board.localScale.x);
            return board;
        }

        protected static readonly Color Ink = new Color32(78, 46, 43, 255);

        void PlayOpenPop()
        {
            if (!Application.isPlaying || board == null) return;
            StartCoroutine(OpenPopRoutine());
        }

        IEnumerator OpenPopRoutine()
        {
            Vector3 goal = board.localScale;
            float t = 0f;
            const float dur = 0.22f;
            while (t < dur && board != null)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / dur);
                float s = Ease.OutBack(k, 1.7f);
                board.localScale = goal * Mathf.Max(0.01f, s);
                yield return null;
            }
            if (board != null)
                board.localScale = goal;
        }

        protected virtual void OnOpen()
        {
        }

        public virtual void Close()
        {
            Close(true);
        }

        public void Close(bool sound)
        {
            if (sound)
                Sfx.Play(SfxId.Tap);
            if (Application.isPlaying)
                Destroy(gameObject);
            else
                DestroyImmediate(gameObject);
        }

        protected void Toast(string message)
        {
            if (toastPlate == null || toastLabel == null) return;
            toastLabel.text = message;
            toastPlate.gameObject.SetActive(true);
            toastPlate.transform.SetAsLastSibling();
            if (!Application.isPlaying) return;
            if (toastRoutine != null) StopCoroutine(toastRoutine);
            toastRoutine = StartCoroutine(HideToast());
        }

        IEnumerator HideToast()
        {
            yield return new WaitForSecondsRealtime(1.6f);
            if (toastPlate != null)
                toastPlate.gameObject.SetActive(false);
            toastRoutine = null;
        }

        /// <summary>高光泽 3D 按钮可用/已完成态切换（暖奶油/薄荷/可可色，绝不出现死灰态）。</summary>
        protected static void SetJellyState(Button button, Text label, string text, string key, bool lightText,
            bool interactable)
        {
            if (button == null) return;
            button.interactable = interactable;
            var image = button.targetGraphic as Image;
            var rt = button.transform as RectTransform;
            if (image != null && rt != null)
                Ui3DKits.ApplySprite(image, key, rt.sizeDelta, null, preserveAspect: false);
            if (label == null) return;
            label.text = text;
            label.fontStyle = FontStyle.Normal;
            label.color = lightText ? Color.white : (interactable ? Ui3DKits.Cocoa : Ui3DKits.CocoaSoft);
            Ui3DKits.StripLegacyTextEffects(label);
            var fx = label.GetComponent<CrispCandyText>();
            if (lightText)
            {
                Ui3DKits.ResolveCandyTextStyle(key, out Color st, out Color gb);
                float r = Mathf.Clamp(label.fontSize * 0.068f, 2.0f, 3.4f);
                Ui3DKits.ApplyCandyText(label, st, r,
                    useGradient: true, topColor: Color.white, bottomColor: gb,
                    bottomLip: 1.12f, shadowAlpha: 0.24f);
            }
            else if (fx != null)
            {
                fx.enabled = false;
            }
        }

        /// <summary>保留旧签名，确保任何外部/旧调用零报错。</summary>
        protected static void SetCapsule(Button button, Text label, string text, Sprite face, bool ready,
            bool interactable)
        {
            SetJellyState(button, label, text,
                ready ? Ui3DKits.Keys.BtnMint : Ui3DKits.Keys.PanelCream,
                lightText: ready, interactable: interactable);
        }
    }
}
