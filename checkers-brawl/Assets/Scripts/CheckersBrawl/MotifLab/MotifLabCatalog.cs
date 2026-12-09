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
                "数字矩阵浮岛战台",
                "正对01数字雨 + 五层无坡道PCB浮岛",
                "下落绿色01数字雨 + 5层高低差PCB浮岛与红蓝对峙 + 略慢流动绿色PostLine描边"),
            new Entry(
                "gel-bio",
                "凝胶软体特性展台",
                "纯白台基 + 四类软体物理与折射同台对比",
                "纯白扁平白模基座 + 压扁回弹垫/摇摆果冻柱/弹跳拉压球/行波涟漪盘同台展示"),
            new Entry(
                "geothermal-ash",
                "地热火山锻炉",
                "暗调玄武岩与炽热熔岩海",
                "阶梯熔岩流 + 六棱玄武岩柱岛 + 像素热浪空气扭曲 + 火星余烬"),
            new Entry(
                "stained-atrium",
                "琉璃太阳神殿",
                "古典石阶花窗光学圣殿",
                "多层柱基台阶与白玉方砖 + 方石壁柱窗框 + 方向光实时彩色石板投影"),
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
