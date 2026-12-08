using System;

namespace CheckersBrawl.MotifLab
{
    /// <summary>
    /// 多母题表现力合集（MotifLab）的条目元信息目录（纯 C#，无头可测）。
    /// </summary>
    public static class MotifLabCatalog
    {
        /// <summary>单个实验示例的声明元数据。</summary>
        public readonly struct Entry
        {
            public readonly string Id;
            public readonly string Title;
            public readonly string MotifName;
            public readonly string Summary;

            public Entry(string id, string title, string motifName, string summary)
            {
                Id = id;
                Title = title;
                MotifName = motifName;
                Summary = summary;
            }
        }

        /// <summary>首批代表性示例清单（顺序即切换顺位）。</summary>
        public static readonly Entry[] Entries =
        {
            new Entry(
                "cyber-grid",
                "虚拟网络战棋台",
                "洛克人EXE网络空间",
                "红蓝 EXE 发光方格阵 + 银白 Y2K 倒角台 + 箭头斜坡/Warp 接入台 + Mystery Data 结晶"),
            new Entry(
                "gel-bio",
                "凝胶软体实验室",
                "半透明生物凝胶与光学透射",
                "屏幕折射 + 假次表面透光 + 内部包裹核 + 重球砸落体积守恒颤动"),
            new Entry(
                "geothermal-ash",
                "地热火山锻炉",
                "暗调玄武岩与炽热熔岩海",
                "阶梯熔岩流 + 六棱玄武岩柱岛 + 像素热浪空气扭曲 + 火星余烬"),
            new Entry(
                "stained-atrium",
                "琉璃太阳神殿",
                "白玉金铜花窗光学圣殿",
                "彩色透明琉璃拼格 + 方向光实时彩色地面投影 + 像素体积光柱"),
        };

        /// <summary>按 id 查索引；未找到返回 -1。</summary>
        public static int IndexOf(string id)
        {
            if (string.IsNullOrEmpty(id))
                return -1;
            for (int i = 0; i < Entries.Length; i++)
            {
                if (string.Equals(Entries[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }
    }
}
