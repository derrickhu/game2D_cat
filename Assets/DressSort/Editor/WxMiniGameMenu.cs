using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

namespace DressSort.EditorTools
{
    /// <summary>
    /// 微信小游戏打包入口。SDK 本体是本地包 Packages/com.qq.weixin.minigame
    /// （官方预览版，不入库），没有就从隔壁工程拷。
    /// 团结规定：微信子平台没 Active 时，顶栏不会出现「微信小游戏」。
    /// </summary>
    public static class WxMiniGameMenu
    {
        const string LaunchJpg = "Assets/DressSort/Art/Loading/loading.jpg";
        const string PackageName = "com.qq.weixin.minigame";
        const string ConfigPath = "Assets/WX-WASM-SDK-V3/Editor/MiniGameConfig.asset";
        const string DefaultAppId = "wxd7e8bab5c9f43673";
        const string LegacyAppId = "wxad27f529c95e582c";
        const string CompanyName = "Luckygua";
        const string BundleId = "com.Luckygua.DressSort";
        /// <summary>微信 readCompressedFile 单次 Native Buffer 硬上限 100 MiB (104,857,600 B)，保留 4 MiB 安全缓冲熔断线 96 MiB。</summary>
        public const long MaxDataFileSizeBytes = 96L * 1024L * 1024L; // 100,663,296 B
        /// <summary>Ui3DCore 图集必须打包至少 26 张 3D 糖果 UI 精灵，缺包立即熔断禁止导出。</summary>
        public const int MinUi3DCoreSpriteCount = 26;

        [MenuItem("一裙又一裙/微信小游戏/接入 SDK", priority = 20)]
        public static void InstallSdk()
        {
            if (CopySdkIfNeeded())
                AssetDatabase.Refresh();
            PatchCopiedSdkConfig();
            EnsureConfig();
            ActivateWeChatSubplatform();
            Debug.Log("[一裙又一裙] 微信 SDK 已接入。等脚本编译完后，顶栏会出现「微信小游戏」。");
        }

        [MenuItem("一裙又一裙/微信小游戏/打开转换面板", priority = 21)]
        public static void OpenConvertWindow()
        {
            if (!Prepare()) return;
            if (!EditorApplication.ExecuteMenuItem("微信小游戏 / 转换小游戏"))
                InvokeWx("WeChatWASM.WXEditorWin", "Open", null);
        }

        [MenuItem("一裙又一裙/微信小游戏/生成并转换", priority = 22)]
        public static void ConvertNow()
        {
            if (!Prepare()) return;
            PackAndVerifyUi3DAtlasBeforeExport();
            VerifyWardrobeAssets();
            ArtPackBuilder.BuildAllArtPacks();
            Debug.Log("[一裙又一裙] 开始转换微信小游戏，第一次编 WASM 可能要十几分钟。产物在 wechat-minigame/minigame/");
            object result = InvokeWx("WeChatWASM.WXConvertCore", "DoExport", new object[] { true });
            ArtPackBuilder.SyncShadowMirror();
            bool ok = VerifyExportedAppId();
            InstallLaunchPage();
            InstallLaunchDownload();
            InstallClubBridge();
            bool sizeOk = VerifyDataFileSizeGate(out long dataBytes);
            if (!sizeOk)
            {
                string msg = $"[一裙又一裙][FATAL 96MiB 门禁拦截] launch.data.fileSize = {dataBytes:N0} B ({dataBytes / (1024.0 * 1024.0):F2} MiB) >= 96 MiB ({MaxDataFileSizeBytes:N0} B)！\n"
                    + "微信真机 readCompressedFile 硬上限 100 MiB，继续上传必炸！请先将新增头模/高定裙贴图/章节场景拆入 ArtPacks 走 CDN，再重新导出。";
                Debug.LogError(msg);
                throw new InvalidOperationException(msg);
            }
            Debug.Log("[一裙又一裙] 转换结果：" + (result ?? "未找到转换接口，请用「打开转换面板」手动点生成并转换")
                + (ok ? "，AppID 已核对为 " + DefaultAppId : "，AppID 核对失败，请看上面的警告")
                + (dataBytes > 0 ? $"，data.bin 解压体积 {dataBytes / (1024.0 * 1024.0):F2} MiB / 96.00 MiB (PASS)" : ""));
        }

