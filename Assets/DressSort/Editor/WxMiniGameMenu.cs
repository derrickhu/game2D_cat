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
            ArtPackBuilder.BuildAllArtPacks();
            Debug.Log("[一裙又一裙] 开始转换微信小游戏，第一次编 WASM 可能要十几分钟。产物在 wechat-minigame/minigame/");
            object result = InvokeWx("WeChatWASM.WXConvertCore", "DoExport", new object[] { true });
            ArtPackBuilder.SyncShadowMirror();
            bool ok = VerifyExportedAppId();
            PatchLoadingVideo();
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

        /// <summary>
        /// 导出前强制开启 SpriteAtlas AlwaysOn、为 WeixinMiniGame 打包全部图集，并校验
        /// Resources/Atlases/Ui3DCore.spriteatlas 实打精灵数 >= 26（fail-closed 阻断空图集上线！）。
        /// </summary>
        static void PackAndVerifyUi3DAtlasBeforeExport()
        {
            if (EditorSettings.spritePackerMode != SpritePackerMode.AlwaysOnAtlas)
            {
                EditorSettings.spritePackerMode = SpritePackerMode.AlwaysOnAtlas;
                AssetDatabase.SaveAssets();
            }
            SpriteImportSettings.EnsureUi3DCoreAtlas();
            Dress3DAssetImporter.EnsureBoard25DImportSettings();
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
            Set(so, "ProjectConf.bgImageSrc", "Assets/DressSort/Art/Loading/loading.jpg");
            Set(so, "ProjectConf.VideoUrl", "images/loading.mp4");
            Set(so, "ProjectConf.loadingBarWidth", 800);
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
                    "bgImageSrc: Assets/DressSort/Art/Loading/loading.jpg")
                .Replace("bgImageSrc: Assets/WX-WASM-SDK-V3/Runtime/wechat-default/wx-game-kit/images/background.jpg",
                    "bgImageSrc: Assets/DressSort/Art/Loading/loading.jpg");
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

            PatchLoadingVideo();

            if (ok)
                Debug.Log("[一裙又一裙] 导出 AppID 正确：" + DefaultAppId + "，请用开发者工具打开 "
                    + minigame + "，不要打开 black-rosa 那个窗口。");
            return ok;
        }

        /// <summary>
        /// 转换只拷封面静图。花园 loading 视频要另外放进 images/，并写进封面配置。
        /// </summary>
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

        static void PatchLoadingVideo()
        {
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string src = Path.Combine(project, "Assets/DressSort/Art/Loading/loading.mp4");
            string minigame = Path.Combine(project, "wechat-minigame", "minigame");
            string images = Path.Combine(minigame, "images");
            string dst = Path.Combine(images, "loading.mp4");
            string gameJs = Path.Combine(minigame, "game.js");
            if (!File.Exists(src))
            {
                CopyShareImages(images);
                Debug.LogWarning("[一裙又一裙] 找不到 Assets/DressSort/Art/Loading/loading.mp4，封面还是静图。");
                return;
            }

            Directory.CreateDirectory(images);
            File.Copy(src, dst, true);
            CopyShareImages(images);

            if (File.Exists(gameJs))
            {
                string js = File.ReadAllText(gameJs);
                string patched = System.Text.RegularExpressions.Regex.Replace(
                    js,
                    "backgroundVideo:\\s*['\"][^'\"]*['\"]",
                    "backgroundVideo: 'images/loading.mp4'");
                if (patched != js)
                    File.WriteAllText(gameJs, patched);
            }

            Debug.Log("[一裙又一裙] 已写入封面视频 images/loading.mp4");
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
