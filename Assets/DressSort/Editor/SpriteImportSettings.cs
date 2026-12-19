using System;
using System.IO;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

namespace DressSort.EditorTools
{
    /// <summary>
    /// UI 精灵自动导入管线：
    /// 1. 保留旧 Art/、Resources/HomeUi/、Resources/Pack/ 精灵与九宫格配置；
    /// 2. 对 Phase 0 新建的 AtlasSources/Ui3D/（严格位于 Resources 之外！）强制执行
    ///    Uncompressed（关闭平台压缩覆盖）、mipmap=false、安全九宫格默认边距，
    ///    杜绝 SpritePackingUtilities.cpp:509 压缩源图异常及 ASTC→ASTC 二次有损压缩；
    /// 3. 自动维护 Resources/Atlases/Ui3DCore.spriteatlas（绑定 AtlasSources/Ui3D 目录 +
    ///    严格锁定 WeixinMiniGame ASTC_4x4 Q100），杜绝散图与图集双份打进 data.bin！
    /// </summary>
    public class SpriteImportSettings : AssetPostprocessor
    {
        const string ArtRoot = "Assets/DressSort/Art/";
        const string HomeRes = "Assets/DressSort/Resources/HomeUi/";
        const string PackRes = "Assets/DressSort/Resources/Pack/";
        public const string Ui3DSourcesRoot = "Assets/DressSort/AtlasSources/Ui3D/";
        public const string Ui3DSourcesDir = "Assets/DressSort/AtlasSources/Ui3D";
        public const string Ui3DAtlasPath = "Assets/DressSort/Resources/Atlases/Ui3DCore.spriteatlas";
        static bool s_ensuringAtlas;

