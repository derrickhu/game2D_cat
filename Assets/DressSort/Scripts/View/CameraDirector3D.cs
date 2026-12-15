using UnityEngine;

namespace DressSort
{
    /// <summary>
    /// 全 3D 主透视相机总导演：
    /// - 统一接管主相机在 Home / DressUp / Game 3D 舞台间的机位、俯仰角与 0.35s Cubic Ease-Out 平滑运镜；
    /// - 按屏幕宽高比自动执行水平 FOV 锁宽补偿：720x1280 (9:16) 完整展示 3~8 列衣柜架，
    ///   1170x2532 (19.5:9) 自动增高垂直视野，自然露出上方吊灯与下方地面，绝不裁切或压扁变形；
    /// - 同时支持运行态 Main Camera 与编辑器离线截图 captureCamera（自动读取 targetTexture 宽高）。
    /// </summary>
    public sealed class CameraDirector3D : MonoBehaviour
    {
        public const float DesignAspect = ScreenFit.DesignW / ScreenFit.DesignH; // 9:16 = 0.5625
        public const float GlideDuration = 0.35f;

        /// <summary>局内 3D 衣柜舞台的世界中心锚点（与原点处的精品屋舞台相距 100m，零穿插零额外 Layer）。</summary>
        public static readonly Vector3 BoardWorldOrigin = new Vector3(0f, 0f, 100f);

        /// <summary>首页/换装 3D 精品屋舞台的世界原点（大理石圆台顶面严格位于 y=0）。</summary>
        public static readonly Vector3 BoutiqueWorldOrigin = Vector3.zero;

        public struct CameraPose
        {
            public Vector3 position;
            public Quaternion rotation;
            public float refVerticalFov;
            public Color backgroundColor;
        }

        public static CameraDirector3D Instance { get; private set; }

        Camera targetCam;
        ScreenId currentScreen = ScreenId.Home;
        int boardColumns = 5;
        int boardColumnHeight = 6;
        float boardRackScaleY = 1f;
        float boardDist = 22.5f;
        float boardTotalHeight = 10.8f;
        float gameStageHorizonVpY = 0.778f;
        float gameStageTopLimitVpY = 0.922f;

        CameraPose startPose;
        CameraPose goalPose;
        float glideElapsed = 1f;
        bool hasPose;

        public Camera Camera => targetCam;
        public ScreenId CurrentScreen => currentScreen;
        public float BoardDistance => boardDist;
        public float BoardTotalHeight => boardTotalHeight;
        public float BoardRackScaleY => boardRackScaleY;

        public static CameraDirector3D Attach(Camera cam)
        {
            if (cam == null)
                cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera", typeof(Camera));
                go.tag = "MainCamera";
                cam = go.GetComponent<Camera>();
            }

            var director = cam.GetComponent<CameraDirector3D>();
            if (director == null)
                director = cam.gameObject.AddComponent<CameraDirector3D>();
            director.BindCamera(cam);
            Instance = director;
            return director;
        }

        public void BindCamera(Camera cam)
        {
            targetCam = cam;
            if (targetCam == null) return;
            targetCam.orthographic = false;
            targetCam.nearClipPlane = 0.15f;
            targetCam.farClipPlane = 140f;
            targetCam.clearFlags = CameraClearFlags.SolidColor;
            targetCam.allowHDR = false;
            targetCam.allowMSAA = true;
            if (!hasPose)
            {
                goalPose = ComputePose(currentScreen);
                startPose = goalPose;
                glideElapsed = GlideDuration;
                hasPose = true;
            }
            ApplyNow();
        }

        public void SetBoardColumns(int columns, int columnHeight)
        {
            boardColumns = Mathf.Clamp(columns, 3, 8);
            boardColumnHeight = Mathf.Clamp(columnHeight, 3, 8);
            if (currentScreen == ScreenId.Game)
            {
                goalPose = ComputePose(ScreenId.Game);
                startPose = goalPose;
                glideElapsed = GlideDuration;
                ApplyNow();
            }
        }

        public void SetGameStageWindow(float horizonVpY, float topLimitVpY)
        {
            gameStageHorizonVpY = Mathf.Clamp(horizonVpY, 0.60f, 0.84f);
            gameStageTopLimitVpY = Mathf.Clamp(topLimitVpY, gameStageHorizonVpY + 0.08f, 0.97f);
            if (currentScreen == ScreenId.Game)
            {
                goalPose = ComputeGameHeroPose();
                startPose = goalPose;
                glideElapsed = GlideDuration;
                ApplyNow();
            }
        }

