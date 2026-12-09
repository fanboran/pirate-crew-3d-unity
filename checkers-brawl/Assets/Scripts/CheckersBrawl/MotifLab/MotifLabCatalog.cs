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
            new Entry(
                "aurora-glacier",
                "极光冰川秘境",
                "极夜双色极光与切面寒冰",
                "正对镜头流动极光星幕 + 不规则多面浮冰台与晶尖 + 霜雪内裂折射与雪花粒子"),
            new Entry(
                "autumn-torii",
                "暮秋红叶幽庭",
                "夕照微澜水池与朱木鸟居",
                "暖琥珀斜阳 + 暗墨倒影静水池波纹 + 朱漆鸟居/石灯与飘落红枫叶"),
            new Entry(
                "origami-pop",
                "立体折纸绘本",
                "暖米彩纸纹理与半调漫画阴影",
                "手绘纸纤维肌理 + 屏幕空间网点排线阴影 + 折叠山峰、风车与绘本对峙棋子"),
            new Entry(
                "ink-shanshui",
                "水墨丹青意境",
                "宣纸留白与斧劈皴流动云雾",
                "宣纸淡墨台面 + 斧劈皴喀斯特山崖 + 朱砂点缀方亭 + 双层流动水墨云雾"),
            new Entry(
                "neon-synthwave",
                "霓虹雨夜都会",
                "午夜湿滑天台水洼与斜雨",
                "发光窗格高层天台 + 霓虹反光沥青水洼及雨点涟漪 + 水塔灯箱与斜飞像素雨丝"),
            new Entry(
                "desert-sandsea",
                "炽沙蜃楼古城",
                "正午风波流沙海与古砂岩阶坛",
                "风蚀流沙波纹及石英日耀闪光 + 阶梯砂岩金字塔与双塔方尖碑 + 漫天风沙"),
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
