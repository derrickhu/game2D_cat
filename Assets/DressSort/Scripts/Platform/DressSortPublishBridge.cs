using System;
using Gp.PublishSdk;
using UnityEngine;

namespace DressSort
{
    /// <summary>
    /// 《一裙又一裙》统一发行底座薄适配层（接入 com.gp.publish-sdk）：
    /// - 显式触发 Gp.PublishSdk.WeChat.WxRuntimeDriver.EnsureRegistered()，防止 WeChat IL2CPP 裁剪；
    /// - 统一初始化 PublishSdk.Analytics / Http / Manage，自动采集 launch_scene、归因触点、机型档位与真实网络类型。
    /// </summary>
    public static class DressSortPublishBridge
    {
        static bool _initialized;

        public static void EnsureInitialized()
        {
            if (_initialized && PublishSdk.Initialized) return;

#if DOUYIN_MINIGAME
            DouyinBridge.Init();
#else
            Gp.PublishSdk.WeChat.WxRuntimeDriver.EnsureRegistered();
#endif

            string appVersion = Application.version;
            if (string.IsNullOrEmpty(appVersion)) appVersion = "1.0.0";

            PublishSdk.Init(new PublishSdkInitOptions
            {
                GameKey = CloudConfig.GameKey,
                AppVersion = appVersion,
                PrimaryOrigin = CloudConfig.BaseUrl,
                FallbackOrigin = PublishSdkConfig.FallbackCloudBaseOrigin,
                ManageIdentityCacheKey = CloudConfig.Local + "_manage_identity",
                IsDevtoolsProvider = () => WxBridge.IsDevTools,
                IsWeChatProvider = () => !DouyinBridge.IsDouyin && WxBridge.IsMiniGame && !Application.isEditor,
                PlatformNameProvider = () => WxBridge.IsMiniGame && !Application.isEditor ? CloudConfig.Platform : "h5",
                UserIdProvider = () => Backend.UserId,
                UnionIdProvider = () => Backend.UnionId,
                EnsureIdentityAsync = Backend.RefreshIdentityAsync,
                OpenIdProvider = () =>
                {
                    string uid = Backend.UserId;
                    if (string.IsNullOrEmpty(uid)) return "";
                    return uid.StartsWith(CloudConfig.Host + ":", StringComparison.Ordinal) ? uid.Substring(3) : uid;
                },
            });

            _initialized = true;
        }
    }
}
