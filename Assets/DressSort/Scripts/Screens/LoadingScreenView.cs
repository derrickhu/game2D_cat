using System.Collections;
using Gp.PublishSdk;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    // The first scene has no gameplay canvas while the cloud save is pending.
    // This separate canvas must survive App.ClearBuiltUi and the SDK's frame-two hide.
    public sealed class LoadingScreenView : MonoBehaviour
    {
        public const int Width = 720, Height = 1280;
        public const int BarWidth = 384, BarHeight = 18, BarY = 216, TextY = 265;
        public const string Artwork = "AtelierLaunch";
        public static readonly Color Ink = new Color32(68, 44, 103, 255);
        const float EngineReady = .9f;
        static readonly Vector2 Bottom = new Vector2(.5f, 0);
        Canvas surface;
        CanvasGroup group;
        RectTransform art, slider, charm;
        Image teeth;
        Text status, percent;
        int lastPercent = -1;
        bool inspect, ready;
        float swing, swingVelocity, lastX;

        public static LoadingScreenView Open(Camera camera)
        {
            var go = new GameObject(Artwork, typeof(Canvas), typeof(CanvasGroup), typeof(GraphicRaycaster));
            var view = go.AddComponent<LoadingScreenView>();
            view.Build(camera);
            view.StartCoroutine(view.Reveal());
            return view;
        }

        void Build(Camera camera)
        {
            surface = GetComponent<Canvas>();
            surface.renderMode = camera == null ? RenderMode.ScreenSpaceOverlay : RenderMode.ScreenSpaceCamera;
            surface.worldCamera = camera;
            surface.planeDistance = .45f;
            surface.sortingOrder = 31000;
            group = GetComponent<CanvasGroup>();
            var background = UiKit.Stretch(transform, "Silk").gameObject.AddComponent<Image>();
            background.color = new Color32(227, 234, 255, 255);
            art = UiKit.Rect(transform, "Atelier", Vector2.one * .5f, Vector2.zero, new Vector2(Width, Height));
            var image = art.gameObject.AddComponent<RawImage>();
            image.texture = Resources.Load<Texture2D>(Artwork);
            image.enabled = image.texture != null;
            if (!image.enabled)
            {
                // Keep the screen legible even on devices that cannot decode the cover texture.
                UiKit.Label(art, "Title", "一裙又一裙", Vector2.one * .5f, Vector2.zero, new Vector2(500, 90), 58, Ink);
                UiKit.Label(art, "Age", "适龄提示 " + ComplianceConstants.CadpaAge8, Bottom, Vector2.up * 560,
                    new Vector2(500, 40), 24, Ink);
                UiKit.Label(art, "Health", "健康游戏忠告\n" + ComplianceConstants.HealthGameNotice, Bottom,
                    Vector2.up * 110, new Vector2(525, 84), 17, Ink);
                UiKit.Label(art, "Copyright", "著作权人：深圳幸运呱科技有限公司", Bottom,
                    Vector2.up * 56, new Vector2(525, 30), 16, Ink);
            }
            status = UiKit.Label(art, "Status", "", Bottom, new Vector2(-42, TextY), new Vector2(184, 40), 24, Ink);
            percent = UiKit.Label(art, "Progress", "", Bottom, new Vector2(84, TextY), new Vector2(90, 40), 28,
                new Color32(164, 31, 91, 255));
            percent.supportRichText = false;
            UiKit.Label(art, "Version", AppVersionInfo.Display, Bottom, Vector2.up * 27,
                new Vector2(420, 26), 15, Ink).font = UiKit.BodyFont;
            // Reveal a fixed-length strip. Stretching it would change the tooth spacing.
            teeth = UiKit.Icon(art, "ZipperTeeth", Ui3DKits.GetSprite("launch_teeth"), Bottom,
                Vector2.up * BarY, new Vector2(BarWidth, BarHeight));
            teeth.type = Image.Type.Filled;
            teeth.fillMethod = Image.FillMethod.Horizontal;
            teeth.fillOrigin = (int)Image.OriginHorizontal.Left;
            slider = UiKit.Icon(art, "Slider", Ui3DKits.GetSprite("launch_zip"), Bottom,
                Vector2.zero, Vector2.one * 40).rectTransform;
            charm = UiKit.Icon(slider, "PawCharm", Ui3DKits.GetSprite("launch_heart"),
                Vector2.one * .5f, Vector2.zero, new Vector2(44, 54)).rectTransform;
            charm.pivot = new Vector2(.5f, 48f / 54f);
            // Keep the stitched bow in front of both the teeth and the swinging pull, as in launch-zip.js.
            UiKit.Icon(art, "Bow", Ui3DKits.GetSprite("launch_bow"), Bottom,
                new Vector2(-206f, BarY), new Vector2(84f, 80f)).raycastTarget = false;
            Fit();
            SetStage(EngineReady, "正在整理衣橱");
            lastX = slider.anchoredPosition.x;
        }

        void Fit()
        {
            // Same height-based crop as the native NO_BORDER cover on portrait phones.
            Rect r = surface.pixelRect;
            if (r.height <= 0 || r.width <= 0) return;
            surface.scaleFactor = Mathf.Min(r.height / Height, r.width / 534f);
        }

        void LateUpdate()
        {
            Fit();
            // The tag trails the slider on its pivot. Only the tag moves during a cloud wait.
            float x = slider.anchoredPosition.x;
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            float target = 10f * Mathf.Sin(Time.unscaledTime * 4f);
            swingVelocity -= Mathf.Clamp(x - lastX, -15, 15) * 11f;
            lastX = x;
            swingVelocity += ((target - swing) * 126f - swingVelocity * 12f) * dt;
            swing = Mathf.Clamp(swing + swingVelocity * dt, -32f, 32f);
            charm.localRotation = Quaternion.Euler(0, 0, swing);
        }

        void SetStage(float amount, string label)
        {
            if (status.text != label) status.text = label;
            teeth.fillAmount = Mathf.Clamp01(amount);
            int value = teeth.fillAmount >= 1f ? 100 : Mathf.Min(99, Mathf.FloorToInt(teeth.fillAmount * 100f + .0001f));
            if (value != lastPercent)
            {
                percent.text = value.ToString() + "%";
                lastPercent = value;
            }
            slider.anchoredPosition = new Vector2((teeth.fillAmount - .5f) * BarWidth, BarY);
        }

        public void SceneReady() => ready = true;

        IEnumerator Reveal()
        {
            // Allow one frame of the matching Unity cover to render before releasing
            // the native one. 'yield null' also works in batch mode and on resume.
            yield return null;
            WxLoadingPage.Hide();
            while (!ready || inspect) yield return null;
            // The last seam closes only when the destination is built. Overlap the
            // motion with the existing fade instead of delaying the first interaction.
            for (float t = 0; t < .24f; t += Mathf.Min(Time.unscaledDeltaTime, .08f))
            {
                while (inspect) yield return null;
                SetStage(Mathf.SmoothStep(EngineReady, 1f, t / .14f), "衣橱准备好啦");
                group.alpha = 1 - Mathf.SmoothStep(0, 1, (t - .06f) / .18f);
                yield return null;
            }
            HideImmediate();
        }

        public void SetProgressForInspect(float amount, string phaseLabel, string fixedTip = null)
        {
            inspect = true;
            SetStage(amount, phaseLabel);
        }

        public void HideImmediate()
        {
            group.blocksRaycasts = false;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }
}
