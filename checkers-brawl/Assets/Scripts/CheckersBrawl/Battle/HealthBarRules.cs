namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 选中单位小血条的像素规则（纯 C#，无头可测）。
    ///
    /// 【形态】32×4 艺术像素的填充条 + 1 像素深色外框，显示在单位头顶。
    /// 填充按整数像素取整——半像素会让像素画血条出现锯齿边。
    /// </summary>
    public static class HealthBarRules
    {
        /// <summary>血条内宽（艺术像素）。</summary>
        public const int BarWidthPixels = 32;

        /// <summary>血条内高（艺术像素）。</summary>
        public const int BarHeightPixels = 4;

        /// <summary>外框厚（艺术像素）。</summary>
        public const int BorderPixels = 1;

        /// <summary>血量比例（0–1）；坏数据不除零。</summary>
        public static float FillFraction(int health, int maxHealth)
        {
            if (maxHealth <= 0)
                return 0f;
            if (health <= 0)
                return 0f;
            if (health >= maxHealth)
                return 1f;
            return (float)health / maxHealth;
        }

        /// <summary>填充像素数（整数，四舍五入；满血 = 内宽，空血 = 0）。</summary>
        public static int FillPixels(int health, int maxHealth, int widthPixels = BarWidthPixels)
        {
            int width = widthPixels > 0 ? widthPixels : 1;
            float fraction = FillFraction(health, maxHealth);
            if (fraction <= 0f)
                return 0;
            if (fraction >= 1f)
                return width;
            return System.Math.Min(width, (int)System.Math.Round(fraction * width));
        }
    }
}
