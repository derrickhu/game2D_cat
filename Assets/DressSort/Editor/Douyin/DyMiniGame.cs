using System;
using System.Diagnostics;
using System.IO;
using TTSDK.Tool;
using UnityEditor;
using UnityEngine;

namespace DressSort.EditorTools
{
    /// <summary>
    /// 抖音小游戏一键导出工具（运行于 release_minigame.mjs --platform dy 隔离影子目录）：
    /// - 命令行：-executeMethod DressSort.EditorTools.DyMiniGame.Export
    /// - 复用团结内置 MiniGame (WeixinMiniGameSupport) + 官方 TTSDK，无需 WebGLSupport，绝不关闭已开 GUI；
    /// - 强制关闭 development / allowDebugging / profiling，开启 DataLoadType.CDN 指向与微信共享的唯一 CDN 根路径；
    /// - 导出后自动执行 scripts/patch-unity-dy-export.py 注入 usePrivacyCheck、启动白框拦截、清空 bootConfig 与封面图。
    /// </summary>
    public static class DyMiniGame
    {
        static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        [MenuItem("抖音小游戏/导出抖音小游戏")]
        public static void Export()
        {
            int exitCode = 1;
            try
            {
                string root = ProjectRoot;
                string outDir = Path.Combine(root, "douyin-minigame");
                Directory.CreateDirectory(outDir);

                // 强制非开发版、零调试残留（防止体验版弹出诊断白框与 player-connection-ip 泄漏）
                EditorUserBuildSettings.development = false;
                EditorUserBuildSettings.allowDebugging = false;
                EditorUserBuildSettings.connectProfiler = false;
                EditorUserBuildSettings.buildWithDeepProfilingSupport = false;

                // 清理影子工程里指向微信模板的旧路径（微信包在抖音影子里已剥离）
#if TUANJIE_1_5_OR_NEWER
                try
                {
                    PlayerSettings.MiniGame.template = "APPLICATION:Minimal";
                    PlayerSettings.MiniGame.compressionFormat = MiniGameCompressionFormat.Disabled;
                    PlayerSettings.MiniGame.dataCaching = false;
                    PlayerSettings.MiniGame.nameFilesAsHashes = false;
                    PlayerSettings.MiniGame.debugSymbolMode = MiniGameDebugSymbolMode.Off;
                    PlayerSettings.MiniGame.memorySize = 256;
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning("[DyMiniGame] MiniGame PlayerSettings prep warn: " + e.Message);
                }
#endif

                // Asset checks remain in the project's default editor assembly.
                Type checks = Type.GetType("DressSort.EditorTools.WxMiniGameMenu, Assembly-CSharp-Editor", true);
                checks.GetMethod("PackAndVerifyUi3DAtlasBeforeExport").Invoke(null, null);
                checks.GetMethod("VerifyWardrobeAssets").Invoke(null, null);

                // 确保首场景已勾选
                EnsureScenes();

                // 同步字节官方 StarkBuilderSettings（使用现代 UnityPlugin 4.46.0 + CDN 首包格式）
                var settings = StarkBuilderSettings.LoadSettings(true);
                settings.appId = DouyinConfig.AppId;
                settings.OutputDir = outDir;
                settings.framework = Framework.Wasm;
                settings.wasmSubFramework = WasmSubFramework.MiniGame;
                settings.appHost = AppHost.DouYin;
                settings.publishType = PublishType.AndroidWebGLWithIOS;
                settings.orientation = StarkBuilderSettings.Orientation.Portrait;
                settings.menuButtonStyle = StarkBuilderSettings.MenuButtonStyle.Light;
                settings.wasmMemorySize = 256;
                settings.isWebGL2 = true;
                settings.needCompress = true;
                settings.profiling = false;
                settings.isDevBuild = false;
                settings.buildOptions = BuildOptions.None;
                settings.clearStreamingAssets = true;
                settings.isOldBuildFormat = false;
                settings.enableEmscriptenGlx = false;
                settings.dataLoadType = DataLoadType.CDN;
                settings.CDN = CdnManifest.BaseUrl;
                settings.dataFileSubPrefix = "";
                settings.useDataCDNAsStreamingAssetsUrl = true;
                settings.hideAfterCallmain = true;
                settings.disableLoadingPage = false;
                settings.urlCacheList = new[] { new Uri(CdnManifest.BaseUrl).GetLeftPart(UriPartial.Authority) };
                settings.Save();

                UnityEngine.Debug.Log($"[DyMiniGame] 开始构建抖音小游戏 appId={settings.appId}, outDir={outDir}, CDN={settings.CDN}");

                var playerSettings = AssetDatabase.LoadAssetAtPath<PlayerSettings>("ProjectSettings/ProjectSettings.asset");
                string built = TTSDK.Tool.API.BuildManager.BuildForTuanjie(outDir, playerSettings);
                if (string.IsNullOrEmpty(built))
                {
                    UnityEngine.Debug.LogError("[DyMiniGame] TTSDK.Tool.API.BuildManager.BuildForTuanjie 返回空路径，构建失败！");
                }
                else
                {
                    UnityEngine.Debug.Log("[DyMiniGame] TTSDK 构建产物: " + built);
                    if (RunPostPatch(root, outDir))
                    {
                        UnityEngine.Debug.Log("[DyMiniGame] 抖音小游戏导出及合规后处理全部完成！");
                        exitCode = 0;
                    }
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError("[DyMiniGame] 导出异常: " + ex);
                exitCode = 1;
            }

            if (Application.isBatchMode)
                EditorApplication.Exit(exitCode);
        }

        static void EnsureScenes()
        {
            var scenes = EditorBuildSettings.scenes;
            if (scenes != null && scenes.Length > 0) return;
            string mainScene = "Assets/DressSort/DressSort.unity";
            if (File.Exists(Path.Combine(ProjectRoot, mainScene)))
            {
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(mainScene, true) };
            }
        }

        static bool RunPostPatch(string root, string outDir)
        {
            string script = Path.Combine(root, "scripts", "patch-unity-dy-export.py");
            if (!File.Exists(script))
            {
                UnityEngine.Debug.LogError("[DyMiniGame] 缺少导出后补丁脚本: " + script);
                return false;
            }
            string python = FindPython();
            if (python == null)
            {
                UnityEngine.Debug.LogError("[DyMiniGame] 未找到 python3，无法执行抖音合规后处理补丁");
                return false;
            }
            var psi = new ProcessStartInfo
            {
                FileName = python,
                Arguments = $"\"{script}\" --out-dir \"{outDir}\" --repo \"{root}\"",
                WorkingDirectory = root,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            using (var proc = Process.Start(psi))
            {
                string stdout = proc.StandardOutput.ReadToEnd();
                string stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit();
                if (!string.IsNullOrEmpty(stdout)) UnityEngine.Debug.Log("[DyPatch] " + stdout.Trim());
                if (proc.ExitCode != 0)
                {
                    UnityEngine.Debug.LogError("[DyPatch] 补丁失败 (exit " + proc.ExitCode + "): " + stderr.Trim());
                    return false;
                }
            }
            return true;
        }

        static string FindPython()
        {
            string[] cands = { "/opt/homebrew/bin/python3", "/usr/local/bin/python3", "/usr/bin/python3" };
            for (int i = 0; i < cands.Length; i++)
                if (File.Exists(cands[i])) return cands[i];
            return null;
        }
    }
}
