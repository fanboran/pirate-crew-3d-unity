using UnityEditor;
using UnityEditor.SceneManagement;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// 启动伤害数字实验室录制：打开专用场景并进 Play；逐帧读回/落盘/退出由场景里的
    /// <see cref="PirateCrew.Fx.DamageNumberLabDriver"/> 负责（RenderTexture 直读，
    /// 不依赖 ScreenCapture）。
    /// </summary>
    public static class DamageNumberLabCapture
    {
        const string LabScene = "Assets/Scenes/Lab/DamageNumberLab.unity";

        public static void Capture()
        {
            EditorSceneManager.OpenScene(LabScene, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }
    }
}