        // Missing 3D rig or either current atlas is a build defect. Do not ship
        // a player that needs a retired portrait, icon or board sprite.
        public static void VerifyWardrobeAssets()
        {
            const string root = "Assets/DressSort/";
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>(root + "Data/GameDatabase.asset");
            var board = Resources.Load<Texture2D>("BoardDresses");
            var icons = Resources.Load<Texture2D>("WardrobeIcons");
            if (db == null || db.items == null || db.items.Count == 0 || !board || !icons || !PaperDoll3DStage.CanCreate())
                throw new InvalidDataException("缺少装扮目录、棋盘或衣橱图集、3D 素体");
            foreach (var item in db.items)
            {
                if (!item) throw new InvalidDataException("装扮目录存在空项");
                var icon = item.ResolveIcon();
                if (!icon || icon.texture != (item.boardEligible ? board : icons))
                    throw new InvalidDataException("图集未覆盖装扮 " + item.id);
            }
            foreach (string dependency in AssetDatabase.GetDependencies(root + "Data/GameDatabase.asset", true))
                if (dependency.StartsWith(root + "Art/Archive/", StringComparison.Ordinal))
                    throw new InvalidDataException("装扮数据库重新引用了归档资源 " + dependency);
            foreach (var folder in new[] { "Art/Portraits", "Art/Wings", "ArtCdn/Icons",
                         "ArtCdn/Board25D", "Resources/Dress3D/Board25D" })
                if (AssetDatabase.IsValidFolder(root + folder) && AssetDatabase.FindAssets("t:Texture2D", new[] { root + folder }).Length > 0)
                    throw new InvalidDataException("旧版 2D 美术重新进入工程 " + folder);
            const string textures = root + "Resources/Dress3D/Textures/";
            foreach (var file in Directory.GetFiles(textures, "tpl_*.png"))
            {
                string name = Path.GetFileNameWithoutExtension(file);
                if (name != "tpl_base_solid" && name != "tpl_teal_sailor")
                    throw new InvalidDataException("旧版裙装贴图重新进入首包 " + file);
            }
            if (!Resources.Load<Texture2D>("Dress3D/Textures/tpl_base_solid") ||
                !Resources.Load<Texture2D>("Dress3D/Textures/tpl_teal_sailor") ||
                !db.defaultHair || !WardrobeStyleCatalog.TryGetHairDye(db.defaultHair.id, out var hair) ||
                hair.isArtCdn || !Resources.Load<GameObject>("Dress3D/Models/" + hair.headModelId))
                throw new InvalidDataException("离线启动缺少默认发型或裙装面料");
            foreach (string key in CdnManifest.Files.Keys)
                if (!key.StartsWith("Audio/", StringComparison.Ordinal))
                    throw new InvalidDataException("旧版 CDN 散图 " + key);
            Debug.Log($"[WardrobeAssets] {db.items.Count} 款装扮均使用本地图集，3D 素体已就绪");
        }

