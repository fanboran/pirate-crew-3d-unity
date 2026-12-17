using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    internal sealed class GifRecorderBehaviour : MonoBehaviour
    {
        public bool Recording;
        public string TargetDir;
        public int FrameIndex;
        public float SampleInterval = 0.045f;
        public int MaxFrames = 140;
        float _nextCaptureTime;
        readonly StringBuilder _stamps = new StringBuilder();

        public void Begin(string dir)
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
            Directory.CreateDirectory(dir);
            TargetDir = dir;
            FrameIndex = 0;
            _nextCaptureTime = Time.time;
            _stamps.Clear();
            Recording = true;
        }

        public void End()
        {
            if (!Recording) return;
            Recording = false;
            if (!string.IsNullOrEmpty(TargetDir))
                File.WriteAllText(Path.Combine(TargetDir, "frames.txt"), _stamps.ToString(), new UTF8Encoding(false));
        }

        void LateUpdate()
        {
            if (!Recording) return;
            if (FrameIndex >= MaxFrames)
            {
                End();
                return;
            }
            if (Time.time + 0.0001f < _nextCaptureTime)
                return;
            _nextCaptureTime = Time.time + SampleInterval;

            string name = string.Format(CultureInfo.InvariantCulture, "frame_{0:D4}.png", FrameIndex);
            ThrowReviewCapture.CaptureToPng(Path.Combine(TargetDir, name));
            _stamps.AppendFormat(CultureInfo.InvariantCulture, "{0} {1:F4}\n", FrameIndex, Time.time);
            FrameIndex++;
        }
    }
}
