using MCPForUnity.Editor.Services;
using UnityEditor;
using UnityEngine;

namespace DressSort.EditorTools
{
    [InitializeOnLoad]
    internal static class McpAutoConnect
    {
        static McpAutoConnect()
        {
            if (Application.isBatchMode) return;
            EditorPrefs.SetBool("MCPForUnity.AutoStartOnLoad", true);
            EditorConfigurationCache.Instance.SetUseHttpTransport(true);
            EditorApplication.delayCall += EnsureConnected;
        }

        static async void EnsureConnected()
        {
            if (MCPServiceLocator.Bridge.IsRunning) return;
            await MCPServiceLocator.Bridge.StartAsync();
        }
    }
}
