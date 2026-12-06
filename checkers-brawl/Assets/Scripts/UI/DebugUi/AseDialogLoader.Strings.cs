// AseDialogLoader 的字符串表分片（AseStrings）。
// 入口与契约见 AseDialogLoader.cs。
// 职责：data/strings/en.ini 的节解析与 @key 文案回退。

using System.Collections.Generic;
using System.Xml.Linq;
using CheckersBrawl.UI.Stick.Controls;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using CheckersBrawl.UI.Controls;

namespace CheckersBrawl.UI.DebugUi
{
    /// <summary>data/strings/en.ini 的节解析（[section] key=value；\n 转义还原；# ; 注释）。
    /// 与声明 xml 同源拷贝为 AseWidgets/en.ini.txt（AseWidgetAssetSync）。</summary>
    internal static class AseStrings
    {
        static Dictionary<string, Dictionary<string, string>> _map;
        static bool _parsed;

        public static string Get(string section, string key)
        {
            EnsureParsed();
            if (_map != null && _map.TryGetValue(section, out var entries)
                && entries.TryGetValue(key, out string value))
                return value;
            return null;
        }

        static void EnsureParsed()
        {
            if (_parsed)
                return;
            _parsed = true;
            // Resources 路径去掉最后扩展名：盘上 en.ini.txt → 资源名 en.ini
            _map = Parse(Resources.Load<TextAsset>("AseWidgets/en.ini")?.text);
        }

        static Dictionary<string, Dictionary<string, string>> Parse(string ini)
        {
            var map = new Dictionary<string, Dictionary<string, string>>();
            if (string.IsNullOrEmpty(ini))
            {
                global::CheckersBrawl.Core.Log.Error("[AseStrings] en.ini.txt 未找到——@ 文案引用将回退原串");
                return map;
            }
            string section = null;
            foreach (string raw in ini.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";"))
                    continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    section = line.Substring(1, line.Length - 2);
                    if (!map.ContainsKey(section))
                        map[section] = new Dictionary<string, string>();
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq <= 0 || section == null)
                    continue;
                map[section][line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim().Replace("\\n", "\n");
            }
            return map;
        }
    }
}
