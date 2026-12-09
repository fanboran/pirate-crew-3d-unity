using UnityEngine;

namespace CheckersBrawl.MotifLab
{
    /// <summary>
    /// 纯 C# 算法化印刷电路板（PCB）布线图生成器（无头验证台可直测）：
    /// 为各独立高低差浮岛按真实 PCB 语法生成「芯片焊盘 → 主干并行多股总线（正交 + 45° 倒角）→ 信号扇出线 → 过孔（Via）」，
    /// 并同步编码拓扑流相，使电路纹理随统一电流脉冲协同流动。
    /// </summary>
    public static class MotifLabPcbGenerator
    {
        public const float ArenaWorldWidth = 24.0f;
        public const float ArenaWorldDepth = 20.0f;

        public const byte ClassSubstrate = 0;
        public const byte ClassSeam = 64;
        public const byte ClassFineTrace = 145;
        public const byte ClassBranchBus = 205;
        public const byte ClassTrunkBus = 255;

        /// <summary>生成无头可测的 PCB 栅格缓冲：R=走线等级、G=拓扑流相、B=焊盘过孔高亮权。</summary>
        public static void GeneratePcbGrid(
            int width,
            int height,
            out byte[] traceClass,
            out byte[] flowPhase,
            out byte[] viaBoost)
        {
            int count = width * height;
            traceClass = new byte[count];
            flowPhase = new byte[count];
            viaBoost = new byte[count];

            // 五座宽敞且隔沟相望的错层 PCB 岛屿世界中心与内圈范围（对应 CyberGridDemo 扩展尺寸与大跨度鸿沟）
            RouteIslandBoard(width, height, 0.0f, 0.0f, 5.0f, 4.2f, 0.0f, 0.0f, -1.5f, 1.3f, true,
                traceClass, flowPhase, viaBoost);
            RouteIslandBoard(width, height, -7.9f, 1.1f, 5.6f, 5.2f, -7.3f, 0.5f, -9.2f, 2.5f, false,
                traceClass, flowPhase, viaBoost);
            RouteIslandBoard(width, height, 7.9f, -1.0f, 5.8f, 5.2f, 7.3f, -0.4f, 9.3f, -2.4f, false,
                traceClass, flowPhase, viaBoost);
            RouteIslandBoard(width, height, 0.2f, 6.9f, 5.6f, 3.8f, 0.2f, 6.2f, 0.2f, 7.7f, false,
                traceClass, flowPhase, viaBoost);
            RouteIslandBoard(width, height, 0.4f, -6.7f, 5.6f, 3.8f, 0.4f, -6.0f, 0.4f, -7.5f, false,
                traceClass, flowPhase, viaBoost);
        }