        // The current exporter imports wx-game-kit/wx-wasm-sdk, not the legacy unity-sdk.
        // Keep this local to the export. Both the generated and generic SDK calls use utils.
        static void InstallClubBridge()
        {
            string dir = Path.Combine(Application.dataPath, "..", "wechat-minigame", "minigame", "wx-game-kit", "wx-wasm-sdk");
            void Insert(string name, string anchor, string addition)
            {
                string path = Path.Combine(dir, name);
                string src = File.ReadAllText(path);
                string patched = anchor + "\n" + addition;
                if (src.Contains(patched)) return;
                int index = src.IndexOf(anchor, StringComparison.Ordinal);
                if (index < 0 || index != src.LastIndexOf(anchor, StringComparison.Ordinal))
                    throw new InvalidDataException("Check WXGameKit game club adapter: " + name + " / " + anchor);
                File.WriteAllText(path, src.Replace(anchor, patched), new System.Text.UTF8Encoding(false));
            }

            Insert("utils.js", "export function formatResponse(type, data, id) {",
                @"  if (type === 'AuthSetting') return data;
  if (type === 'GeneralCallbackResult' && data && /^(getGameClubData|authorize|requirePrivacyAuthorize):/.test(data.errMsg)) {
    const code = data.errno != null ? data.errno : data.errCode;
    if (code != null && !data.errMsg.includes('errno')) data.errMsg += ' (errno ' + code + ')';
  }");
            Insert("utils.js", "    const data = JSON.parse(str);",
                @"    if (Array.isArray(data.dataTypeList)) {
      data.dataTypeList.forEach(item => {
        if (item && (item.subKey == null || item.subKey === '')) delete item.subKey;
      });
    }");
            Insert("game-club.js", "config.style = JSON.parse(config.styleRaw);",
                "        if (!config.openlink) delete config.openlink;");
        }

        // This has to run before WXGameKit starts, long before Unity can run C#.
        // Bind to this export's compressed file, never launch.data.fileSize (uncompressed).
        static void InstallLaunchDownload()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string output = Path.Combine(root, "wechat-minigame");
            string kit = Path.Combine(output, "minigame", "wx-game-kit");
            string config = File.ReadAllText(Path.Combine(kit, "config.json"));
            var data = System.Text.RegularExpressions.Regex.Match(config, @"""data""\s*:\s*\{[^}]*\}");
            if (!data.Success) throw new InvalidDataException("WXGameKit launch.data missing");
            if (System.Text.RegularExpressions.Regex.IsMatch(data.Value, @"""loadFromSubpackage""\s*:\s*true")) return;
            var hash = System.Text.RegularExpressions.Regex.Match(data.Value, @"""fileMD5""\s*:\s*""([a-fA-F0-9]+)""");
            if (!hash.Success || !System.Text.RegularExpressions.Regex.IsMatch(data.Value, @"""isCompressed""\s*:\s*true"))
                throw new InvalidDataException("WXGameKit expected a compressed CDN data file");

            string file = Path.Combine(output, "webgl", hash.Groups[1].Value + ".data.bin.br");
            long size = new FileInfo(file).Length;
            if (size <= 0) throw new InvalidDataException("Empty WXGameKit launch file");
            string digest;
            using (var md5 = System.Security.Cryptography.MD5.Create())
            using (var input = File.OpenRead(file))
                digest = BitConverter.ToString(md5.ComputeHash(input)).Replace("-", "").ToLowerInvariant();

            string entry = Path.Combine(kit, "plugin.js");
            string js = File.ReadAllText(entry);
            const string import = "import launchHost from './launch-download';";
            const string field = "wx: launchHost(wx, config, ";
            const string zipImport = "import createLaunchZip from './launch-zip';";
            const string zipInit = "const zipper = createLaunchZip(wx, canvas, config);";
            const string zipStart = "zipper.start(WXGameKit);";
            const string requireKit = "const WXGameKit = requirePlugin(";
            const string initKit = "GameGlobal.WXGameKit.init();";
            var slot = new System.Text.RegularExpressions.Regex(
                @"(customEnv\s*:\s*\{\s*)wx(?:\s*:\s*launchHost\(wx, config, \d+, '[0-9a-f]+'(?:, zipper.onBytes)?\))?\s*,");
            if (slot.Matches(js).Count != 1 || !js.Contains("requirePlugin('WXGameKit'"))
                throw new InvalidDataException("WXGameKit customEnv changed. Check the launch download hook.");
            if (!js.Contains(import)) js = import + "\n" + js;
            if (!js.Contains(requireKit) || !js.Contains(initKit))
                throw new InvalidDataException("WXGameKit bootstrap changed. Check the zipper hook.");
            if (!js.Contains(zipImport)) js = zipImport + "\n" + js;
            if (!js.Contains(zipInit)) js = js.Replace(requireKit, zipInit + "\n" + requireKit);
            if (!js.Contains(zipStart)) js = js.Replace(initKit, initKit + "\n  " + zipStart);
            js = slot.Replace(js, "$1" + field + size + ", '" + digest + "', zipper.onBytes),");
            File.Copy(Path.Combine(root, "Tools", "wechat", "launch-zip.js"), Path.Combine(kit, "launch-zip.js"), true);
            foreach (string asset in new[] { "launch_teeth.png", "launch_zip.png", "launch_heart.png", "launch_bow.png" })
                File.Copy(Path.Combine(root, "Assets", "DressSort", "AtlasSources", "Ui3D", asset),
                    Path.Combine(kit, "images", asset), true);
            File.Copy(Path.Combine(root, "Tools", "wechat", "launch-download.js"), Path.Combine(kit, "launch-download.js"), true);
            File.WriteAllText(entry, js, new System.Text.UTF8Encoding(false));
            Debug.Log($"[LaunchData] WXGameKit startup recovery installed ({size} compressed bytes, MD5 {digest})");
        }

        /// <summary>
        /// 导出前强制开启 SpriteAtlas AlwaysOn、为 WeixinMiniGame 打包全部图集，并校验
        /// Resources/Atlases/Ui3DCore.spriteatlas 实打精灵数 >= 26（fail-closed 阻断空图集上线！）。
        /// </summary>
        public static void PackAndVerifyUi3DAtlasBeforeExport()
        {
            if (EditorSettings.spritePackerMode != SpritePackerMode.AlwaysOnAtlas)
            {
                EditorSettings.spritePackerMode = SpritePackerMode.AlwaysOnAtlas;
                AssetDatabase.SaveAssets();
            }
            SpriteImportSettings.EnsureUi3DCoreAtlas();
            Dress3DAssetImporter.EnsureArtCdnImportSettings();
            BuildTarget wxTarget = BuildTarget.WebGL;
            try
            {
                wxTarget = (BuildTarget)Enum.Parse(typeof(BuildTarget), "WeixinMiniGame");
            }
            catch { }

            SpriteAtlasUtility.PackAllAtlases(wxTarget);
            AssetDatabase.SaveAssets();

            SpriteAtlas atlas = Resources.Load<SpriteAtlas>("Atlases/Ui3DCore")
                ?? AssetDatabase.LoadAssetAtPath<SpriteAtlas>(SpriteImportSettings.Ui3DAtlasPath);
            int count = atlas != null ? atlas.spriteCount : 0;
            if (atlas == null || count < MinUi3DCoreSpriteCount)
            {
                string msg = $"[一裙又一裙][FATAL SpriteAtlas 门禁拦截] Resources/Atlases/Ui3DCore 打包精灵数为 {count} (< {MinUi3DCoreSpriteCount})！"
                    + $"请检查 ProjectSettings/EditorSettings.asset (m_SpritePackerMode={EditorSettings.spritePackerMode}) 与 {SpriteImportSettings.Ui3DSourcesDir}！";
                Debug.LogError(msg);
                throw new InvalidOperationException(msg);
            }
            foreach (string key in new[] { "lobby_day", "sunlit_game_top", "sunlit_mint_wall", "berry_well" })
                if (!atlas.GetSprite(key)) throw new InvalidDataException("首屏图集缺少 " + key);

            Debug.Log($"[一裙又一裙][PASS] Ui3DCore.spriteatlas 已打包 {count} 张 3D UI 精灵（目标={wxTarget}，Mode={EditorSettings.spritePackerMode}）。");
        }

        [MenuItem("一裙又一裙/微信小游戏/校验首包 96MiB 体积红线", priority = 25)]
        public static void VerifyDataFileSizeMenu()
        {
            bool ok = VerifyDataFileSizeGate(out long dataBytes);
            if (dataBytes <= 0)
            {
                Debug.LogWarning("[一裙又一裙] 未找到 wechat-minigame/minigame/wx-game-kit/config.json 或 launch.data.fileSize，请先导出微信小游戏。");
                return;
            }
            if (ok)
                Debug.Log($"[一裙又一裙][PASS] launch.data.fileSize = {dataBytes:N0} B ({dataBytes / (1024.0 * 1024.0):F2} MiB) < 96.00 MiB（剩余 {(MaxDataFileSizeBytes - dataBytes) / (1024.0 * 1024.0):F2} MiB 安全缓冲）。");
            else
                Debug.LogError($"[一裙又一裙][FAIL] launch.data.fileSize = {dataBytes:N0} B ({dataBytes / (1024.0 * 1024.0):F2} MiB) >= 96.00 MiB ({MaxDataFileSizeBytes:N0} B)！禁止上传！");
        }

        public static bool VerifyDataFileSizeGate(out long fileSizeBytes)
        {
            fileSizeBytes = -1;
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string kitConfig = Path.Combine(project, "wechat-minigame", "minigame", "wx-game-kit", "config.json");
            if (!File.Exists(kitConfig))
            {
                // 若尚未生成 wx-game-kit/config.json，回退检查 webgl/Build/webgl.data 实体文件大小
                string rawData = Path.Combine(project, "wechat-minigame", "webgl", "Build", "webgl.data");
                if (File.Exists(rawData))
                    fileSizeBytes = new FileInfo(rawData).Length;
                return fileSizeBytes < MaxDataFileSizeBytes;
            }

            string json = File.ReadAllText(kitConfig);
            var dataSection = System.Text.RegularExpressions.Regex.Match(
                json, "\"data\"\\s*:\\s*\\{[\\s\\S]*?\"fileSize\"\\s*:\\s*(\\d+)");
            if (!dataSection.Success)
                dataSection = System.Text.RegularExpressions.Regex.Match(json, "\"fileSize\"\\s*:\\s*(\\d+)");
            if (dataSection.Success && long.TryParse(dataSection.Groups[1].Value, out long parsed))
                fileSizeBytes = parsed;

            // Fail-closed：如果能读到数值且 >= 96 MiB 则熔断拦截；若 config.json 存在但无法解析 fileSize 也熔断！
            if (fileSizeBytes < 0)
            {
                Debug.LogError("[一裙又一裙][FATAL] 无法解析 wx-game-kit/config.json 中的 launch.data.fileSize（fail-closed 阻断）。");
                return false;
            }
            return fileSizeBytes < MaxDataFileSizeBytes;
        }

        [MenuItem("一裙又一裙/微信小游戏/核对导出 AppID", priority = 24)]
        public static void VerifyAppIdMenu()
        {
            EnsureConfig();
            VerifyExportedAppId();
        }

        [MenuItem("一裙又一裙/微信小游戏/切到 720x1280 预览", priority = 23)]
        public static void SelectPreviewSize()
        {
            WxGameViewSize.Select();
        }

        static bool Prepare()
        {
            if (!HasSdk())
            {
                if (!CopySdkIfNeeded())
                {
                    EditorUtility.DisplayDialog("微信 SDK",
                        "找不到 Packages/com.qq.weixin.minigame。\n把 black-rosa 里的同名目录拷过来，或先点「接入 SDK」。",
                        "好");
                    return false;
                }
                AssetDatabase.Refresh();
            }
            PatchCopiedSdkConfig();
            EnsureConfig();
            ActivateWeChatSubplatform();
            return HasSdk();
        }

        static bool HasSdk()
        {
            return Directory.Exists(Path.Combine(Application.dataPath, "..", "Packages", PackageName));
        }

        static bool CopySdkIfNeeded()
        {
            string dst = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Packages", PackageName));
            if (Directory.Exists(dst) && File.Exists(Path.Combine(dst, "package.json")))
                return true;

            string[] sources =
            {
                Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "black-rosa", "Packages", PackageName)),
                "/Users/rosa/rosa_games/black-rosa/Packages/com.qq.weixin.minigame",
            };

            foreach (string src in sources)
            {
                if (!Directory.Exists(src)) continue;
                CopyDirectory(src, dst);
                PatchManifest();
                PatchCopiedSdkConfig();
                Debug.Log("[一裙又一裙] 已拷贝微信 SDK → " + dst);
                return true;
            }
            return false;
        }

        static void PatchManifest()
        {
            string manifest = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Packages", "manifest.json"));
            if (!File.Exists(manifest)) return;
            string text = File.ReadAllText(manifest);
            if (text.Contains(PackageName)) return;
            text = text.Replace(
                "  \"dependencies\": {",
                "  \"dependencies\": {\n    \"" + PackageName + "\": \"file:" + PackageName + "\",");
            File.WriteAllText(manifest, text);
        }

        static void EnsureConfig()
        {
            string dir = Path.Combine(Application.dataPath, "WX-WASM-SDK-V3", "Editor");
            Directory.CreateDirectory(dir);
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "WX-WASM-SDK-V3", "Runtime", "Plugins"));

            string link = Path.Combine(Application.dataPath, "WX-WASM-SDK-V3", "Runtime", "Plugins", "link.xml");
            if (!File.Exists(link))
            {
                File.WriteAllText(link,
                    "<linker>\n  <assembly fullname=\"wx-runtime\" preserve=\"all\"/>\n  <assembly fullname=\"LitJson\" preserve=\"all\"/>\n  <assembly fullname=\"Wx\" preserve=\"all\"/>\n</linker>\n");
            }

            var config = AssetDatabase.LoadAssetAtPath<ScriptableObject>(ConfigPath);
            if (config == null)
            {
                Type t = Type.GetType("WeChatWASM.WXEditorScriptObject, WxEditor")
                    ?? Type.GetType("WeChatWASM.WXEditorScriptObject");
                if (t == null)
                {
                    Debug.LogWarning("[一裙又一裙] 微信 SDK 还没编译完，等域重载后再点一次「接入 SDK」写配置。");
                    return;
                }
                config = ScriptableObject.CreateInstance(t);
                AssetDatabase.CreateAsset(config, ConfigPath);
            }

            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var so = new SerializedObject(config);
            Set(so, "ProjectConf.projectName", "dress-sort");
            Set(so, "ProjectConf.Appid", DefaultAppId);
            Set(so, "ProjectConf.CDN", "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/dresssort/StreamingAssets");
            Set(so, "ProjectConf.relativeDST", "wechat-minigame");
            Set(so, "ProjectConf.DST", Path.Combine(project, "wechat-minigame"));
            // 0 = 首包走 CDN（接入 3D 纸娃娃与 2.5D 棋盘裙后总包 > 30MB，走 CDN 保持高画质且代码包仅 ~8MB）
            Set(so, "ProjectConf.assetLoadType", 0);
            Set(so, "ProjectConf.Orientation", 0);
            Set(so, "ProjectConf.MemorySize", 256);
            Set(so, "ProjectConf.bgImageSrc", LaunchJpg);
            Set(so, "ProjectConf.VideoUrl", "");
            Set(so, "ProjectConf.HideAfterCallMain", false);
            Set(so, "ProjectConf.loadingBarWidth", LoadingScreenView.BarWidth);
            Set(so, "CompileOptions.Il2CppOptimizeSize", true);
            Set(so, "CompileOptions.Webgl2", true);
            Set(so, "ProjectConf.disableHighPerformanceFallback", false);
            Set(so, "CompileOptions.autoAdaptScreen", true);
            Set(so, "CompileOptions.CleanBuild", true);
            // 已内置双字重思源圆体（UiFont / UiFontMedium），关闭 PreloadWXFont 避免微信开发者工具与 iOS 触发 "不支持获取系统字体" unhandledRejection。
            Set(so, "SDKOptions.PreloadWXFont", false);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
        }

        static void ActivateWeChatSubplatform()
        {
            try
            {
                var group = (BuildTargetGroup)Enum.Parse(typeof(BuildTargetGroup), "MiniGame");
                var target = (BuildTarget)Enum.Parse(typeof(BuildTarget), "WeixinMiniGame");
                EditorUserBuildSettings.SwitchActiveBuildTarget(group, target);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[一裙又一裙] 切换 MiniGame 平台失败，请在 Build Settings 里把 MiniGame / 微信小游戏点成 Active。 " + e.Message);
            }

            // ProjectSettings.activeSubplatform=1 才是微信；0 时转换 SDK 不编译
            var settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (settings != null && settings.Length > 0)
            {
                var so = new SerializedObject(settings[0]);
                SerializedProperty sub = so.FindProperty("activeSubplatform");
                if (sub != null)
                {
                    sub.intValue = 1;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            PlayerSettings.companyName = CompanyName;
            PlayerSettings.productName = "DressSort";
            PlayerSettings.applicationIdentifier = BundleId;
            try
            {
                var mgGroup = (BuildTargetGroup)Enum.Parse(typeof(BuildTargetGroup), "MiniGame");
                PlayerSettings.SetApplicationIdentifier(mgGroup, BundleId);
            }
            catch { }
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Standalone, BundleId);
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, BundleId);
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.iOS, BundleId);
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.WebGL, BundleId);
            PlayerSettings.defaultScreenWidth = ScreenFit.PreviewW;
            PlayerSettings.defaultScreenHeight = ScreenFit.PreviewH;
            PlayerSettings.defaultWebScreenWidth = ScreenFit.PreviewW;
            PlayerSettings.defaultWebScreenHeight = ScreenFit.PreviewH;
        }

        /// <summary>
        /// 从 black-rosa 拷来的 SDK 自带墨字防线 MiniGameConfig，每次拷完都改掉。
        /// </summary>
        static void PatchCopiedSdkConfig()
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string path = Path.Combine(project, "Packages", PackageName, "Editor", "MiniGameConfig.asset");
            if (!File.Exists(path)) return;
            string text = File.ReadAllText(path);
            string patched = text
                .Replace("projectName: ink-line", "projectName: dress-sort")
                .Replace("Appid: " + LegacyAppId, "Appid: " + DefaultAppId)
                .Replace("DST: /Users/rosa/rosa_games/black-rosa/wechat-minigame",
                    "DST: " + Path.Combine(project, "wechat-minigame"))
                .Replace("bgImageSrc: Assets/WX-WASM-SDK-V2/Runtime/wechat-default/images/background.jpg",
                    "bgImageSrc: " + LaunchJpg)
                .Replace("bgImageSrc: Assets/WX-WASM-SDK-V3/Runtime/wechat-default/wx-game-kit/images/background.jpg",
                    "bgImageSrc: " + LaunchJpg);
            if (patched == text) return;
            File.WriteAllText(path, patched);
            Debug.Log("[一裙又一裙] 已把 SDK 自带的 MiniGameConfig 从墨字防线改成一裙又一裙。");
        }

        static bool VerifyExportedAppId()
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string minigame = Path.Combine(project, "wechat-minigame", "minigame");
            string configPath = Path.Combine(minigame, "project.config.json");
            string gameJs = Path.Combine(minigame, "game.js");
            if (!File.Exists(configPath))
            {
                Debug.LogWarning("[一裙又一裙] 还没有导出 wechat-minigame/minigame/project.config.json，先转换一次。");
                return false;
            }

            bool ok = true;
            string json = File.ReadAllText(configPath);
            if (!json.Contains("\"appid\": \"" + DefaultAppId + "\""))
            {
                json = System.Text.RegularExpressions.Regex.Replace(
                    json, "\"appid\"\\s*:\\s*\"[^\"]*\"", "\"appid\": \"" + DefaultAppId + "\"");
                json = System.Text.RegularExpressions.Regex.Replace(
                    json, "\"projectname\"\\s*:\\s*\"[^\"]*\"", "\"projectname\": \"dress-sort\"");
                File.WriteAllText(configPath, json);
                ok = false;
                Debug.LogWarning("[一裙又一裙] 导出的 project.config.json AppID 不对，已改成 " + DefaultAppId);
            }

            if (File.Exists(gameJs))
            {
                string js = File.ReadAllText(gameJs);
                // v0.1.35 的 game.js 不再写 APPID，AppID 在 project.config.json 和 wx-game-kit/config.json。
                if (js.Contains("APPID:")
                    && !js.Contains("APPID: '" + DefaultAppId + "'")
                    && !js.Contains("APPID: \"" + DefaultAppId + "\""))
                {
                    js = System.Text.RegularExpressions.Regex.Replace(
                        js, "APPID:\\s*['\"][^'\"]*['\"]", "APPID: '" + DefaultAppId + "'");
                    File.WriteAllText(gameJs, js);
                    ok = false;
                    Debug.LogWarning("[一裙又一裙] 导出的 game.js APPID 不对，已改成 " + DefaultAppId);
                }
            }

            string kitConfig = Path.Combine(minigame, "wx-game-kit", "config.json");
            if (File.Exists(kitConfig))
            {
                string kit = File.ReadAllText(kitConfig);
                if (!kit.Contains("\"appID\": \"" + DefaultAppId + "\""))
                {
                    kit = System.Text.RegularExpressions.Regex.Replace(
                        kit, "\"appID\"\\s*:\\s*\"[^\"]*\"", "\"appID\": \"" + DefaultAppId + "\"");
                    File.WriteAllText(kitConfig, kit);
                    ok = false;
                    Debug.LogWarning("[叠叠裙] 导出的 wx-game-kit/config.json AppID 不对，已改成 " + DefaultAppId);
                }
            }

            if (ok)
                Debug.Log("[一裙又一裙] 导出 AppID 正确：" + DefaultAppId + "，请用开发者工具打开 "
                    + minigame + "，不要打开 black-rosa 那个窗口。");
            return ok;
        }

        static void CopyShareImages(string imagesDir)
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string srcDir = Path.Combine(project, "Assets/DressSort/Art/Share");
            if (!Directory.Exists(srcDir)) return;
            Directory.CreateDirectory(imagesDir);
            int n = 0;
            foreach (string file in Directory.GetFiles(srcDir, "share_*.jpg"))
            {
                File.Copy(file, Path.Combine(imagesDir, Path.GetFileName(file)), true);
                n++;
            }
            if (n > 0)
                Debug.Log("[一裙又一裙] 已写入转发图 " + n + " 张到 images/");
        }

        // WXGameKit 1.3 reads config.json before the framework or Unity starts.
        // Its template hardcodes background.jpg even when it copies another filename.
        static void InstallLaunchPage()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string game = Path.Combine(root, "wechat-minigame", "minigame");
            string path = Path.Combine(game, "wx-game-kit", "config.json");
            string kit = File.ReadAllText(path);
            string page = File.ReadAllText(Path.Combine(root, "Tools", "wechat", "launch-page.json")).Trim();
            string cover = "wx-game-kit/images/" + Path.GetFileName(LaunchJpg);
            if (!page.Contains("\"" + cover + "\"") || new FileInfo(LaunchJpg).Length == 0 ||
                AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/DressSort/Resources/AtelierLaunch.jpg") == null)
                throw new InvalidDataException("Launch artwork must match WXGameKit's backgroundImage.");

            // Only replace this top-level object. Refuse to silently patch a different SDK layout.
            var section = new System.Text.RegularExpressions.Regex(
                @"(?ms)^([ \t]*)""loadingPage""\s*:\s*\{.*?^\1\}");
            if (section.Matches(kit).Count != 1)
                throw new InvalidDataException("WXGameKit loadingPage schema changed.");
            string updated = section.Replace(kit, m => m.Groups[1].Value + "\"loadingPage\": " + page);
            Directory.CreateDirectory(Path.Combine(game, "wx-game-kit", "images"));
            File.Copy(LaunchJpg, Path.Combine(game, cover), true);
            File.WriteAllText(path, updated, new System.Text.UTF8Encoding(false));
            var images = Path.Combine(game, "images");
            CopyShareImages(images);
            // Incremental conversions can keep the legacy video from earlier exports.
            string previous = Path.Combine(images, "loading.mp4");
            if (File.Exists(previous)) File.Delete(previous);
            Debug.Log("[LaunchPage] " + cover + " v" + PlayerSettings.bundleVersion);
        }

        static object InvokeWx(string typeName, string method, object[] args)
        {
            Type t = Type.GetType(typeName + ", WxEditor") ?? Type.GetType(typeName);
            if (t == null) return null;
            MethodInfo m = t.GetMethod(method, BindingFlags.Public | BindingFlags.Static);
            if (m == null) return null;
            return m.Invoke(null, args ?? Array.Empty<object>());
        }

        static string ReadString(SerializedObject so, string path)
        {
            string[] parts = path.Split('.');
            SerializedProperty p = so.FindProperty(parts[0]);
            for (int i = 1; i < parts.Length && p != null; i++)
                p = p.FindPropertyRelative(parts[i]);
            return p != null ? p.stringValue : "";
        }

        static void Set(SerializedObject so, string path, object value)
        {
            string[] parts = path.Split('.');
            SerializedProperty p = so.FindProperty(parts[0]);
            for (int i = 1; i < parts.Length && p != null; i++)
                p = p.FindPropertyRelative(parts[i]);
            if (p == null) return;
            if (value is string s) p.stringValue = s;
            else if (value is int n) p.intValue = n;
            else if (value is bool b) p.boolValue = b;
        }

        static void CopyDirectory(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            {
                string rel = file.Substring(src.Length).TrimStart(Path.DirectorySeparatorChar, '/');
                string dest = Path.Combine(dst, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(file, dest, true);
            }
        }
    }
}