        public void SetTarget(ScreenId screen, bool instant = false)
        {
            bool boutiqueGlide = !instant && Application.isPlaying && hasPose
                && ((currentScreen == ScreenId.Home && screen == ScreenId.DressUp)
                 || (currentScreen == ScreenId.DressUp && screen == ScreenId.Home));

            currentScreen = screen;
            CameraPose next = ComputePose(screen);

            if (boutiqueGlide)
            {
                startPose = SampleCurrentPose();
                goalPose = next;
                glideElapsed = 0f;
            }
            else
            {
                startPose = next;
                goalPose = next;
                glideElapsed = GlideDuration;
            }
            hasPose = true;
            ApplyNow();
        }

        CameraPose SampleCurrentPose()
        {
            if (targetCam == null) return goalPose;
            return new CameraPose
            {
                position = targetCam.transform.position,
                rotation = targetCam.transform.rotation,
                refVerticalFov = goalPose.refVerticalFov,
                backgroundColor = targetCam.backgroundColor,
            };
        }

        CameraPose ComputePose(ScreenId screen)
        {
            if (screen == ScreenId.Game)
                return ComputeGameHeroPose();
            if (screen == ScreenId.DressUp)
                return ComputeDressUpPose();
            return ComputeHomePose();
        }

        /// <summary>首页阳光法式精品屋广角展示机位：脚底精准落于针织圆形地毯中心 (vpY≈0.375)，人偶居中通透。</summary>
        CameraPose ComputeHomePose()
        {
            Vector3 pos = BoutiqueWorldOrigin + new Vector3(0f, 1.24f, -7.05f);
            Vector3 look = BoutiqueWorldOrigin + new Vector3(0f, 0.42f, 0f);
            return new CameraPose
            {
                position = pos,
                rotation = Quaternion.LookRotation((look - pos).normalized, Vector3.up),
                refVerticalFov = 26.2f,
                backgroundColor = new Color32(0xFA, 0xF0, 0xE6, 0xFF),
            };
        }

        /// <summary>局内顶部 ~23% 阳光精品屋实景小舞台机位：严格按实时衣柜顶沿与顶栏底沿动态定距，确保双分辨率 100% 精准贴合针织圆毯。</summary>
        CameraPose ComputeGameHeroPose()
        {
            const float refFov = 26.0f;
            float actualFov = ComputeCompensatedFov(refFov);
            float tanHalfV = Mathf.Tan(actualFov * 0.5f * Mathf.Deg2Rad);
            float feetVpY = gameStageHorizonVpY + 0.014f;
            float windowH = Mathf.Max(0.10f, gameStageTopLimitVpY - feetVpY);
            float dollVpH = Mathf.Clamp(windowH * 0.78f, 0.095f, 0.156f);
            float totalWorldH = 1.54f / dollVpH;
            float dist = totalWorldH / (2f * Mathf.Max(0.05f, tanHalfV));
            float lookY = -(feetVpY - 0.5f) * totalWorldH;

            Vector3 look = BoutiqueWorldOrigin + new Vector3(0f, lookY, 0f);
            Vector3 pos = BoutiqueWorldOrigin + new Vector3(0f, lookY + dist * 0.055f, -dist);
            return new CameraPose
            {
                position = pos,
                rotation = Quaternion.LookRotation((look - pos).normalized, Vector3.up),
                refVerticalFov = refFov,
                backgroundColor = new Color32(0xD6, 0xF2, 0xEE, 0xFF),
            };
        }

        /// <summary>换装间 3D 精品屋平滑推镜特写：圆台 y=0 紧贴下方 45% 抽屉上沿，人偶清晰居中。</summary>
        CameraPose ComputeDressUpPose()
        {
            Vector3 pos = BoutiqueWorldOrigin + new Vector3(0f, 0.88f, -6.55f);
            Vector3 look = BoutiqueWorldOrigin + new Vector3(0f, 0.08f, 0f);
            return new CameraPose
            {
                position = pos,
                rotation = Quaternion.LookRotation((look - pos).normalized, Vector3.up),
                refVerticalFov = 28.5f,
                backgroundColor = new Color32(0xFA, 0xEF, 0xE9, 0xFF),
            };
        }

