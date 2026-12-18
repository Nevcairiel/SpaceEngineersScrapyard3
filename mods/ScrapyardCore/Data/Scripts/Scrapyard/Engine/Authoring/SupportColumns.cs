using System;
using System.Collections.Generic;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // Candidate positions only. Occupied cells include hollow models and the empty corners of tyres.
    internal sealed class SupportColumns
    {
        private struct Region
        {
            public Vector3D Centre, X, Y, Z, Panel, EdgeA, EdgeB, Base;
            public double Depth;
            public bool Wheel, Gear, Connector, Solid;
        }

        private struct Probe
        {
            public Vector3D Point;
            public double Depth, Distance;
            public Tyre Wheel;
            public bool Priority;
        }

        internal sealed class Tyre
        {
            public Vector3D Hub, Axle;
            public long Grid;
            public Vector3I Cell;
            public bool Unique;
            public double Radius;
        }

        // Physics returns a grid id. A wheel on a separate one-block
        // grid is unambiguous even where the tread protrudes past its cell.
        internal static List<Tyre> WheelProbes(LiveGroup group, out int total)
        {
            total = 0;
            var probes = new List<Tyre>();
            foreach (var grid in group.Grids)
            {
                foreach (var block in grid.Data.Blocks)
                {
                    if (!grid.Wheels.Contains(block.Min)) continue;
                    if (++total > WheelSurvey.Limit) continue;
                    var box = GridBoxes.OfBlock(grid.Data, block);
                    probes.Add(new Tyre
                    {
                        Hub = Vector3D.Transform((Vector3D)box.Center, grid.World),
                        Axle = AxleOf(grid, block), Grid = grid.Id, Cell = block.Min,
                        Unique = grid.Data.Blocks.Count == 1,
                        Radius = Math.Max(box.Size.X, Math.Max(box.Size.Y, box.Size.Z)) * 0.5
                    });
                }
            }
            return probes;
        }

        private static Vector3D AxleOf(LiveGrid grid, BlockData block)
        {
            return Vector3D.TransformNormal((Vector3D)Base6Directions.GetIntVector(block.Up), grid.World)
                * block.Size.Y * (grid.Data.Large ? GridBoxes.LargeCell : GridBoxes.SmallCell);
        }

        private readonly Vector3D _down, _right, _along, _origin;
        private readonly bool _binned;
        private readonly List<Probe> _pool = new List<Probe>();
        public BoundingBoxD Bounds = BoundingBoxD.CreateInvalid();
        public string Failure;

        public SupportColumns(LiveGroup group, Vector3D down)
        {
            _down = down;
            var main = group.Grids[0];
            int blocks = 0;
            foreach (var grid in group.Grids)
            {
                blocks += grid.Data.Blocks.Count;
                if (grid.Data.Blocks.Count > main.Data.Blocks.Count ||
                    (grid.Data.Blocks.Count == main.Data.Blocks.Count && grid.Id < main.Id)) main = grid;
            }
            _origin = main.World.Translation;
            Vector3D side = Vector3D.Cross(main.World.Forward, down);
            if (side.LengthSquared() < 0.01) side = Vector3D.Cross(main.World.Up, down);
            _right = Vector3D.Normalize(side);
            _along = Vector3D.Cross(down, _right);

            // Limit detailed work on large builds to the lowest two regions per
            // footprint bin, plus wheels and attachment blocks wherever they are.
            foreach (var grid in group.Grids)
            {
                var box = grid.SupportBounds();
                if (!box.HasValue) { Failure = MeasureDetail.MissingGeometry; return; }
                var local = new BoundingBoxD(box.Value.Min, box.Value.Max);
                for (int i = 0; i < 8; i++) Bounds.Include(Vector3D.Transform(local.GetCorner(i), grid.World));
            }
            var extent = BoundingBoxD.CreateInvalid();
            for (int i = 0; i < 8; i++) extent.Include(Project(Bounds.GetCorner(i)));
            _binned = blocks > 128;
            var bins = new Region[128];
            int wheels = 0, fittings = 0;
            foreach (var grid in group.Grids)
            {
                foreach (var block in grid.Data.Blocks)
                {
                    var box = GridBoxes.OfBlock(grid.Data, block);
                    var item = new Region {
                        Centre = Vector3D.Transform((Vector3D)box.Center, grid.World),
                        X = grid.World.Right * box.Size.X, Y = grid.World.Up * box.Size.Y,
                        Z = grid.World.Backward * box.Size.Z, Wheel = grid.Wheels.Contains(block.Min),
                        Gear = block.Type == "LandingGear", Connector = block.Type == "ShipConnector",
                        Solid = grid.SolidCells.Contains(block.Min)
                    };
                    if (item.Gear || item.Wheel)
                    {
                        item.Base = -AxleOf(grid, block);
                        if (item.Gear)
                        {
                            item.EdgeA = Vector3D.TransformNormal((Vector3D)Base6Directions.GetIntVector(block.Forward), grid.World)
                                * block.Size.Z * (grid.Data.Large ? GridBoxes.LargeCell : GridBoxes.SmallCell);
                            item.EdgeB = Vector3D.Normalize(Vector3D.Cross(item.EdgeA, item.Base))
                                * block.Size.X * (grid.Data.Large ? GridBoxes.LargeCell : GridBoxes.SmallCell);
                        }
                    }
                    else if (block.Subtype != null && block.Subtype.IndexOf("ArmorPanel", StringComparison.Ordinal) >= 0)
                    {
                        var local = Vector3D.Cross((Vector3D)Base6Directions.GetIntVector(block.Forward),
                            (Vector3D)Base6Directions.GetIntVector(block.Up));
                        double cell = grid.Data.Large ? 2.5 : 0.5;
                        item.Panel = Vector3D.TransformNormal(local, grid.World) * cell;
                        item.EdgeA = Vector3D.TransformNormal((Vector3D)Base6Directions.GetIntVector(block.Forward), grid.World) * cell;
                        item.EdgeB = Vector3D.TransformNormal((Vector3D)Base6Directions.GetIntVector(block.Up), grid.World) * cell;
                    }
                    item.Depth = Depth(item.Centre) + Half(item);
                    if (item.Wheel && ++wheels > 8) { Failure = MeasureDetail.TooManyWheels; return; }
                    if ((item.Gear || item.Connector) && ++fittings > 32)
                    { Failure = MeasureDetail.TooManyAttachments; return; }
                    if (!_binned || item.Wheel || item.Gear || item.Connector) Expand(item);
                    else
                    {
                        var p = Project(item.Centre) - extent.Min;
                        int index = 2 * (Bin(p.X, extent.Size.X) + 8 * Bin(p.Z, extent.Size.Z));
                        if (Before(item, bins[index]))
                        {
                            bins[index + 1] = bins[index];
                            bins[index] = item;
                        }
                        else if (Before(item, bins[index + 1])) bins[index + 1] = item;
                    }
                }
            }
            foreach (var bin in bins) if (bin.X != Vector3D.Zero) Expand(bin);
        }

        private static int Bin(double position, double size) => Math.Max(0, Math.Min(7, (int)(8 * position / size)));

        private Vector3D Project(Vector3D p) =>
            new Vector3D(Vector3D.Dot(p - _origin, _right), 0, Vector3D.Dot(p - _origin, _along));

        private double Depth(Vector3D p) => Vector3D.Dot(p - _origin, _down);
        private double Half(Region r) => 0.5 * (Math.Abs(Vector3D.Dot(r.X, _down)) +
            Math.Abs(Vector3D.Dot(r.Y, _down)) + Math.Abs(Vector3D.Dot(r.Z, _down)));

        private bool Earlier(Vector3D p, Vector3D q)
        {
            var a = Project(p);
            var b = Project(q);
            return a.X != b.X ? a.X < b.X : a.Z != b.Z ? a.Z < b.Z : Depth(p) > Depth(q);
        }

        private bool Before(Region a, Region b)
        {
            // A slight tilt can put empty corners of neighbouring slopes
            // a few millimetres below a solid foot in the same bin.
            double left = a.Depth + (a.Solid ? 0.05 : 0);
            double right = b.Depth + (b.Solid ? 0.05 : 0);
            return b.X == Vector3D.Zero || left > right || (left == right && Earlier(a.Centre, b.Centre));
        }

        private void Add(Vector3D p, double bonus = 0, bool priority = false, Tyre wheel = null)
        {
            _pool.Add(new Probe { Point = p, Depth = Depth(p) + bonus, Priority = priority, Distance = 16,
                Wheel = wheel });
        }

        private void Expand(Region r)
        {
            var centre = r.Centre + _down * Half(r);
            // Keep centre coverage when the low regions have already been thinned.
            if (r.Wheel)
            {
                double radius = Math.Max(r.X.Length(), Math.Max(r.Y.Length(), r.Z.Length())) * 0.5;
                Add(r.Centre + _down * radius, _binned ? 0.105 : 0, true,
                    new Tyre { Hub = r.Centre, Axle = -r.Base });
                return;
            }
            var face = r.X;
            if (Alignment(r.Y) > Alignment(face)) face = r.Y;
            if (Alignment(r.Z) > Alignment(face)) face = r.Z;
            // A solid foot among hollow slopes deserves a centre probe only
            // while that face is level enough to reach the resting window.
            bool tilted = Half(r) - 0.5 * Math.Abs(Vector3D.Dot(face, _down)) > 0.006;
            // Hollow models can still have a narrow central support when
            // tilted. Their cell vertices need not contain any geometry.
            double centreBonus = r.Solid ? (tilted ? 0 : 0.26) : 0.105;
            Add(centre, _binned ? centreBonus : 0, r.Gear);
            if (r.Gear)
            {
                var axis = r.X.LengthSquared() > r.Z.LengthSquared() ? r.X : r.Z;
                if (r.Y.LengthSquared() > axis.LengthSquared()) axis = r.Y;
                Add(centre + axis * 0.29, 0, true);
                Add(centre - axis * 0.29, 0, true);
                // A tipped gear can rest on the shoulder of the foot near
                // either end or on the narrower mounting plate at the top.
                if (Alignment(r.Base) < 0.85)
                {
                    var end = r.EdgeA * (Vector3D.Dot(_down, r.EdgeA) > 0 ? 0.26 : -0.26);
                    var shoulder = r.Centre + r.Base * 0.25 + end;
                    Add(shoulder, 0, true);
                    Add(shoulder + r.EdgeB * 0.23, 0, true);
                    Add(shoulder - r.EdgeB * 0.23, 0, true);
                    var mount = r.Centre - r.Base * 0.43;
                    Add(mount + r.EdgeA * 0.12, 0, true);
                    Add(mount - r.EdgeA * 0.12, 0, true);
                }
            }
            if (r.Connector)
            {
                double radius = Math.Min(r.X.Length(), Math.Min(r.Y.Length(), r.Z.Length())) * 0.55;
                for (int i = 0; i < 8; i++)
                {
                    double angle = i * Math.PI / 4;
                    Add(centre + radius * (_right * Math.Cos(angle) + _along * Math.Sin(angle)), 0, true);
                }
            }
            var low = r.Centre + face * (Vector3D.Dot(face, _down) > 0 ? 0.49 : -0.49);
            if (r.Panel != Vector3D.Zero)
            {
                var rim = r.Centre + r.Panel * 0.48;
                var a = r.EdgeA * (Vector3D.Dot(_down, r.EdgeA) > 0 ? 0.48 : -0.48);
                var b = r.EdgeB * (Vector3D.Dot(_down, r.EdgeB) > 0 ? 0.48 : -0.48);
                Add(rim + a + b, 0, true);
                Add(rim + a, 0, true);
                Add(rim + b, 0, true);
            }
            Edge(low, r.X);
            Edge(low, r.Y);
            Edge(low, r.Z);
            // On a compound tilt the low point can be a single vertex.
            // Stay just inside it even on a large cell.
            bool lowCorner = tilted && (_binned || r.Solid);
            double inset = lowCorner ? 0.003 : 0.014;
            var x = Inset(r.X, inset);
            var y = Inset(r.Y, inset);
            var z = Inset(r.Z, inset);
            for (int i = 0; i < 8; i++)
            {
                var corner = r.Centre + ((i & 1) == 0 ? x : -x) + ((i & 2) == 0 ? y : -y) + ((i & 4) == 0 ? z : -z);
                double rise = r.Depth - Depth(corner);
                if (rise <= 0.16) Add(corner, lowCorner && rise < 0.006 ? 0.06 : 0);
            }
        }

        private static Vector3D Inset(Vector3D axis, double inset) => axis * (0.5 - inset / axis.Length());
        private double Alignment(Vector3D axis) => Math.Abs(Vector3D.Dot(axis, _down)) / axis.Length();

        private void Edge(Vector3D low, Vector3D axis)
        {
            if (Alignment(axis) > 0.65) return;
            // Small armour panels can be only a few centimetres thick.
            Add(low + axis * 0.48, 0.045);
            Add(low - axis * 0.48, 0.045);
            Add(low + axis * 0.33, 0.045);
            Add(low - axis * 0.33, 0.045);
            Add(low + axis * 0.20, 0.045);
            Add(low - axis * 0.20, 0.045);
        }

        public bool Next(out Vector3D point, out Tyre wheel)
        {
            point = Vector3D.Zero;
            wheel = null;
            double best = double.MinValue;
            foreach (var p in _pool)
            {
                if (p.Distance < 0.0004) continue;
                // Spread readings over separate patches without losing low edges.
                double rank = p.Depth + Math.Min(0.38, Math.Sqrt(p.Distance) * 0.26) + (p.Priority ? 0.42 : 0);
                if (rank > best || (rank == best && Earlier(p.Point, point)))
                { point = p.Point; best = rank; wheel = p.Wheel; }
            }
            if (best == double.MinValue) return false;
            for (int i = 0; i < _pool.Count; i++)
            {
                var p = _pool[i];
                var d = p.Point - point;
                double distance = (d - _down * Vector3D.Dot(d, _down)).LengthSquared();
                if (distance < p.Distance) { p.Distance = distance; _pool[i] = p; }
            }
            return true;
        }
    }
}
