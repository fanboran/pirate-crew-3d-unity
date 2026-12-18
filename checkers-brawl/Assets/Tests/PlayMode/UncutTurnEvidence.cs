using System;
using System.Collections.Generic;
using System.IO;
using CheckersBrawl.Battle;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.UI;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.Tests
{
    /// <summary>只读取当前生产镜头/棋子/HUD。摄影 HUD 相机不参与任何投影或可见性判据。</summary>
    internal sealed class UncutTurnEvidence : IDisposable
    {
        readonly Camera _world;
        readonly BattleController _battle;
        readonly Canvas _canvas;
        readonly StreamWriter _camera, _hud;
        readonly Dictionary<int, (int Off, int Samples)> _seen = new Dictionary<int, (int, int)>();
        readonly Dictionary<int, (int Start, int CenterOut, int BodyOut, int Samples)> _air =
            new Dictionary<int, (int, int, int, int)>();
        string _lastHud;

        internal UncutTurnEvidence(string output, Camera world, BattleController battle, Canvas canvas)
        {
            _world = world;
            _battle = battle;
            _canvas = canvas;
            _camera = new StreamWriter(Path.Combine(output, "projection.tsv")) { AutoFlush = true };
            _hud = new StreamWriter(Path.Combine(output, "hud.tsv")) { AutoFlush = true };
            _camera.WriteLine("frame\tvideo_seconds\tcamera\tcamera_xyz\tcamera_euler\tortho_size\tpixel_zoom" +
                "\tteam\tseat\tunit\talive\tgrounded\tworld_center\tcenter_px_and_depth\tcenter_in_frame\tbody_extent_intersects_frame");
            _hud.WriteLine("frame\tvideo_seconds\tvisible_hud_text");
        }

        internal CrewBase Pawn(int team, int id)
        {
            var members = _battle.GetTeam(team)?.Characters;
            if (members == null) return null;
            foreach (var pawn in members)
                if (pawn != null && pawn.CrewId == id) return pawn;
            return null;
        }

        int Seat(CrewBase pawn)
        {
            if (pawn == null) return 0;
            var members = _battle.GetTeam(pawn.TeamIndex)?.Characters;
            if (members == null) return 0;
            for (int i = 0; i < members.Count; i++)
                if (ReferenceEquals(members[i], pawn)) return i + 1;
            return 0;
        }

        internal Vector3 Project(Vector3 p)
        {
            Vector3 screen = _world.WorldToScreenPoint(p);
            Vector2 px = PixelScaleContract.ViewToZoomed(screen, _world.pixelRect.center,
                Mathf.Max(1f, PixelartZoom.Current));
            return new Vector3(px.x, px.y, screen.z);
        }

        internal bool CenterVisible(Vector3 p) => p.z > _world.nearClipPlane && p.z < _world.farClipPlane &&
            _world.pixelRect.Contains((Vector2)p);

        bool BodyIntersects(CrewBase pawn)
        {
            Vector3 h = pawn.WorldHalfExtents;
            float minX = float.PositiveInfinity, minY = float.PositiveInfinity;
            float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
            for (int corner = 0; corner < 8; corner++)
            {
                var p = Project(pawn.PhysicsCenter + new Vector3((corner & 1) == 0 ? h.x : -h.x,
                    (corner & 2) == 0 ? h.y : -h.y, (corner & 4) == 0 ? h.z : -h.z));
                if (p.z < _world.nearClipPlane || p.z > _world.farClipPlane) continue;
                minX = Mathf.Min(minX, p.x);
                maxX = Mathf.Max(maxX, p.x);
                minY = Mathf.Min(minY, p.y);
                maxY = Mathf.Max(maxY, p.y);
            }
            Rect view = _world.pixelRect;
            return minX <= view.xMax && maxX >= view.xMin && minY <= view.yMax && maxY >= view.yMin;
        }

        internal string Describe(int team, int id, Vector3? eventWorld = null)
        {
            var pawn = Pawn(team, id);
            if (pawn == null && !eventWorld.HasValue) return $"team={team} seat=unknown unit={id}";
            Vector3 at = eventWorld ?? pawn.PhysicsCenter;
            Vector3 px = Project(at);
            var seen = _seen.TryGetValue(id, out var frames) ? frames : default;
            string seat = pawn != null ? Seat(pawn).ToString() : "unknown";
            string air = _air.TryGetValue(id, out var fall)
                ? $" airborne_from={fall.Start} air_clipped_center={fall.CenterOut}/{fall.Samples} air_body_out={fall.BodyOut}/{fall.Samples}"
                : " airborne_samples=0";
            return $"team={team} seat={seat} unit={id} world={Triple(at)} px_and_depth={Triple(px)} " +
                $"point_in_frame={CenterVisible(px)} earlier_center_out_frames={seen.Off}/{seen.Samples}" + air;
        }

        internal string WorldPoint(Vector3 p)
        {
            var px = Project(p);
            return $"world={Triple(p)} px_and_depth={Triple(px)} point_in_frame={CenterVisible(px)}";
        }

        internal void Frame(int frame, int fps)
        {
            string lead = FormattableString.Invariant(
                $"{frame:00000}\t{frame / (double)fps:F3}\t{_world.name}\t{Triple(_world.transform.position)}\t{Triple(_world.transform.eulerAngles)}\t{_world.orthographicSize:F2}\t{PixelartZoom.Current:F2}");
            foreach (var pawn in _battle.AllCrews)
            {
                if (pawn == null) continue;
                Vector3 px = Project(pawn.PhysicsCenter);
                bool center = CenterVisible(px);
                bool intersects = BodyIntersects(pawn);
                _camera.WriteLine(lead + $"\t{pawn.TeamIndex}\t{Seat(pawn)}\t{pawn.CrewId}\t{pawn.Alive}\t" +
                    $"{pawn.IsGrounded}\t{Triple(pawn.PhysicsCenter)}\t{Triple(px)}\t{center}\t{intersects}");
                if (!pawn.Alive) continue;
                _seen.TryGetValue(pawn.CrewId, out var seen);
                _seen[pawn.CrewId] = (seen.Off + (center ? 0 : 1), seen.Samples + 1);
                if (pawn.IsGrounded)
                {
                    _air.Remove(pawn.CrewId);
                }
                else
                {
                    if (!_air.TryGetValue(pawn.CrewId, out var air)) air.Start = frame;
                    _air[pawn.CrewId] = (air.Start, air.CenterOut + (center ? 0 : 1),
                        air.BodyOut + (intersects ? 0 : 1), air.Samples + 1);
                }
            }

            var visible = new List<string>();
            foreach (var graphic in _canvas.GetComponentsInChildren<MaskableGraphic>(false))
            {
                if (!graphic.isActiveAndEnabled || graphic.canvasRenderer.cull ||
                    graphic.canvasRenderer.GetInheritedAlpha() <= .04f) continue;
                string text = UiTextUtil.GetText(graphic);
                if (!string.IsNullOrWhiteSpace(text))
                    visible.Add(graphic.name + "=" + text.Replace("\r", "").Replace("\n", " / ").Replace("\t", " "));
            }
            string current = visible.Count > 0 ? string.Join(" | ", visible) : "(none)";
            if (string.Equals(current, _lastHud, StringComparison.Ordinal)) return;
            _lastHud = current;
            _hud.WriteLine(FormattableString.Invariant($"{frame:00000}\t{frame / (double)fps:F3}\t{current}"));
        }

        static string Triple(Vector3 p) => FormattableString.Invariant($"{p.x:F2},{p.y:F2},{p.z:F2}");

        public void Dispose()
        {
            _hud.Dispose();
            _camera.Dispose();
        }
    }
}