        /// <summary>
        /// 局内 3D 精品衣柜机位（Phase 0.5 暖木精品柜）：FOV 27° + 12.5° 柔和微俯角，按 3~8 列动态定距，
        /// 保证 1.06 宽暖木衣柜稳居屏幕中上部 (v ≈ 0.35..0.85)，下方紧凑衔接 3D 手持转台、临时挂钩架与底部道具坞，0 空旷留白！
        /// </summary>
        CameraPose ComputeBoardPose()
        {
            const float refFov = 27.0f;
            const float pitchDeg = 12.5f;
            float tanHalfV = Mathf.Tan(refFov * 0.5f * Mathf.Deg2Rad);
            float tanHalfH = tanHalfV * DesignAspect;

            // 单列暖木精品柜精确宽 1.06、高 5.45 无缝平铺；列数 > 5 时温和拉伸衣柜高度保持黄金竖向占比
            const float colPitch = 1.06f;
            const float rackBaseH = 5.45f;
            float rackTotalW = boardColumns * colPitch + 0.42f;
            float minFitW = 5.35f;
            float fitW = Mathf.Max(minFitW, rackTotalW);

            // 左右留约 5.5% 透气边距，9:16 满屏不裁列并自然露出两侧暖粉丝绒窗帘
            boardDist = (fitW * 0.5f) / (tanHalfH * 0.945f);
            float halfH = boardDist * tanHalfV;
            boardTotalHeight = halfH * 2f;

            boardRackScaleY = boardColumns <= 5
                ? 1.0f
                : Mathf.Lerp(1.0f, 1.32f, (boardColumns - 5f) / 3f);
            float rackVisualH = rackBaseH * boardRackScaleY;

            // 让衣柜底边 (Y=0) 与焦糖木地台/编织地毯 (Y=-1.194) 在双分辨率下紧致平衡，0 空旷留白且稳居道具坞之上！
            float aimY = rackVisualH * 0.5f - boardTotalHeight * 0.095f;
            float pitchRad = pitchDeg * Mathf.Deg2Rad;
            Vector3 offset = new Vector3(0f, boardDist * Mathf.Sin(pitchRad), -boardDist * Mathf.Cos(pitchRad));
            Vector3 look = BoardWorldOrigin + new Vector3(0f, aimY, 0f);
            Vector3 pos = look + offset;

            return new CameraPose
            {
                position = pos,
                rotation = Quaternion.Euler(pitchDeg, 0f, 0f),
                refVerticalFov = refFov,
                backgroundColor = new Color32(0xEB, 0xD6, 0xCE, 0xFF), // 暖奶油玫瑰精品屋底色（与 board_room_ch1 无缝衔接）
            };
        }

        public float ComputeCompensatedFov(float refVerticalFov)
        {
            float aspect = CurrentAspect();
            // 全面屏 (aspect < 9:16) 锁水平 FOV 增高垂直视野；宽屏维持 refVerticalFov 防竖向裁切
            float factor = aspect < DesignAspect
                ? DesignAspect / Mathf.Max(0.36f, aspect)
                : 1.0f;
            float halfRad = Mathf.Atan(Mathf.Tan(refVerticalFov * 0.5f * Mathf.Deg2Rad) * factor);
            return Mathf.Clamp(halfRad * 2f * Mathf.Rad2Deg, 18f, 52f);
        }

        public float CurrentAspect()
        {
            if (targetCam != null && targetCam.targetTexture != null && targetCam.targetTexture.height > 0)
                return (float)targetCam.targetTexture.width / targetCam.targetTexture.height;
            return Mathf.Max(1f, Screen.width) / Mathf.Max(1f, Screen.height);
        }

        public void ApplyNow()
        {
            if (targetCam == null || !hasPose) return;

            float t = GlideDuration > 0.001f ? Mathf.Clamp01(glideElapsed / GlideDuration) : 1f;
            // Cubic Ease-Out: 1 - (1 - t)^3
            float ease = 1f - (1f - t) * (1f - t) * (1f - t);

            targetCam.orthographic = false;
            targetCam.transform.position = Vector3.Lerp(startPose.position, goalPose.position, ease);
            targetCam.transform.rotation = Quaternion.Slerp(startPose.rotation, goalPose.rotation, ease);
            float refFov = Mathf.Lerp(startPose.refVerticalFov, goalPose.refVerticalFov, ease);
            targetCam.fieldOfView = ComputeCompensatedFov(refFov);
            targetCam.backgroundColor = Color.Lerp(startPose.backgroundColor, goalPose.backgroundColor, ease);
        }

        void Update()
        {
            if (targetCam == null || !hasPose) return;
            if (glideElapsed < GlideDuration)
                glideElapsed = Mathf.Min(GlideDuration, glideElapsed + Mathf.Min(Time.unscaledDeltaTime, 0.05f));
            ApplyNow();
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }
    }
}
