using System;
using System.IO;
using CheckersBrawl.Rendering.Pixelart;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CheckersBrawl.EditorTools.SceneKits
{
    /// <summary>只出图时独立取景；正式场景仍使用游戏的 30° PostLine 相机。</summary>
    public static class SunfallCapture
    {
        const string Tag = "[Sunfall] ";

        public static void BuildAndCapture()
        {
            int status = 0;
            try
            {
                BuildAndVerify();
            }
            catch (Exception err)
            {
                Debug.LogException(err);
                status = 1;
            }
            if (Application.isBatchMode) EditorApplication.Exit(status);
        }

        public static void BuildAndVerify()
        {
            SunfallBaker.Build();
            EditorSceneManager.OpenScene(SunfallBaker.Scene);
            var rig = Object.FindObjectOfType<PixelartCameraRig>();
            if (rig == null) throw new InvalidDataException(Tag + "重开场景失败");
            var camera = rig.GetComponent<Camera>();
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../temp/sunfall-anvil"));
            Directory.CreateDirectory(folder);
            Shot(camera, rig, folder, "whole", 0, 0, 7.75f, 33, 45, 21.35f, 3200, 1960);
            Shot(camera, rig, folder, "plan", 0, 0, 2, 87, 45, 24, 3000, 2160);
            Shot(camera, rig, folder, "ford", -2, -2, 3.35f, 30, 45, 7.5f, 1920, 1080);
            Shot(camera, rig, folder, "bridge", -6.16f, 11.94f, 5.12f, 30, 45, 7.5f, 1920, 1080);
            Shot(camera, rig, folder, "anvil", -6.16f, 11.94f, 5.12f, 30, 45, 5f, 1920, 1080);
            Shot(camera, rig, folder, "crater", -9.7f, 18, 10.7f, 24, 45, 9.25f, 2160, 1440);
            Shot(camera, rig, folder, "west", -16, .5f, 3.4f, 30, 45, 7.5f, 1920, 1080);
            Shot(camera, rig, folder, "east", 15, 1.7f, 3.7f, 30, 45, 7.5f, 1920, 1080);
            Shot(camera, rig, folder, "delta", 4.2f, -13, 2.2f, 30, 45, 7.5f, 1920, 1080);
            Debug.Log(Tag + "实机抓帧完成：" + folder);
            SunfallAudit.Verify();
        }

        static void Shot(Camera cam, PixelartCameraRig rig, string dir, string name,
            float u, float v, float y, float pitch, float yaw, float halfHeight, int w, int h)
        {
            Vector3 center = SunfallBaker.Center;
            var target = new Vector3(center.x - (u+v)*.70710678f, y, center.z + (u-v)*.70710678f);
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var prev = RenderTexture.active;
            var image = new Texture2D(w,h, TextureFormat.RGB24, false);
            try
            {
                rig.deriveOrthographicSize = false;
                cam.transform.position = target + PixelartPilotScene.CameraDirection(pitch, yaw)*55;
                cam.transform.LookAt(target);
                cam.targetTexture = rt;
                cam.orthographicSize = halfHeight;
                cam.aspect = w / (float) h;
                rig.SendMessage("Update");
                rig.PushLightGlobals();
                cam.Render();
                cam.Render();
                RenderTexture.active = rt;
                image.ReadPixels(new Rect(0,0,w,h), 0,0);
                image.Apply();
                string path = Path.Combine(dir,name + ".png");
                File.WriteAllBytes(path, image.EncodeToPNG());
                Debug.Log(Tag + name + " / PostLine " + rig.RenderWidth + "x" + rig.RenderHeight + " → " + path);
            }
            finally
            {
                cam.targetTexture = null;
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(image);
            }
        }
    }
}