        static void RouteIslandBoard(
            int width,
            int height,
            float islandWx,
            float islandWz,
            float innerSpanX,
            float innerSpanZ,
            float padWx,
            float padWz,
            float chipWx,
            float chipWz,
            bool isCoreIsland,
            byte[] traceClass,
            byte[] flowPhase,
            byte[] viaBoost)
        {
            int xMin = WorldToTexelX(width, islandWx - innerSpanX * 0.5f);
            int xMax = WorldToTexelX(width, islandWx + innerSpanX * 0.5f);
            int zMin = WorldToTexelZ(height, islandWz - innerSpanZ * 0.5f);
            int zMax = WorldToTexelZ(height, islandWz + innerSpanZ * 0.5f);

            int padX = WorldToTexelX(width, padWx);
            int padZ = WorldToTexelZ(height, padWz);
            int chipX = WorldToTexelX(width, chipWx);
            int chipZ = WorldToTexelZ(height, chipWz);

            // 岛内主板分块细沟槽框
            DrawRectBorder(width, height, xMin + 2, zMin + 2, (xMax - xMin) - 4, (zMax - zMin) - 4,
                ClassSeam, 0f, traceClass, flowPhase);

            // 主焊盘外框与四角过孔
            int padR = isCoreIsland ? 14 : 12;
            DrawRectBorder(width, height, padX - padR, padZ - padR, padR * 2, padR * 2,
                ClassTrunkBus, 6f, traceClass, flowPhase);
            StampViaPad(width, height, padX - padR, padZ - padR, 2, ClassTrunkBus, 6f, traceClass, flowPhase, viaBoost);
            StampViaPad(width, height, padX + padR, padZ - padR, 2, ClassTrunkBus, 6f, traceClass, flowPhase, viaBoost);
            StampViaPad(width, height, padX - padR, padZ + padR, 2, ClassTrunkBus, 6f, traceClass, flowPhase, viaBoost);
            StampViaPad(width, height, padX + padR, padZ + padR, 2, ClassTrunkBus, 6f, traceClass, flowPhase, viaBoost);

            // 水平 3 股并行主干总线（每股独立成线带清晰暗缝隔离，沿正交语法贯穿左右边缘金手指）
            int[] laneOff = { -4, 0, 4 };
            for (int i = 0; i < laneOff.Length; i++)
            {
                int off = laneOff[i];
                RouteOctilinear(width, height, padX + padR, padZ + off, xMax - 2, padZ + off,
                    1, ClassTrunkBus, 12f, traceClass, flowPhase);
                RouteOctilinear(width, height, padX - padR, padZ + off, xMin + 2, padZ + off,
                    1, ClassTrunkBus, 12f, traceClass, flowPhase);
                StampViaPad(width, height, xMax - 2, padZ + off, 1, ClassTrunkBus, 28f, traceClass, flowPhase, viaBoost);
                StampViaPad(width, height, xMin + 2, padZ + off, 1, ClassTrunkBus, 28f, traceClass, flowPhase, viaBoost);
            }

            // 芯片/核心区向主焊盘与岛边沿扇出的 45° 倒角分支走线
            for (int k = -2; k <= 2; k++)
            {
                int sx = k == 0 ? 1 : (k > 0 ? 1 : -1);
                int tx0 = chipX + k * 4;
                int tz0 = chipZ;
                int elbowZ = padZ + (chipZ >= padZ ? 15 : -15) + Mathf.Abs(k) * (chipZ >= padZ ? 2 : -2);
                int targetX = Mathf.Clamp(padX + k * 5, xMin + 4, xMax - 4);

                float d1 = RouteOctilinear(width, height, tx0, tz0, tx0, elbowZ,
                    1, ClassBranchBus, 18f + Mathf.Abs(k) * 3f, traceClass, flowPhase);
                float d2 = RouteOctilinear(width, height, tx0, elbowZ, targetX, elbowZ,
                    1, ClassFineTrace, d1, traceClass, flowPhase);
                float d3 = RouteOctilinear(width, height, targetX, elbowZ, targetX, padZ + (chipZ >= padZ ? padR : -padR),
                    1, ClassFineTrace, d2, traceClass, flowPhase);
                StampViaPad(width, height, targetX, elbowZ, 1, ClassBranchBus, d2, traceClass, flowPhase, viaBoost);

                // 外侧金手指边界扇出线
                int outerZ = chipZ >= padZ ? zMax - 3 : zMin + 3;
                float de = RouteOctilinear(width, height, tx0 + sx * 3, chipZ, tx0 + sx * 3, outerZ,
                    1, ClassFineTrace, d3, traceClass, flowPhase);
                StampViaPad(width, height, tx0 + sx * 3, outerZ, 1, ClassBranchBus, de, traceClass, flowPhase, viaBoost);
            }

            // 对侧边沿规整 45° 扇出并行信号线（无孤立杂点，全部起点到过孔焊盘）
            int oppDir = chipZ >= padZ ? -1 : 1;
            for (int k = 0; k < 4; k++)
            {
                int startX = padX - 10 + k * 6;
                int startZ = padZ + oppDir * padR;
                int endZ = oppDir > 0 ? zMax - 4 : zMin + 4;
                int midZ = (startZ + endZ) / 2;
                int endX = Mathf.Clamp(startX + (k < 2 ? -5 : 5), xMin + 4, xMax - 4);
                float d0 = RouteOctilinear(width, height, startX, startZ, startX, midZ,
                    1, ClassFineTrace, 22f + k * 2f, traceClass, flowPhase);
                float d1 = RouteOctilinear(width, height, startX, midZ, endX, endZ,
                    1, ClassFineTrace, d0, traceClass, flowPhase);
                StampViaPad(width, height, endX, endZ, 1, ClassBranchBus, d1, traceClass, flowPhase, viaBoost);
            }
        }

        /// <summary>生成点过滤（Point）与世界坐标精准对齐的 RGBA32 电路板贴图。</summary>
        public static Texture2D CreatePcbTexture(int width = 384, int height = 320)
        {
            GeneratePcbGrid(width, height, out byte[] traceClass, out byte[] flowPhase, out byte[] viaBoost);
            var pixels = new Color32[width * height];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(traceClass[i], flowPhase[i], viaBoost[i], 255);

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: true)
            {
                name = "Cyber_ProceduralPcbTex",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            return tex;
        }

