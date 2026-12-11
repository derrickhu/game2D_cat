using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 微信竖屏适配。设计稿按 1080×1920（9:16），Game 窗口和真机预览用 720×1280，
    /// 全面屏 (1170×2532) 按宽匹配（Width-First），多出来的高度用于安全区与 3D 场景上下自然延展。
    /// 已解除正交相机锁定：主相机统一为透视 3D，由 CameraDirector3D 控制机位与水平锁宽 FOV 补偿。
    /// </summary>
    public static class ScreenFit
    {
        public const float DesignW = 1080f;
        public const float DesignH = 1920f;
        public const int PreviewW = 720;
        public const int PreviewH = 1280;

        public static float TopPad { get; private set; }
        public static float BottomPad { get; private set; }
        public static float CanvasW { get; private set; } = DesignW;
        public static float CanvasH { get; private set; } = DesignH;

        public static void Apply(Camera cam, Canvas canvas)
        {
            // 离线双分辨率截图时，优先读取 captureCamera.targetTexture 的真实宽高！
            bool offscreen = cam != null && cam.targetTexture != null && cam.targetTexture.width > 0 && cam.targetTexture.height > 0;
            float w = offscreen ? cam.targetTexture.width : Mathf.Max(1, Screen.width);
            float h = offscreen ? cam.targetTexture.height : Mathf.Max(1, Screen.height);
            float aspect = w / h;

            if (cam != null)
            {
                cam.orthographic = false;
                cam.clearFlags = CameraClearFlags.SolidColor;
                if (CameraDirector3D.Instance == null || CameraDirector3D.Instance.Camera != cam)
                    cam.backgroundColor = new Color32(0xFA, 0xF0, 0xE6, 0xFF);
            }

            if (canvas != null)
            {
                var scaler = canvas.GetComponent<CanvasScaler>();
                if (scaler != null)
                {
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(DesignW, DesignH);
                    scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                    // 竖屏严格 Width-First 锁宽；横屏编辑器按高匹配防止整页压扁
                    scaler.matchWidthOrHeight = aspect < 0.7f ? 0f : 1f;
                }
            }

            float scale = canvas != null && canvas.scaleFactor > 0.01f
                ? canvas.scaleFactor
                : (aspect < 0.7f ? w / DesignW : h / DesignH);
            if (offscreen)
                scale = aspect < 0.7f ? w / DesignW : h / DesignH;
            CanvasW = w / Mathf.Max(0.01f, scale);
            CanvasH = h / Mathf.Max(0.01f, scale);

            if (offscreen)
            {
                // 离线双分辨率验收：1170x2532 (19.5:9) 模拟真机刘海+微信胶囊与 Home Indicator 安全区
                bool tall = (h / w) > 1.95f;
                TopPad = tall ? 112f : 24f;
                BottomPad = tall ? 64f : 16f;
            }
            else
            {
                Rect sa = Screen.safeArea;
                TopPad = (h - sa.yMax) / Mathf.Max(0.01f, scale);
                BottomPad = sa.yMin / Mathf.Max(0.01f, scale);

                Vector2 inset = WxBridge.SafeInsetFrac();
                if (inset.x >= 0f) TopPad = Mathf.Max(TopPad, inset.x * CanvasH);
                if (inset.y >= 0f) BottomPad = Mathf.Max(BottomPad, inset.y * CanvasH);

                bool tall = (h / w) > 1.95f;
                if (TopPad < (tall ? 96f : 24f)) TopPad = tall ? 96f : 24f;
                if (BottomPad < (tall ? 54f : 16f)) BottomPad = tall ? 54f : 16f;

                float capsule = WxBridge.CapsuleBottomFrac();
                if (capsule > 0f) TopPad = Mathf.Max(TopPad, capsule * CanvasH + 12f);
            }
        }

        public static void ApplySafeArea(RectTransform safe)
        {
            if (safe == null) return;
            safe.offsetMin = new Vector2(0f, BottomPad);
            safe.offsetMax = new Vector2(0f, -TopPad);
        }
    }
}
