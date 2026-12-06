using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CheckersBrawl.Data.Levels
{
    /// <summary>
    /// 关卡资产库——运行时/工具读取关卡数据的**唯一入口**。两条来源，一个视图：
    ///
    ///   ① **Unity 资产**（编辑器与播放器）：<see cref="Resources.Load{T}(string)"/>
    ///      取 <see cref="LevelCatalog"/> 清单，资产是加载路径上的唯一真源。
    ///   ② **golden JSON**（无头验证台 / 批处理工具）：读
    ///      <c>Assets/Data/Levels/_golden/*.json</c>——与资产逐字段同源（由迁移器同一次写出），
    ///      是"数据外化"的文本锚点，也是 diff 可读的评审面。
    ///
    /// 【为什么两条来源不是双真源】① 是加载通道，② 是同一份数据的文本渲染。门禁
    /// <c>LevelAssetTests.Assets_MatchGoldenJson</c> 逐字节钉住"清单里的资产 == golden JSON"，
    /// 所以两条通道不可能分叉。无头环境没有 AssetDatabase，② 是唯一能让纯 C# 测试
    /// 断言关卡语义的路径。
    ///
    /// 【静态缓存与复位】惰性加载一次并缓存（关卡数据是只读常量语义）。关闭 Domain Reload 时
    /// 静态字段跨播放存活，故由 <c>PendingLevel.ResetStatics</c>（唯一入口的 ResetStatics 阶段）
    /// 调 <see cref="Reset"/> 清空。
    /// </summary>
    public static class LevelAssetLibrary
    {
        /// <summary>加载来源（诊断/测试用）。</summary>
        public enum Source
        {
            /// <summary>还没加载。</summary>
            None = 0,

            /// <summary>Unity 资产清单。</summary>
            UnityAssets = 1,

            /// <summary>golden JSON。</summary>
            GoldenJson = 2,

            /// <summary>两条都没取到（构建配置错误）。</summary>
            Empty = 3,
        }

        /// <summary>golden JSON 目录的一次读取结果（诊断拼接用）。</summary>
        sealed class GoldenRead
        {
            /// <summary>目录里的 *.json 文件数（目录不存在 = 0）。</summary>
            public int Files;

            /// <summary>解析并入库的关数。</summary>
            public int Loaded;

            /// <summary>读不出 / 解析失败的文件及原因（空 = 全部读入）。</summary>
            public readonly List<string> Problems = new List<string>();
        }

        static bool _loaded;
        static bool _skipUnityAssets;
        static Source _source = Source.None;
        static string _diagnostic = string.Empty;

        static readonly List<LevelAssetPayload> _levels = new List<LevelAssetPayload>();
        static readonly Dictionary<int, LevelAssetPayload> _levelByNumber = new Dictionary<int, LevelAssetPayload>();

        /// <summary>已加载数据的来源。</summary>
        public static Source LoadedFrom => _loaded ? _source : Source.None;

        /// <summary>最近一次加载的诊断文本（缺清单 / 读到几个文件 / JSON 语法错误）。</summary>
        public static string Diagnostic => _diagnostic;

        /// <summary>
        /// 工程内的 <c>Assets/Data</c> 绝对路径（无头工具与测试定位 golden JSON 用）；
        /// 找不到返回 null（不抛）。
        /// </summary>
        public static string DataRootPath => FindDataRoot();

        /// <summary>全部关卡载荷（按关卡号升序）。</summary>
        public static IReadOnlyList<LevelAssetPayload> Levels
        {
            get
            {
                EnsureLoaded();
                return _levels;
            }
        }

        /// <summary>
        /// 已加载关卡里的最小关卡号（库里没有关卡时为 0）。需要「现役关卡号范围」的调用方按它和
        /// <see cref="MaxLevelNumber"/> 取值，不写死常量——范围跟着库里的关卡走。
        /// </summary>
        public static int MinLevelNumber
        {
            get
            {
                EnsureLoaded();
                int min = int.MaxValue;
                for (int i = 0; i < _levels.Count; i++)
                {
                    if (_levels[i].levelNumber < min)
                        min = _levels[i].levelNumber;
                }
                return min == int.MaxValue ? 0 : min;
            }
        }

        /// <summary>已加载关卡里的最大关卡号（库里没有关卡时为 0）。</summary>
        public static int MaxLevelNumber
        {
            get
            {
                EnsureLoaded();
                int max = int.MinValue;
                for (int i = 0; i < _levels.Count; i++)
                {
                    if (_levels[i].levelNumber > max)
                        max = _levels[i].levelNumber;
                }
                return max == int.MinValue ? 0 : max;
            }
        }

        /// <summary>按关卡号取关卡载荷。</summary>
        public static bool TryGetLevel(int levelNumber, out LevelAssetPayload payload)
        {
            EnsureLoaded();
            return _levelByNumber.TryGetValue(levelNumber, out payload);
        }

        /// <summary>清空缓存（唯一入口的 ResetStatics 阶段调用）。</summary>
        public static void Reset()
        {
            _loaded = false;
            _source = Source.None;
            _diagnostic = string.Empty;
            _levels.Clear();
            _levelByNumber.Clear();
        }

        /// <summary>
        /// 强制走 golden JSON（跳过 Unity 资产通道）。给"要验证兜底通道本身"的工具与测试用；
        /// 传 <c>false</c> 恢复默认（先试资产清单）。
        /// </summary>
        public static void ForceGoldenJsonOnly(bool goldenJsonOnly)
        {
            _skipUnityAssets = goldenJsonOnly;
            Reset();
        }

        // ------------------------------------------------------------------
        // 加载
        // ------------------------------------------------------------------

        static void EnsureLoaded()
        {
            if (_loaded)
                return;
            _loaded = true;

            LevelCatalog catalog = _skipUnityAssets ? null : TryLoadCatalog();
            if (catalog != null)
            {
                InstallFromCatalog(catalog);
                _source = Source.UnityAssets;
                _diagnostic = string.Format("Unity 资产清单：{0} 张关卡", _levels.Count);
                return;
            }

            GoldenRead golden = LoadFromGoldenJson();
            if (golden.Loaded > 0)
            {
                _source = Source.GoldenJson;
                _diagnostic = string.Format("golden JSON：{0} 张关卡", _levels.Count) + UnreadSuffix(golden);
                return;
            }

            _source = Source.Empty;
            _diagnostic = "未取到任何关卡数据（Unity 资产清单缺失，且 golden JSON 不可读）" + UnreadSuffix(golden);
            // 静默落 Empty 会把"数据没装上"（构建配置错误）伪装成"0 关卡的合法空库"，
            // 故障一路推迟到选关页空白才现形——必须当场留痕（EnsureLoaded 每进程只走到这里一次，不刷日志）。
            global::CheckersBrawl.Core.Log.Error("[LevelAssetLibrary] " + _diagnostic);
        }

        /// <summary>
        /// 未读入文件的诊断后缀（全部读入 = 空串）：读到的关数对不上目录里的文件数时，
        /// 点名是哪些文件、为什么。失败项随读取结果带回、在这里拼进最终诊断——
        /// 读取途中直接写 <see cref="_diagnostic"/> 会被成功分支的汇总覆写，丢掉的关就没了痕迹。
        /// </summary>
        static string UnreadSuffix(GoldenRead golden)
        {
            if (golden.Problems.Count == 0)
                return string.Empty;

            return string.Format("；目录里 {0} 个 *.json，{1} 个未读入：{2}",
                golden.Files, golden.Problems.Count, string.Join("；", golden.Problems));
        }

        /// <summary>
        /// 取 Unity 资产清单。<c>Resources.Load</c> 是原生 ECall：无头验证台没有 Unity 运行时，
        /// 调用必抛 <c>SecurityException</c>——这不是错误路径，正是"无头环境下退回 golden JSON"
        /// 的判据（见 harness README「能力边界」）。
        /// </summary>
        static LevelCatalog TryLoadCatalog()
        {
            try
            {
                return Resources.Load<LevelCatalog>(LevelAssetSchema.CatalogResourcePath);
            }
            catch (Exception)
            {
                return null;
            }
        }

        static void InstallFromCatalog(LevelCatalog catalog)
        {
            IReadOnlyList<LevelDefinition> levels = catalog.Levels;
            for (int i = 0; i < levels.Count; i++)
            {
                LevelDefinition asset = levels[i];
                if (asset != null)
                    AddLevel(asset.Data);
            }

            SortByLevelNumber();
        }

        static GoldenRead LoadFromGoldenJson()
        {
            var read = new GoldenRead();

            string dataRoot = FindDataRoot();
            if (dataRoot == null)
                return read;

            read = LoadGoldenDir(Path.Combine(dataRoot, "Levels", "_golden"));
            if (read.Loaded > 0)
                SortByLevelNumber();
            return read;
        }

        /// <summary>逐个读入目录下的 *.json；读不出 / 解析失败的文件记进 <see cref="GoldenRead.Problems"/>。</summary>
        static GoldenRead LoadGoldenDir(string dir)
        {
            var read = new GoldenRead();
            if (!Directory.Exists(dir))
                return read;

            string[] paths = Directory.GetFiles(dir, "*.json");
            Array.Sort(paths, StringComparer.Ordinal);
            read.Files = paths.Length;

            for (int i = 0; i < paths.Length; i++)
            {
                string json;
                try
                {
                    json = File.ReadAllText(paths[i]);
                }
                catch (IOException e)
                {
                    read.Problems.Add("读取失败：" + paths[i] + "（" + e.Message + "）");
                    continue;
                }

                LevelAssetPayload payload = LevelAssetJson.ReadLevel(json);
                if (payload == null)
                {
                    read.Problems.Add("解析失败：" + paths[i]);
                    continue;
                }
                AddLevel(payload);
                read.Loaded++;
            }
            return read;
        }

        static void AddLevel(LevelAssetPayload payload)
        {
            if (payload == null)
                return;

            if (_levelByNumber.ContainsKey(payload.levelNumber))
            {
                // 关卡号是选关/按号线取数据的键：重复号会让后到者顶掉号索引里的先到者，
                // 而 _levels 列表里两者并存——按号线取与按列表遍历将看到不同的数据集，
                // 必须留痕而不是静默顶掉。
                global::CheckersBrawl.Core.Log.Warn("[LevelAssetLibrary] 关卡号重复: " + payload.levelNumber
                    + "（assetName=" + payload.assetName + "），后到者将顶掉号索引里的先到者");
            }

            _levels.Add(payload);
            _levelByNumber[payload.levelNumber] = payload;
        }

        static void SortByLevelNumber()
        {
            _levels.Sort((a, b) => a.levelNumber.CompareTo(b.levelNumber));
        }

        // ------------------------------------------------------------------
        // 路径发现
        // ------------------------------------------------------------------

        /// <summary>
        /// 找工程内的 <c>Assets/Data</c> 目录。编辑器/播放器里取当前工作目录，
        /// 无头验证台里从程序集所在目录向上走到仓库根（两种部署都能命中）。
        /// 找不到返回 null（不抛——数据缺失由 <see cref="Diagnostic"/> 与校验器报告）。
        /// </summary>
        static string FindDataRoot()
        {
            string[] roots =
            {
                AppContext.BaseDirectory,
                Directory.GetCurrentDirectory(),
            };

            for (int i = 0; i < roots.Length; i++)
            {
                DirectoryInfo dir = TryDirectory(roots[i]);
                while (dir != null)
                {
                    string direct = Path.Combine(dir.FullName, "Assets", "Data");
                    if (Directory.Exists(direct))
                        return direct;

                    string nested = Path.Combine(dir.FullName, "checkers-brawl", "Assets", "Data");
                    if (Directory.Exists(nested))
                        return nested;

                    dir = dir.Parent;
                }
            }
            return null;
        }

        static DirectoryInfo TryDirectory(string path)
        {
            try
            {
                return string.IsNullOrEmpty(path) ? null : new DirectoryInfo(path);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
