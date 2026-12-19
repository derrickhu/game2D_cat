// 由 Tools/cdn_build.py 生成，别手改。
using System.Collections.Generic;

namespace DressSort
{
    public static class CdnManifest
    {
        public const string BaseUrl = "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/dresssort/StreamingAssets/";

        // 逻辑名 -> 云上相对路径
        public static readonly Dictionary<string, string> Files =
            new Dictionary<string, string>
            {
                { "Audio/bgm_event", "Audio/bgm_event_e2382b6b9cec45ac635d525b7a0ff8a1.mp3" },
                { "Audio/bgm_lobby", "Audio/bgm_lobby_b0b8c122648b30d41ff1b1bf501fad46.mp3" },
                { "Audio/bgm_play", "Audio/bgm_play_6844523a5638fef0840cb2af8ad28cce.mp3" },
            };

        public static string Url(string name)
        {
            string rel;
            return Files.TryGetValue(name, out rel) ? BaseUrl + rel : null;
        }
    }
}
