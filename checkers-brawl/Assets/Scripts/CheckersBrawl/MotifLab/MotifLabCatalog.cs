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
                "真实极光算法星幕 + Blender断裂冰川群岛",
                "多切片极光帘幕射线步进与抖动星野 + Blender锯齿冰崖/块状冰塔/悬浮碎冰/霜云絮 + 次表面青蓝透光与雪花"),
            new Entry(
                "autumn-torii",
                "暮秋红叶幽庭",
                "Blender有机苔岩孤岛 + 深度岸线静水池",
                "Blender翘角鸟居/扭枝红枫/雪见灯笼 + 按深度实算贴岸涟漪与落瓣水波 + 金属与焦点勾玉描边分级"),
            new Entry(
                "ink-shanshui",
                "水墨丹青意境",
                "Blender斧劈皴奇峰 + 立体体积流云",
                "宣纸淡墨与青绿丹青皴崖 + 反宇飞檐朱砂观云亭与悬崖迎客松 + 云海同源三层立体体积流云与浮峰"),
            new Entry(
                "desert-sandsea",
                "炽沙风蚀台",
                "Blender雅丹群岛 + 交互式高度场沙痕RT",
                "风波流沙海与石英日耀闪光 + Blender雅丹群岛/曲拱/沙裙 + 棋子跳落压坑、滑沙拖痕与滚石实时压印RT（槽底AO/侧推浅金沙棱/风蚀缓平）+ 漫天风沙"),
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
