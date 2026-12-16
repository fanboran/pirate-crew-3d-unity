using System;
using System.IO;
using UnityEngine;

namespace CheckersBrawl.Core
{
    /// <summary>独立试玩的路径和授权边界。普通启动不写记录；只接受约定的单局键，不接受路径。</summary>
    public static class LocalDuel
    {
        static string _menuProbeFolder;

        public static bool ValidKey(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length < 8 || key.Length > 62) return false;
            foreach (char c in key)
            {
                if ((c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                    c == '-' || c == '_') continue;
                return false;
            }
            return true;
        }

        public static bool TryGet(out string key, out int level)
        {
            level = 0;
            key = CommandLineOptions.GetValue(ToolFlags.DuelRecord);
            return !Application.isEditor && ValidKey(key)
                && CommandLineOptions.TryGetInt(ToolFlags.BootBattle, out level) && level > 0;
        }

        public static string Folder(string key)
        {
            if (!ValidKey(key)) throw new ArgumentException("Invalid match key.", nameof(key));
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(local)) local = Application.persistentDataPath;
            string name = "match-" + key;
            // 每次菜单探针都用新目录。SaveManager 会比菜单更早取这个根，不可复用旧 check 的存档。
            if (IsMenuProbe && string.Equals(key, CommandLineOptions.GetValue(ToolFlags.DuelRecord), StringComparison.Ordinal))
                return _menuProbeFolder ??= Path.Combine(local, "CheckersBrawl", "Duels",
                    name + "-" + Guid.NewGuid().ToString("N"));
            return Path.Combine(local, "CheckersBrawl", "Duels", name);
        }

        public static bool IsProbe => Application.isBatchMode && CommandLineOptions.Has(ToolFlags.DuelProbe)
            && TryGet(out string key, out _) && key.StartsWith("check-", StringComparison.Ordinal);

        public static bool IsMenuProbe => CommandLineOptions.Has(ToolFlags.DuelFromMenu) && IsProbe;
    }
}