        void OnPreprocessTexture()
        {
            if (assetPath == "Assets/DressSort/Resources/WardrobeIcons.png" || assetPath == "Assets/DressSort/Resources/AtelierLaunch.jpg")
            {
                var atlas = (TextureImporter)assetImporter;
                atlas.textureType = TextureImporterType.Default;
                if (assetPath == "Assets/DressSort/Resources/AtelierLaunch.jpg") atlas.npotScale = TextureImporterNPOTScale.None;
                atlas.mipmapEnabled = false;
                atlas.alphaIsTransparency = true;
                atlas.isReadable = false;
                atlas.filterMode = FilterMode.Bilinear;
                atlas.wrapMode = TextureWrapMode.Clamp;
                atlas.maxTextureSize = 2048;
                var wx = atlas.GetPlatformTextureSettings("WeixinMiniGame");
                wx.overridden = true;
                wx.maxTextureSize = atlas.maxTextureSize;
                wx.format = TextureImporterFormat.ASTC_4x4;
                wx.compressionQuality = 100;
                atlas.SetPlatformTextureSettings(wx);
                return;
            }
            bool isUi3D = assetPath.StartsWith(Ui3DSourcesRoot, StringComparison.Ordinal);
            bool packRes = assetPath.StartsWith(PackRes, StringComparison.Ordinal);
            if (!isUi3D && !assetPath.StartsWith(ArtRoot, StringComparison.Ordinal)
                && !assetPath.StartsWith(HomeRes, StringComparison.Ordinal) && !packRes)
                return;

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.spritePixelsPerUnit = 100f;
            var texSettings = new TextureImporterSettings();
            importer.ReadTextureSettings(texSettings);
            texSettings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(texSettings);

            if (isUi3D)
            {
                importer.maxTextureSize = 1024;
                // 源 PNG 严格位于 Resources 之外，不单独打进 data.bin；必须 Uncompressed + 关闭平台压缩覆盖，
                // 仅由打包后的 Resources/Atlases/Ui3DCore.spriteatlas 统一输出 WeixinMiniGame ASTC_4x4 Q100。
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                ApplyUi3DDefaultSliceBorder(importer, assetPath);
                ClearWeixinCompressionOverride(importer);
                return;
            }

            bool chrome = assetPath.Contains("/Art/Ui/") || packRes;
            bool sceneBg = assetPath.Contains("/Art/Ui/Bgs/")
                || (packRes && assetPath.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
                || assetPath.Contains("/Art/Ui/Workshop/bg_")
                || assetPath.Contains("/Art/Ui/Reward/bg_")
                || assetPath.Contains("/Art/Loading/")
                || assetPath.EndsWith("/bg.png", StringComparison.OrdinalIgnoreCase);
            // 背景长边收到 1024，贴图体积大约变成原来的四分之一。
            importer.maxTextureSize = sceneBg ? 1024
                : chrome ? 1024
                : 512;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;

            if (assetPath == PackRes + "lane.png")
                importer.spriteBorder = new Vector4(60f, 60f, 60f, 60f);
            else if (assetPath.EndsWith("/Game/dust_cover.png"))
                importer.spriteBorder = new Vector4(60f, 44f, 60f, 84f);
            else if (assetPath.Contains("/Art/Ui/btn_"))
                importer.spriteBorder = new Vector4(160f, 80f, 160f, 80f);
            else if (assetPath.Contains("/Art/Ui/card"))
                importer.spriteBorder = new Vector4(56f, 56f, 56f, 56f);
            else if (assetPath.Contains("/Art/Ui/lane"))
                importer.spriteBorder = new Vector4(48f, 96f, 48f, 96f);
            else if (assetPath.EndsWith("/Social/social_board.png"))
                importer.spriteBorder = new Vector4(120f, 170f, 120f, 165f);
            else if (assetPath.Contains("/Social/board_"))
                importer.spriteBorder = new Vector4(145f, 190f, 145f, 155f);
            else if (assetPath.EndsWith("/Social/rank_row.png"))
                importer.spriteBorder = new Vector4(56f, 96f, 56f, 86f);
            else if (assetPath.EndsWith("/Social/rank_row_mine.png"))
                importer.spriteBorder = new Vector4(70f, 105f, 70f, 95f);
            else if (assetPath.EndsWith("/Social/day7_idle.png"))
                importer.spriteBorder = new Vector4(56f, 100f, 56f, 92f);
            else if (assetPath.EndsWith("/Social/day7_today.png"))
                importer.spriteBorder = new Vector4(64f, 104f, 64f, 98f);
            else if (assetPath.Contains("/Social/btn_"))
                importer.spriteBorder = new Vector4(72f, 70f, 72f, 64f);
            else if (assetPath.EndsWith("/DressUp/tab_track.png"))
                importer.spriteBorder = new Vector4(94f, 94f, 94f, 94f);
            else if (assetPath.EndsWith("/DressUp/btn_save.png"))
                importer.spriteBorder = new Vector4(92f, 92f, 92f, 92f);
            else if (assetPath.EndsWith("/Reward/btn_gold.png") || assetPath.EndsWith("/Workshop/btn_mint.png"))
                importer.spriteBorder = new Vector4(130f, 120f, 130f, 120f);
            else if (assetPath.EndsWith("/Workshop/tab_on.png") || assetPath.EndsWith("/Workshop/tab_off.png"))
                importer.spriteBorder = new Vector4(140f, 90f, 140f, 110f);
            else if (assetPath.EndsWith("/Reward/plate.png"))
                importer.spriteBorder = new Vector4(120f, 115f, 120f, 115f);
            else if (assetPath.EndsWith("/DressUp/btn_peach.png") || assetPath.EndsWith("/DressUp/btn_cream.png"))
                importer.spriteBorder = new Vector4(165f, 150f, 165f, 150f);
        }

        static void ApplyUi3DDefaultSliceBorder(TextureImporter importer, string path)
        {
            string file = Path.GetFileNameWithoutExtension(path);
            // Scheme A (Sunlit Peach-Cream & Mint Atelier) pixel-exact 9-slice borders
            if (file == "berry_well" || file == "berry_well_lavender")
            {
                // 560x760 高体积感 3D 橡木圆角立体衣柜（法式正蓝 / 纯净浅紫蓝）：木框+斜切内壁+双木腿严锁四角
                importer.spriteBorder = new Vector4(94f, 147f, 94f, 98f);
                return;
            }
            if (file == "lane_groove")
            {
                // 160x320 3D 凹槽竖列底槽（9-Slice 全向等比拉伸）
                importer.spriteBorder = new Vector4(44f, 44f, 44f, 44f);
                return;
            }
            if (file == "atelier_rail")
            {
                // 608 × 72 蜂蜜黄衣杆。两端整颗圆珠和接缝保留原比例。
                importer.spriteBorder = new Vector4(86f, 0f, 86f, 0f);
                return;
            }
            if (file == "sunlit_level_plaque" || file == "soft_counter")
            {
                // 360x112 冷白瓷 3D 磨砂瓷顶栏胶囊（水平 3-Slice 完美等比）
                importer.spriteBorder = new Vector4(62f, 0f, 62f, 0f);
                return;
            }
            if (file == "hud_currency_tray")
            {
                // 448x128 冷白瓷 3D 磨砂瓷货币栏（水平 3-Slice 完美等比）
                importer.spriteBorder = new Vector4(72f, 0f, 72f, 0f);
                return;
            }
            if (file == "soft_bar_lime" || file == "lobby_lime"
                || file == "soft_bar_rose" || file == "lobby_pink"
                || file == "soft_bar_blue" || file == "lobby_blue"
                || file == "soft_bar_mango" || file == "soft_bar_slate")
            {
                // 448x148 纯正色相 3D 磨砂瓷糖果按钮（水平 3-Slice 完美等比）
                importer.spriteBorder = new Vector4(86f, 0f, 86f, 0f);
                return;
            }
            if (file == "hero_btn_emerald" || file == "hero_btn_rose"
                || file == "btn_plus_emerald" || file == "btn_close_rose" || file == "soft_blue"
                || file == "modal_ribbon_rose" || file == "modal_ribbon_aqua" || file == "modal_ribbon_gold"
                || file == "fx_vfx_beam" || file == "fx_vfx_starburst" || file == "fx_vfx_trail" || file == "fx_vfx_puff"
                || file == "cloud_sky" || file == "cloud_kitten"
                || file == "lane_chevron"
                || file == "booster_base_emerald" || file == "booster_base_blue" || file == "booster_base_purple"
                || file == "wardrobe_hanger" || file == "wipe_quilt_tile" || file == "sunlit_hook_card")
            {
                // Bespoke Tier-1 sculpted art & optical VFX pieces — render simple without 9-slice distortion
                importer.spriteBorder = Vector4.zero;
                return;
            }
            if (file == "low_steps_glow")
            {
                // 256x256 9-Slice 内沿低步数红光呼吸告警框
                importer.spriteBorder = new Vector4(56f, 56f, 56f, 56f);
                return;
            }
            if (file == "lobby_ink")
            {
                importer.spriteBorder = new Vector4(80f, 44f, 80f, 44f);
                return;
            }
            if (file == "sunlit_wing_pill")
            {
                // 256x84 纯正深海皇家蓝 3D 磨砂瓷标签（水平 3-Slice 完美等比）
                importer.spriteBorder = new Vector4(46f, 0f, 46f, 0f);
                return;
            }
            if (file == "salon_frame")
            {
                importer.spriteBorder = new Vector4(130, 172, 130, 172);
                return;
            }
            if (file == "lobby_panel" || file == "lobby_slot")
            {
                importer.spriteBorder = new Vector4(52, 52, 52, 52);
                return;
            }
            if (file == "atelier_board")
            {
                importer.spriteBorder = new Vector4(64, 64, 64, 64);
                return;
            }
            if (file == "atelier_card")
            {
                importer.spriteBorder = new Vector4(52, 52, 52, 52);
                return;
            }
            if (file == "atelier_niche")
            {
                importer.spriteBorder = new Vector4(44, 44, 44, 44);
                return;
            }
            if (file == "atelier_tab_track")
            {
                importer.spriteBorder = new Vector4(56, 36, 56, 36);
                return;
            }
            if (file == "atelier_chip_ok" || file == "atelier_chip_need")
            {
                importer.spriteBorder = new Vector4(32, 22, 32, 22);
                return;
            }
            if (file == "atelier_mat_slot")
            {
                importer.spriteBorder = new Vector4(34, 34, 34, 34);
                return;
            }
            if (file == "atelier_header_plaque")
            {
                importer.spriteBorder = new Vector4(64, 40, 64, 40);
                return;
            }
            if (file == "atelier_badge_owned" || file == "atelier_badge_ready")
            {
                importer.spriteBorder = new Vector4(30, 20, 30, 20);
                return;
            }
            if (file == "atelier_cover")
            {
                // 256 × 480，圆领、蝴蝶结与底部包边保持原比例，只延长拉链。
                importer.spriteBorder = new Vector4(0, 84, 0, 144);
                return;
            }
            if (file == "stage_key")
            {
                importer.spriteBorder = new Vector4(92f, 118f, 92f, 88f);
                return;
            }
            if (file == "stage_inset")
            {
                importer.spriteBorder = new Vector4(80f, 80f, 80f, 80f);
                return;
            }
            if (file.StartsWith("btn_", StringComparison.Ordinal))
            {
                // 448x192 3D candy jelly pills (exact borders synced with ui-3d-artist #24)
                importer.spriteBorder = new Vector4(108f, 60f, 108f, 56f);
                return;
            }
            if (file == "pill_hud")
            {
                // 448x160 HUD status capsule
                importer.spriteBorder = new Vector4(96f, 48f, 96f, 48f);
                return;
            }
            if (file == "panel_cream" || file == "card_slot")
            {
                // 384x384 3D cream frame & booster cushion slot
                importer.spriteBorder = new Vector4(96f, 104f, 96f, 96f);
                return;
            }
            // All ico_*.png icons stay Simple (no 9-slice)
            if (file.StartsWith("ico_", StringComparison.Ordinal))
                importer.spriteBorder = Vector4.zero;
        }

        static void ClearWeixinCompressionOverride(TextureImporter importer)
        {
            var wx = importer.GetPlatformTextureSettings("WeixinMiniGame");
            wx.overridden = false;
            wx.textureCompression = TextureImporterCompression.Uncompressed;
            wx.format = TextureImporterFormat.Automatic;
            importer.SetPlatformTextureSettings(wx);
        }

        static void OnPostprocessAllAssets(
            string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
        {
            if (s_ensuringAtlas) return;
            bool touchedUi3D = false;
            foreach (string p in importedAssets)
            {
                if (p.StartsWith(Ui3DSourcesRoot, StringComparison.Ordinal) || p == Ui3DAtlasPath)
                {
                    touchedUi3D = true;
                    break;
                }
            }
            if (touchedUi3D)
                EditorApplication.delayCall += EnsureUi3DCoreAtlas;
        }

        [InitializeOnLoadMethod]
        static void AutoEnsureUi3DAtlas()
        {
            EditorApplication.delayCall += EnsureUi3DCoreAtlas;
        }

        [MenuItem("一裙又一裙/3D 纸娃娃 PoC/重建并校验 Ui3DCore 图集 (ASTC 4x4)", priority = 45)]
        public static void EnsureUi3DCoreAtlas()
        {
            if (s_ensuringAtlas) return;
            s_ensuringAtlas = true;
            try
            {
                if (EditorSettings.spritePackerMode != SpritePackerMode.AlwaysOnAtlas)
                    EditorSettings.spritePackerMode = SpritePackerMode.AlwaysOnAtlas;

                string atlasDir = Path.GetDirectoryName(Ui3DAtlasPath);
                if (!string.IsNullOrEmpty(atlasDir) && !Directory.Exists(atlasDir))
                    Directory.CreateDirectory(atlasDir);

                // 硬校验：严禁把任何源 PNG 放入 Resources/Atlases/（防 data.bin 双份未压缩泄露）
                if (!string.IsNullOrEmpty(atlasDir) && Directory.Exists(atlasDir))
                {
                    string[] leakedPngs = Directory.GetFiles(atlasDir, "*.png", SearchOption.AllDirectories);
                    if (leakedPngs.Length > 0)
                    {
                        Debug.LogError($"[Ui3DCore] 检测到 {leakedPngs.Length} 张源 PNG 误放进 Resources/Atlases/！请迁移至 {Ui3DSourcesDir} 以防 data.bin 暴涨！");
                    }
                }

                SpriteAtlas atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(Ui3DAtlasPath);
                bool created = false;
                if (atlas == null)
                {
                    atlas = new SpriteAtlas();
                    AssetDatabase.CreateAsset(atlas, Ui3DAtlasPath);
                    created = true;
                }

                var packing = new SpriteAtlasPackingSettings
                {
                    blockOffset = 1,
                    enableRotation = false,
                    enableTightPacking = false,
                    enableAlphaDilation = true,
                    padding = 4,
                };
                atlas.SetPackingSettings(packing);

                var tex = new SpriteAtlasTextureSettings
                {
                    readable = false,
                    generateMipMaps = false,
                    sRGB = true,
                    filterMode = FilterMode.Bilinear,
                    anisoLevel = 1,
                };
                atlas.SetTextureSettings(tex);

                var wx = new TextureImporterPlatformSettings
                {
                    name = "WeixinMiniGame",
                    overridden = true,
                    maxTextureSize = 2048,
                    format = TextureImporterFormat.ASTC_4x4,
                    textureCompression = TextureImporterCompression.CompressedHQ,
                    compressionQuality = 100,
                    crunchedCompression = false,
                    allowsAlphaSplitting = false,
                };
                atlas.SetPlatformSettings(wx);

                var def = new TextureImporterPlatformSettings
                {
                    name = "DefaultTexturePlatform",
                    overridden = false,
                    maxTextureSize = 2048,
                    textureCompression = TextureImporterCompression.CompressedHQ,
                    compressionQuality = 100,
                };
                atlas.SetPlatformSettings(def);
                atlas.SetIncludeInBuild(true);

                bool dirty = created;
                if (AssetDatabase.IsValidFolder(Ui3DSourcesDir))
                {
                    UnityEngine.Object folderObj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(Ui3DSourcesDir);
                    if (folderObj != null)
                    {
                        UnityEngine.Object[] packables = atlas.GetPackables();
                        bool found = false;
                        if (packables != null)
                        {
                            for (int i = 0; i < packables.Length; i++)
                            {
                                if (packables[i] == folderObj)
                                {
                                    found = true;
                                    break;
                                }
                            }
                        }
                        if (!found)
                        {
                            atlas.Add(new[] { folderObj });
                            dirty = true;
                        }
                    }
                }

                if (dirty || !created)
                {
                    EditorUtility.SetDirty(atlas);
                    AssetDatabase.SaveAssets();
                }

                // 强制确保 AtlasSources/Ui3D 下所有源 PNG 为 mipmap=false + Uncompressed + 无 WeixinMiniGame 压缩覆盖
                // （仅打包后的 Resources/Atlases/Ui3DCore.spriteatlas 严格使用 WeixinMiniGame ASTC_4x4 Q100）
                if (AssetDatabase.IsValidFolder(Ui3DSourcesDir))
                {
                    string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { Ui3DSourcesDir });
                    int reimported = 0;
                    foreach (string g in guids)
                    {
                        string p = AssetDatabase.GUIDToAssetPath(g);
                        var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                        if (ti == null) continue;
                        var wxSet = ti.GetPlatformTextureSettings("WeixinMiniGame");
                        if (ti.mipmapEnabled
                            || ti.textureCompression != TextureImporterCompression.Uncompressed
                            || wxSet.overridden)
                        {
                            ti.mipmapEnabled = false;
                            ti.textureCompression = TextureImporterCompression.Uncompressed;
                            ClearWeixinCompressionOverride(ti);
                            ti.SaveAndReimport();
                            reimported++;
                        }
                    }
                    if (reimported > 0)
                        Debug.Log($"[Ui3DCore] 已校准 {reimported} 张 Ui3D 源精灵为 mip=false + Uncompressed (wx.overridden=false)，避免 SpritePackingUtilities 异常；Ui3DCore.spriteatlas 保持 WeixinMiniGame ASTC_4x4 Q100");
                }

                // 立即打包全部图集，确保 Editor / Play Mode 实测的就是真实打包后的 SpriteAtlas！
                SpriteAtlasUtility.PackAllAtlases(EditorUserBuildSettings.activeBuildTarget);
            }
            finally
            {
                s_ensuringAtlas = false;
            }
        }
    }
}