        static int WorldToTexelX(int width, float wx)
        {
            float u = Mathf.Clamp01(wx / ArenaWorldWidth + 0.5f);
            return Mathf.Clamp(Mathf.RoundToInt(u * (width - 1)), 0, width - 1);
        }

        static int WorldToTexelZ(int height, float wz)
        {
            float v = Mathf.Clamp01(wz / ArenaWorldDepth + 0.5f);
            return Mathf.Clamp(Mathf.RoundToInt(v * (height - 1)), 0, height - 1);
        }

        static float RouteOctilinear(
            int width,
            int height,
            int x0,
            int z0,
            int x1,
            int z1,
            int thickness,
            byte cls,
            float startDist,
            byte[] traceClass,
            byte[] flowPhase)
        {
            int x = x0;
            int z = z0;
            float dist = startDist;
            int maxSteps = width + height;
            for (int step = 0; step < maxSteps; step++)
            {
                StampBrush(width, height, x, z, thickness, cls, dist, traceClass, flowPhase);
                if (x == x1 && z == z1)
                    break;

                int dx = x1 - x;
                int dz = z1 - z;
                int sx = dx == 0 ? 0 : (dx > 0 ? 1 : -1);
                int sz = dz == 0 ? 0 : (dz > 0 ? 1 : -1);

                if (sx != 0 && sz != 0)
                {
                    x += sx;
                    z += sz;
                    dist += 1.4142f;
                }
                else
                {
                    x += sx;
                    z += sz;
                    dist += 1.0f;
                }
            }
            return dist;
        }

        static void StampBrush(
            int width,
            int height,
            int cx,
            int cz,
            int radius,
            byte cls,
            float dist,
            byte[] traceClass,
            byte[] flowPhase)
        {
            int half = radius - 1;
            byte phase = DistToPhaseByte(dist);
            for (int ox = -half; ox <= half; ox++)
            {
                for (int oz = -half; oz <= half; oz++)
                {
                    int x = cx + ox;
                    int z = cz + oz;
                    if ((uint)x >= (uint)width || (uint)z >= (uint)height)
                        continue;
                    int idx = z * width + x;
                    if (cls >= traceClass[idx])
                    {
                        traceClass[idx] = cls;
                        flowPhase[idx] = phase;
                    }
                }
            }
        }

        static void StampViaPad(
            int width,
            int height,
            int cx,
            int cz,
            int radius,
            byte cls,
            float dist,
            byte[] traceClass,
            byte[] flowPhase,
            byte[] viaBoost)
        {
            byte phase = DistToPhaseByte(dist);
            for (int ox = -radius; ox <= radius; ox++)
            {
                for (int oz = -radius; oz <= radius; oz++)
                {
                    int x = cx + ox;
                    int z = cz + oz;
                    if ((uint)x >= (uint)width || (uint)z >= (uint)height)
                        continue;
                    int idx = z * width + x;
                    if (cls >= traceClass[idx])
                    {
                        traceClass[idx] = cls;
                        flowPhase[idx] = phase;
                    }
                    bool inner = Mathf.Abs(ox) <= radius - 1 && Mathf.Abs(oz) <= radius - 1;
                    viaBoost[idx] = inner ? (byte)255 : (byte)160;
                }
            }
        }

        static void DrawRectBorder(
            int width,
            int height,
            int x0,
            int z0,
            int rectW,
            int rectH,
            byte cls,
            float baseDist,
            byte[] traceClass,
            byte[] flowPhase)
        {
            RouteOctilinear(width, height, x0, z0, x0 + rectW, z0, 1, cls, baseDist, traceClass, flowPhase);
            RouteOctilinear(width, height, x0 + rectW, z0, x0 + rectW, z0 + rectH, 1, cls, baseDist, traceClass, flowPhase);
            RouteOctilinear(width, height, x0 + rectW, z0 + rectH, x0, z0 + rectH, 1, cls, baseDist, traceClass, flowPhase);
            RouteOctilinear(width, height, x0, z0 + rectH, x0, z0, 1, cls, baseDist, traceClass, flowPhase);
        }

        static byte DistToPhaseByte(float dist)
        {
            float wrapped = Mathf.Repeat(dist / 64f, 1f);
            return (byte)Mathf.Clamp(Mathf.RoundToInt(wrapped * 255f), 0, 255);
        }
    }
}
