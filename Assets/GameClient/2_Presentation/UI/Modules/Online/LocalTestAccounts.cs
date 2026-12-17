using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Game.UI
{
    // 联调配置在当前 Windows 用户目录内，不参与资源发布或序列化到面板。
    [Serializable]
    internal sealed class LocalTestAccounts
    {
        [Serializable]
        internal sealed class Entry
        {
            public string slot = "";
            public string username = "";
            public string password = "";
        }

        public Entry[] accounts = Array.Empty<Entry>();

        internal static Entry[] Load()
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ZZZ", "OnlineTestAccounts.json");
            if (!File.Exists(path)) return Array.Empty<Entry>();
            try
            {
                var entries = JsonUtility.FromJson<LocalTestAccounts>(File.ReadAllText(path, Encoding.UTF8))?.accounts;
                return entries?.Where(a => a != null && (a.slot == "A" || a.slot == "B") &&
                    !string.IsNullOrWhiteSpace(a.username) && !string.IsNullOrEmpty(a.password))
                    .GroupBy(a => a.slot).Select(g => g.Last()).OrderBy(a => a.slot).ToArray() ?? Array.Empty<Entry>();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                Debug.LogWarning("本机测试登录配置无法读取，仍可手动登录。");
                return Array.Empty<Entry>();
            }
        }
    }
}
