using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PirateCrew.Core;
using PirateCrew.Fx;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// 启动伤害数字实验室录制：**直接打开正式 Battle 场景**（默认关卡本体）并进 Play；逐帧读回、落盘、
    /// 退出由运行期临时挂上的 <see cref="DamageNumberLabDriver"/> 负责。
    ///
    /// 【为什么不在编辑态把驱动写进场景】正式场景受折叠态契约保护（场景 = 一个 Prefab 实例，不许有裸对象），
    /// 驱动只能活在 Play 期。进 Play 会重载域：待办落 SessionState（跨域重载存活），由
    /// <c>InitializeOnLoadMethod</c> 的轮询在 Play 开始后把驱动挂上去。磁盘上的 Battle.unity 一个字节都不动。
    ///
    /// 用法（要图形设备，**不带 -nographics / -quit**；拍完编辑器自己退出）：
    /// <code>
    /// PC3D_DMG_LAB_DIR=&lt;绝对目录&gt; Unity.exe -projectPath &lt;工程&gt;
    ///   -executeMethod PirateCrew.EditorTools.DamageNumberLabCapture.Capture -logFile -
    /// </code>
    /// </summary>
    public static class DamageNumberLabCapture
    {
        const string LogTag = "[DamageNumberLabCapture]";
        const string DirEnv = "PC3D_DMG_LAB_DIR";
        const string SessionKey = "PirateCrew.Fx.DamageNumberLab.Pending";

        public static void Capture()
        {
            string dir = Environment.GetEnvironmentVariable(DirEnv);
            if (string.IsNullOrEmpty(dir))
            {
                Debug.LogError(LogTag + " 需要环境变量 " + DirEnv + "=&lt;绝对目录&gt;。");
                EditorApplication.Exit(2);
                return;
            }

            EditorSceneManager.OpenScene(SceneNames.PathOf("Battle"), OpenSceneMode.Single);
            SessionState.SetString(SessionKey, Path.GetFullPath(dir));
            EditorApplication.EnterPlaymode();
        }

        /// <summary>每次域重载后重新挂轮询（静态回调不跨域重载）。</summary>
        [InitializeOnLoadMethod]
        static void Install()
        {
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying)
                return;

            string dir = SessionState.GetString(SessionKey, string.Empty);
            if (string.IsNullOrEmpty(dir))
                return;
            SessionState.SetString(SessionKey, string.Empty);

            new GameObject("DamageNumberLabDriver").AddComponent<DamageNumberLabDriver>().Begin(dir);
        }
    }
}
