using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CheckersBrawl.Roguelike
{
    /// <summary>
    /// 局外解锁进度的纯字符串编解码（不依赖 UnityEngine / JsonUtility）。
    ///
    /// 【当前格式 v1】
    ///   <c>v1;weapons=0,1,2;frames=0,2;attachments=0,4;milestones=0,2</c>
    ///   · 每个集合按枚举数值升序输出，保证同一状态编码结果唯一；
    ///   · 未知 key 读取时忽略（向前兼容）；越界枚举值读取时过滤（向下兼容）；
    ///   · 语法错误 / 非整数 / 未来版本（&gt; <see cref="CurrentVersion"/>）拒绝解码并给出错误。
    ///
    /// 【迁移】无版本头（如 <c>weapons=0,1;frames=0</c>）视为 v0 旧档，
    /// 按相同 key 读取并自动迁移到 v1；缺失的 milestones 视为空集。
    /// </summary>
    public static class RoguelikeUnlockCodec
    {
        /// <summary>当前存档结构版本。</summary>
        public const int CurrentVersion = 1;

        public const char PairSeparator = ';';

        public const char ListSeparator = ',';

        public const char KeySeparator = '=';

        /// <summary>把解锁状态编码成确定性字符串。</summary>
        public static string Encode(RoguelikeUnlockState state)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));

            var builder = new StringBuilder(96);
            builder.Append('v').Append(CurrentVersion.ToString(CultureInfo.InvariantCulture));

            var weapons = new List<int>(state.UnlockedWeapons.Count);
            foreach (RoguelikeWeaponId id in state.UnlockedWeapons)
                weapons.Add((int)id);
            weapons.Sort();
            AppendIds(builder, "weapons", weapons);

            var frames = new List<int>(state.UnlockedFrames.Count);
            foreach (BreakFrameId id in state.UnlockedFrames)
                frames.Add((int)id);
            frames.Sort();
            AppendIds(builder, "frames", frames);

            var attachments = new List<int>(state.UnlockedAttachments.Count);
            foreach (AttachmentId id in state.UnlockedAttachments)
                attachments.Add((int)id);
            attachments.Sort();
            AppendIds(builder, "attachments", attachments);

            var milestones = new List<int>(state.AchievedMilestones.Count);
            foreach (RoguelikeMilestone milestone in state.AchievedMilestones)
                milestones.Add((int)milestone);
            milestones.Sort();
            AppendIds(builder, "milestones", milestones);

            return builder.ToString();
        }

        /// <summary>尝试解码字符串；失败时 <paramref name="state"/> 为 null 并给出原因。</summary>
        public static bool TryDecode(string raw, out RoguelikeUnlockState state, out string error)
        {
            state = null;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(raw))
            {
                error = "解锁字符串为空";
                return false;
            }

            string[] tokens = raw.Trim().Split(PairSeparator);
            if (tokens.Length == 0)
            {
                error = "解锁字符串缺少字段";
                return false;
            }

            int version;
            int startIndex;
            string header = tokens[0].Trim();
            if (header.Length > 1 && (header[0] == 'v' || header[0] == 'V'))
            {
                if (!int.TryParse(
                        header.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out version))
                {
                    error = "版本号非法：" + header;
                    return false;
                }

                if (version < 0)
                {
                    error = "版本号不能为负：" + version.ToString(CultureInfo.InvariantCulture);
                    return false;
                }

                if (version > CurrentVersion)
                {
                    error = "存档版本过新：" + version.ToString(CultureInfo.InvariantCulture);
                    return false;
                }

                startIndex = 1;
            }
            else
            {
                // 无版本头 = v0 旧档，走迁移路径。
                version = 0;
                startIndex = 0;
            }

            var candidate = new RoguelikeUnlockState();

            for (int i = startIndex; i < tokens.Length; i++)
            {
                string token = tokens[i].Trim();
                if (token.Length == 0)
                    continue;

                int separator = token.IndexOf(KeySeparator);
                if (separator <= 0)
                {
                    error = "字段格式非法：" + token;
                    return false;
                }

                string key = token.Substring(0, separator).Trim();
                string value = token.Substring(separator + 1).Trim();
                if (key.Length == 0)
                {
                    error = "字段名为空：" + token;
                    return false;
                }

                switch (key)
                {
                    case "weapons":
                    {
                        if (!TryParseIds(value, out List<int> ids, out error))
                            return false;
                        for (int k = 0; k < ids.Count; k++)
                        {
                            if (Enum.IsDefined(typeof(RoguelikeWeaponId), ids[k]))
                                candidate.Unlock((RoguelikeWeaponId)ids[k]);
                        }

                        break;
                    }

                    case "frames":
                    {
                        if (!TryParseIds(value, out List<int> ids, out error))
                            return false;
                        for (int k = 0; k < ids.Count; k++)
                        {
                            if (Enum.IsDefined(typeof(BreakFrameId), ids[k]))
                                candidate.Unlock((BreakFrameId)ids[k]);
                        }

                        break;
                    }

                    case "attachments":
                    {
                        if (!TryParseIds(value, out List<int> ids, out error))
                            return false;
                        for (int k = 0; k < ids.Count; k++)
                        {
                            if (Enum.IsDefined(typeof(AttachmentId), ids[k]))
                                candidate.Unlock((AttachmentId)ids[k]);
                        }

                        break;
                    }

                    case "milestones":
                    {
                        if (!TryParseIds(value, out List<int> ids, out error))
                            return false;
                        for (int k = 0; k < ids.Count; k++)
                        {
                            if (Enum.IsDefined(typeof(RoguelikeMilestone), ids[k]))
                                candidate.UnlockMilestoneRaw((RoguelikeMilestone)ids[k]);
                        }

                        break;
                    }

                    default:
                        // 未知字段忽略：向前兼容（新版本新增字段时旧版本仍可读）。
                        break;
                }
            }

            // version 0 → 1 的迁移已完成字段等价读取（v0 只有前三个集合）；
            // 若以后 v1 增加新默认规则，在此按 version 分支补齐即可。
            state = candidate;
            return true;
        }

        /// <summary>尝试解码字符串（不关心错误原因）。</summary>
        public static bool TryDecode(string raw, out RoguelikeUnlockState state)
        {
            return TryDecode(raw, out state, out _);
        }

        static void AppendIds(StringBuilder builder, string key, List<int> ids)
        {
            builder.Append(PairSeparator).Append(key).Append(KeySeparator);
            for (int i = 0; i < ids.Count; i++)
            {
                if (i > 0)
                    builder.Append(ListSeparator);
                builder.Append(ids[i].ToString(CultureInfo.InvariantCulture));
            }
        }

        static bool TryParseIds(string value, out List<int> ids, out string error)
        {
            ids = new List<int>();
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(value))
                return true;

            string[] parts = value.Split(ListSeparator);
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i].Trim();
                if (part.Length == 0)
                    continue;

                if (!int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id))
                {
                    error = "列表项不是整数：" + part;
                    ids = null;
                    return false;
                }

                if (id < 0)
                {
                    error = "列表项不能为负：" + part;
                    ids = null;
                    return false;
                }

                ids.Add(id);
            }

            return true;
        }
    }
}
