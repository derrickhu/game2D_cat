namespace DressSort
{
    /// <summary>
    /// 后端是 CloudBase 云函数 cloudfunctions/dresssort-api，和 black-rosa 同一个环境。
    /// GameKey、云函数目录名、云端 GAME_KEY 环境变量三处必须一致。
    /// 真机要把 BaseUrl 的域名加进小游戏后台的 request 合法域名。
    /// </summary>
    public static class CloudConfig
    {
        public const string GameKey = "dresssort";
        public const string BaseUrl = Gp.PublishSdk.PublishSdkConfig.DefaultCloudBaseOrigin;
        const string Prefix = "/" + GameKey + "-api";

        public const string LoginPath = Prefix + "/login";
        public const string WipePath = Prefix + "/save/wipe";
        public const string PullPath = Prefix + "/save/pull";
        public const string PushPath = Prefix + "/save/push";
        public const string RankSubmitPath = Prefix + "/rank/submit";
        public const string RankListPath = Prefix + "/rank/list";
        public const string GameClubDailyPath = Prefix + "/gameclub/daily";
        public const int RankListLimit = 50;

        public const int RequestTimeoutSec = 10;
        public const int SchemaVersion = 1;

#if DOUYIN_MINIGAME
        public const string Host = "dy";
        public const string Platform = "douyin";
        public const string Local = GameKey + "_tt";
#else
        public const string Host = "wx";
        public const string Platform = "wechat";
        public const string Local = GameKey;
#endif
        public const string TokenKey = Local + "_token";
        public const string AnonKey = Local + "_anon_id";
        public const string SyncMetaKey = Local + "_cloud_meta";
        public const string ProfileKey = Local + "_" + Host + "_profile";
        public const string RankSentKey = Local + "_rank_sent";

        public const float StartupTimeout = 2.2f;
        public const float Debounce = 1.5f;
        public const float BaseDelay = 1.5f;
        public const float MaxBackoff = 30f;
        public const int MaxFail = 5;
        public const float RetryInterval = 60f;
    }
}
