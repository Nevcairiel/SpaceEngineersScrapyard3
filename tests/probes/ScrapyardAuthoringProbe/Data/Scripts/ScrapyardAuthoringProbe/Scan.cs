using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.AuthoringProbe
{
    public sealed partial class Probe
    {
        private IMyCubeGrid _selected;
        private Survey _survey;
        private Vector3D _min, _max;
        private int _until;
        private readonly List<BoundingBoxD> _nearby = new List<BoundingBoxD>();

        private void Scan(bool distant = false)
        {
            _selected = null;
            _survey = null;
            _nearby.Clear();
            Ask(Request.Scan, distant);
        }

        private void DisplayHit(IMyCubeGrid grid, Vector3I point, bool known, string serverResult)
        {
            var block = known ? grid.GetCubeBlock(point) : null;
            if (_tool == 0 || _tool == 2)
            {
                var survey = new Survey();
                survey.Read(grid);
                if (survey.Main != null)
                {
                    _min = survey.Min;
                    _max = survey.Max;
                    _survey = survey;
                    _selected = survey.Main;
                    _until = _ticks + 600;
                }
                LogSurvey("scan", survey);
                string compare = serverResult == survey.Summary() ? "" : "\nLocal " + survey.Summary();
                Show(Choice() + " | " + serverResult + compare);
                return;
            }
            if (block == null)
            {
                Show("Grid hit without a block at " + point);
                return;
            }
            var terminal = block.FatBlock as IMyTerminalBlock;
            var pad = new Vector3D(0.52);
            _min = ((Vector3D)block.Min - pad) * grid.GridSize;
            _max = ((Vector3D)block.Max + pad) * grid.GridSize;
            _until = _ticks + 600;
            _selected = grid;
            if (_tool == 3)
            {
                // A bounded rendering trial, not an actual processing rule.
                var seen = new HashSet<IMySlimBlock> { block };
                for (int x = -1; x <= 1; x++)
                    for (int y = -1; y <= 1; y++)
                        for (int z = -1; z <= 1; z++)
                        {
                            var other = grid.GetCubeBlock(point + new Vector3I(x, y, z));
                            if (other == null || !seen.Add(other) || _nearby.Count >= 12) continue;
                            _nearby.Add(new BoundingBoxD(((Vector3D)other.Min - pad) * grid.GridSize,
                                ((Vector3D)other.Max + pad) * grid.GridSize));
                        }
            }
            Show(Choice() + "\n" + block.BlockDefinition.Id
                + (_tool == 3 ? "\nNeighbour boxes: " + _nearby.Count : "")
                + (terminal == null ? "" : "\n" + terminal.CustomName));
        }

        private static IMySlimBlock HitBlock(IMyCubeGrid grid, IHitInfo hit, out Vector3I point)
        {
            point = grid.WorldToGridInteger(hit.Position - hit.Normal * 0.01f);
            var block = grid.GetCubeBlock(point);
            if (block != null)
                return block;
            // A wheel's collision shape can extend beyond its occupied cells.
            // Use the sole block only if it fills the entire grid's cell bounds.
            block = grid.GetCubeBlock(grid.Min);
            if (block == null || block.Min != grid.Min || block.Max != grid.Max)
                return null;
            point = block.Min;
            return block;
        }

        private static IHitInfo FirstHit(Vector3D from, Vector3D to, IMyEntity ignore)
        {
            var hits = new List<IHitInfo>();
            MyAPIGateway.Physics.CastRay(from, to, hits);
            IHitInfo nearest = null;
            foreach (var hit in hits)
            {
                if (hit.HitEntity == null || hit.HitEntity == ignore)
                    continue;
                if (nearest == null || hit.Fraction < nearest.Fraction)
                    nearest = hit;
            }
            return nearest;
        }

        private static void LogSurvey(string name, Survey survey)
        {
            string points = "";
            foreach (var point in survey.Points)
                points += " " + (point.Wheel ? "wheel-" : "") + point.Kind +
                    (point.Kind == "clear" ? "" : "=" + Math.Round(point.Gap * 1000));
            Log(name + " " + survey.Summary().Replace('\n', ' ') + " skipped=" + survey.Skipped
                + " floorsBeforeTerrain=" + survey.FloorAboveTerrain + " mm:" + points);
        }

        private static void Line(Vector3D a, Vector3D b, Vector4 colour)
        {
            var d = b - a;
            double length = d.Length();
            if (length > 0.001)
                MyTransparentGeometry.AddLineBillboard(MyStringId.GetOrCompute("WhiteDot"), colour,
                    a, (Vector3)(d / length), (float)length, 0.025f);
        }

        private static void Box(MatrixD world, Vector3D min, Vector3D max, Vector4 colour)
        {
            for (int i = 0; i < 8; i++)
            {
                var p = new Vector3D((i & 1) == 0 ? min.X : max.X,
                    (i & 2) == 0 ? min.Y : max.Y, (i & 4) == 0 ? min.Z : max.Z);
                Vector3D a = Vector3D.Transform(p, world);
                if ((i & 1) == 0) Line(a, a + world.Right * (max.X - min.X), colour);
                if ((i & 2) == 0) Line(a, a + world.Up * (max.Y - min.Y), colour);
                if ((i & 4) == 0) Line(a, a + world.Backward * (max.Z - min.Z), colour);
            }
        }

        public override void Draw()
        {
            if (!_chat || _selected == null)
                return;
            try
            {
                if (_ticks >= _until || _selected.Closed || _selected.MarkedForClose)
                {
                    _selected = null;
                    return;
                }
                var world = _selected.WorldMatrix;
                var colour = new Vector4(0.1f, 0.85f, 1, 1);
                foreach (var box in _nearby)
                    Box(world, box.Min, box.Max, new Vector4(1, 0.55f, 0.05f, 1));
                Box(world, _min, _max, colour);
                var anchor = (_max + _min) * 0.5;
                anchor.Y = _max.Y + 0.25;
                var centre = Vector3D.Transform(anchor, world);
                Line(centre, centre + world.Right * 2, new Vector4(1, 0, 0, 1));
                Line(centre, centre + world.Up * 2, new Vector4(0, 1, 0, 1));
                Line(centre, centre + world.Forward * 2, new Vector4(0, 0, 1, 1));
                if (_survey == null)
                    return;
                foreach (var sample in _survey.Points)
                {
                    var tint = sample.Kind == "terrain" ? new Vector4(0.1f, 1, 0.1f, 1)
                        : sample.Kind == "grid" ? new Vector4(1, 0.55f, 0.05f, 1) : new Vector4(0.8f, 0.15f, 0.2f, 1);
                    var p = sample.Surface + world.Up * 0.05;
                    Line(p - world.Right * 0.16, p + world.Right * 0.16, tint);
                    Line(p - world.Forward * 0.16, p + world.Forward * 0.16, tint);
                    Line(p, p + world.Up * 0.25, tint);
                }
            }
            catch (Exception e) { _selected = null; Log("draw failed " + e); }
        }
    }
}
