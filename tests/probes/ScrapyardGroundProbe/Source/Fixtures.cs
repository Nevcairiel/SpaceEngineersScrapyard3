using System;
using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game.Authoring;
using Scrapyard.Game.Directing;
using Scrapyard.Game.Planning;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace GroundProbe
{
    internal sealed class Plane : ITerrain
    {
        private readonly bool _bump;
        internal Plane(bool bump = false) { _bump = bump; }
        public double SampleStep => 5;
        public Vector3D UpAt(Vector3D p) => Vector3D.Up;
        public Vector3D SurfaceAt(Vector3D p)
        {
            double y = _bump ? p.Z * Math.Tan(20 * Math.PI / 180) : 0;
            var q = new Vector3D(p.X,y,p.Z);
            return _bump && q.LengthSquared() <= 4 ? q + Vector3D.Up * 30 : q;
        }
    }

    internal sealed class Sphere : ITerrain
    {
        public Vector3D Centre;
        public double Radius;
        public double SampleStep { get; set; }
        public Vector3D UpAt(Vector3D p) => Vector3D.Normalize(p-Centre);
        public Vector3D SurfaceAt(Vector3D p) => Centre + Radius * UpAt(p);
    }

    internal static class Fixtures
    {
        internal const int Live = 29, End = Live + 31 * 32;
        internal static readonly string[] Names = { "GP Silo", "GP Bridge", "GP Dirt", "GP Deck" };
        internal static int Fixture(int row) => (row-Live)/4 % 4;
        internal static bool Loaded(int row) => row >= Live && (row-Live)/16 % 2 == 1;
        internal static Arm Mode(int row) => row < Live ? Arm.D : (Arm)(((row-Live) + (row-Live)/32) % 4);
        internal static bool Local(int step, Arm arm) => step > 0 && step < 7 && (arm == Arm.C || arm == Arm.D);

        internal static void RequireMap(double large, double small)
        {
            Bits.Need(small > 0 && large > small,"Map requires two distinct planet radii");
            Bits.Need(GroundSamples.StepFor(large) == 5,"Largest planet requires a 5 m sampling step");
        }

        internal static StructureDef Box(float width, float height, float length, bool building)
        {
            var min = new Vector3(-width/2,0,-length/2);
            return new StructureDef { MaxSlope = 90, MaxHeightVariation = 1000,
                Piece = new PieceMeasure { HasStatic = building, Box = new BoundingBox(min,min + new Vector3(width,height,length)) } };
        }
        internal static Snapshot Synthetic(bool vehicle)
        {
            var d = vehicle ? Box(10,4,10,false) : Box(6,2,6,true);
            if (vehicle)
            {
                d.MaxSlope = 25; d.MaxHeightVariation = 0.5f;
                d.Piece.Box = new BoundingBox(new Vector3(-13,0,-5),new Vector3(-3,4,5));
                d.GroundOffset = 8.5f;
            }
            else
            {
                foreach (float low in new[] { 3f, 0.7f, 1.5f })
                    d.Piece.Grids.Add(new GridMeasure { Blocks = 1, Box =
                        new BoundingBox(new Vector3(11,low,9),new Vector3(17,5,14)) });
                d.GroundOffset = -5;
            }
            return new Snapshot { Def = d, Planet = vehicle ? -2 : -1,
                Site = new Vector3D(0,300,0), Facing = new Vector3D(-1,0,0), Name = vehicle ? "reach" : "burial" };
        }

        internal static float Offset(int row, int step, float start)
        {
            if (row == 20) return new[] { -5f,-1f,-0.75f,-0.5f,-0.25f,0f,0.25f,0.25f }[step];
            if (row == 21) return new[] { 8.5f,8.75f,9f,8.75f,8.5f,8.25f,8.75f,8.75f }[step];
            if (row == 23 || row == 24) return start + (step < 6 && step % 2 == 0 ? 0f : 0.01f);
            float value = start;
            for (int i=1; i<=Math.Min(6,step); i++) value = Bits.Step(value,i <= 3 ? 1 : -1);
            return value;
        }

        internal static Meter Terrain(long id)
        {
            if (id == -1 || id == -2) return new Meter(new Plane(id == -2));
            IMyEntity e;
            if (!MyAPIGateway.Entities.TryGetEntityById(id,out e) || !(e is MyPlanet) || e.MarkedForClose || e.Closed)
                throw new InvalidOperationException("Planet unavailable");
            return new Meter(new PlanetTerrain((MyPlanet)e)) { Planet = true, Centre = e.WorldMatrix.Translation,
                Nominal = ((MyPlanet)e).AverageRadius, Inner = ((MyPlanet)e).MinimumRadius };
        }

        internal static Snapshot Remote(MyPlanet planet, int row)
        {
            if (row == 20 || row == 21) return Synthetic(row == 21);
            var map = new PlanetTerrain(planet);
            var dir = Vector3D.Right;
            int k = row < 20 ? row % 10 : 0;
            if (k < 6)
                dir = (k % 2 == 0 ? 1 : -1) * (k < 2 ? Vector3D.Right : k < 4 ? Vector3D.Up : Vector3D.Forward);
            else if (k < 9)
                dir = Vector3D.Normalize(new Vector3D(1,1 + (k-7)*0.0001,0.03));
            var centre = planet.WorldMatrix.Translation;
            double radius = planet.AverageRadius;
            if (k == 9)
            {
                // Untimed search. Inspect a bounded set of candidate inclines.
                double best = -1;
                for (int i=0; i<48; i++)
                {
                    var n = Vector3D.Normalize(new Vector3D(Math.Cos(i),Math.Sin(i*2.7),Math.Sin(i)));
                    var a = centre + n * radius;
                    double delta = Math.Abs(Vector3D.Distance(map.SurfaceAt(a),centre) -
                        Vector3D.Distance(map.SurfaceAt(a + Vector3D.CalculatePerpendicularVector(n)*15),centre));
                    if (delta > best) { best = delta; dir = n; }
                }
            }
            var d = row == 22 || row == 28 ? Box(1570,1,1580,false) : Box(30,4,30,row % 2 == 0);
            var site = centre + radius * dir;
            var facing = Vector3D.Normalize(Vector3D.CalculatePerpendicularVector(dir));
            if (row == 23 || row == 24)
            {
                // A tiny static footprint and a small grid at the pivot. Use
                // the observed highs to position a threshold inside a 1 cm step.
                d = Box(4,2,4,true);
                var frame = new MapFrame(map,site);
                double heading = Basis.Turn(frame,facing);
                var main = PieceStand.At(map,frame,d,Vector2D.Zero,heading,false);
                var box = d.Piece.Box;
                d.Piece.Grids.Add(new GridMeasure { Blocks = 1, Box = new BoundingBox(
                    new Vector3(box.Min.X,2,box.Min.Z),new Vector3(box.Max.X,3,box.Max.Z)) });
                double low = Math.Max(2,main.High-main.Low+1);
                var grid = d.Piece.Grids[0];
                grid.Box = new BoundingBox(new Vector3(-2,(float)low,-2),new Vector3(2,(float)low+1,2));
                d.GroundOffset = (float)(-low - ContentValidator.DynamicGridInGround - 0.005);
            }
            return new Snapshot { Site = site, Facing = facing, Planet = planet.EntityId, Def = d, Name = "map" + row };
        }
    }

    // One bound mechanical group. Both ends verify actual local entities.
    internal sealed class Binding
    {
        private readonly Snapshot _s;
        private readonly ParentWatch _watch;
        private readonly IMyCubeGrid _reference;
        private readonly Dictionary<IMyCubeGrid,MatrixD> _rigid = new Dictionary<IMyCubeGrid,MatrixD>();
        internal Binding(Snapshot s)
        {
            _s = s;
            _reference = Grid(s.Reference);
            Bits.Need(_reference != null,"Missing reference grid");
            var group = _reference.GetGridGroup(GridLinkTypeEnum.Mechanical);
            Bits.Need(group != null,"Missing mechanical group");
            var members = new SelectionWorld.Members();
            group.GetGrids(members);
            Bits.Need(members.Count == s.Members.Length,"Mechanical membership count changed");
            foreach (var m in members)
            {
                Bits.Need(Array.IndexOf(s.Members,m.EntityId) >= 0,"Mechanical membership changed");
                bool spins = false;
                foreach (var mark in s.Marks) if (mark.Wheel == m.EntityId) spins = true;
                if (!spins && m != _reference) _rigid.Add(m,m.WorldMatrix);
            }
            _watch = new ParentWatch(group,members);
        }

        internal static IMyCubeGrid Grid(long id)
        {
            IMyEntity e;
            return MyAPIGateway.Entities.TryGetEntityById(id,out e) && e.InScene && !e.Closed && !e.MarkedForClose
                ? e as IMyCubeGrid : null;
        }
        internal string Loss { get; private set; }

        internal bool Current()
        {
            if (Loss == null) Loss = Check();
            return Loss == null;
        }

        private string Check()
        {
            if (!_watch.Verify()) return "Mechanical group or membership lost cause=" + _watch.Cause;
            string loss = Reading.PoseLoss(_reference.WorldMatrix,_s.Anchor);
            if (loss != null) return "Reference " + loss;
            foreach (var pair in _rigid)
            {
                loss = Reading.PoseLoss(pair.Key.WorldMatrix,pair.Value);
                if (loss != null) return "Member " + pair.Key.EntityId + " " + loss;
            }
            foreach (var m in _s.Marks)
            {
                var wheel = Grid(m.Wheel);
                var block = wheel?.GetCubeBlock(m.Cell);
                if (block == null) return "Missing wheel cell grid=" + m.Wheel + " cell=" + m.Cell;
                var centre = ((Vector3D)block.Min + block.Max) * (wheel.GridSize * 0.5);
                loss = Reading.HubLoss(Vector3D.Transform(centre,wheel.WorldMatrix),m.Hub);
                if (loss != null) return "Wheel " + m.Wheel + " " + loss;
                if (m.Kind == 1)
                {
                    var floor = Grid(m.Floor);
                    if (floor == null) return "Support grid lost id=" + m.Floor;
                    loss = Reading.PoseLoss(m.Binding,floor.WorldMatrix);
                    if (loss != null) return "Support " + m.Floor + " " + loss;
                }
                else if (m.Kind == 2)
                {
                    IMyEntity planet;
                    if (!MyAPIGateway.Entities.TryGetEntityById(m.Floor,out planet) ||
                        !(planet is MyPlanet) || planet.MarkedForClose || planet.Closed)
                        return "Terrain support lost id=" + m.Floor;
                }
            }
            return null;
        }
        internal void Stop() { _watch.Stop(); }
    }

    internal sealed class LiveTarget
    {
        private readonly SelectionWorld _world;
        private readonly ClusterTable _table = new ClusterTable();
        private readonly ContentRegistry _content = new ContentRegistry(new ContentLog());
        private LivePiece _identity;
        private IParentWatch _watch;
        private Binding _binding;
        private readonly long[] _ids = new long[4];
        private readonly SelectionRay[] _rays = new SelectionRay[4];
        private readonly Survey[] _first = new Survey[4];
        internal string Loss => _binding?.Loss;
        private readonly MatrixD[] _start = new MatrixD[4];
        internal LiveTarget(GameDirectorWorld world) { _world = new SelectionWorld(null,world,null); }
        internal bool Current() => _binding == null || _binding.Current();
        internal void Clear()
        {
            _binding?.Stop(); _binding = null;
            _watch?.Stop(); _watch = null;
        }

        internal Snapshot Read(int index, bool fresh)
        {
            LiveGroup group = null;
            if (fresh)
            {
                Clear();
                Bits.Need(_ids[index] != 0 && Binding.Grid(_ids[index]) != null,"Missing pinned target");
                var ray = _rays[index];
                Vector3D end;
                Bits.Need(ray.End(out end),"Invalid fixture ray");
                var failure = _world.Pick(new SelectionOwner(0,null,null),ray.Origin,end,out group);
                if (failure != null) throw new InvalidOperationException("Pick failed " + failure.Detail);
            }
            else
            {
                Bits.Need(Current() && _watch != null,Loss ?? "Missing membership watch");
                var failure = _world.Refresh(_watch,_identity.Hit,out group);
                if (failure != null) throw new InvalidOperationException("Refresh failed " + failure.Detail);
            }
            Bits.Need(group.Contains(_ids[index]),"Pinned target no longer in group");
            LivePiece piece;
            string error = LivePiece.Resolve(group,null,_content,_table,out piece);
            if (error != null) throw new InvalidOperationException(error);
            if (fresh)
            {
                _identity = piece.Identity();
                _watch = _world.Watch(group);
                Bits.Need(_watch != null,"Failed to watch membership");
            }
            else Bits.Need(_identity.SameMapping(piece),"Piece mapping changed");
            GroundTrial trial;
            error = GroundTrial.Create(piece,_content,0.5f,null,out trial);
            if (error != null) throw new InvalidOperationException(error);
            var planet = _world.GroundAt(trial.Site);
            Bits.Need(planet != null,"No single planet under target");
            Bits.Need(!piece.Moving,"Fixture moving");
            var reference = Binding.Grid(piece.Reference);
            Bits.Need(reference != null,"Missing reference grid");
            var s = new Snapshot { Site = trial.Site, Facing = piece.World.Forward, World = piece.World,
                Anchor = reference.WorldMatrix, Planet = planet.Id, Reference = piece.Reference,
                Def = new StructureDef { Piece = piece.Pose.Measure, MaxSlope = trial.MaxSlope,
                    MaxHeightVariation = trial.MaxVariation, GroundOffset = trial.Offset, MinimumBurial = trial.Burial },
                Name = Fixtures.Names[index], Label = "Live group", Members = new long[piece.Count] };
            for (int i=0; i<piece.Count; i++) s.Members[i] = piece.Member(i);
            if (_start[index] == default(MatrixD)) _start[index] = s.World;
            string drift = Reading.PoseLoss(s.World,_start[index]);
            if (drift != null) throw new InvalidOperationException("Original fixture pose " + drift);
            var wheels = Support.ReadWheels(group,_world.Down(s.Site),_world);
            s.Wheels = wheels.Total;
            var marks = new List<Mark>();
            foreach (var w in wheels.Readings)
            {
                var wheel = Binding.Grid(w.Grid);
                Bits.Need(wheel != null && wheel.GetCubeBlock(w.Cell) != null,"Missing wheel cell");
                Bits.Need(group.Grids.Find(item => item.Id == w.Grid).Data.Blocks.Count == 1,
                    "Unsupported multi-block wheel");
                var m = new Mark { Wheel = w.Grid, Cell = w.Cell, Hub = w.Hub };
                if (w.Hit.HasValue)
                {
                    var hit = w.Hit.Value;
                    m.Floor = hit.Id;
                    m.Kind = hit.Kind == SurfaceKind.Grid ? 1 : 2;
                    m.End = hit.Point;
                    if (m.Kind == 1)
                    {
                        var floor = Binding.Grid(hit.Id);
                        Bits.Need(floor != null,"Lost wheel support grid");
                        m.Binding = floor.WorldMatrix;
                    }
                }
                else if (w.Gap.HasValue) { m.Kind = 3; m.Gap = (float)w.Gap.Value; }
                marks.Add(m);
            }
            s.Marks = marks.ToArray();
            s.Evidence = new Survey(index,_ids[index],s,_first[index]);
            Bits.Need(!wheels.Incomplete,"Incomplete wheel survey");
            if (_first[index] == null) _first[index] = s.Evidence;
            if (fresh) _binding = new Binding(s);
            return s;
        }

        internal void Pin(int index)
        {
            var grids = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(grids,e => e is IMyCubeGrid && ((IMyCubeGrid)e).DisplayName == Fixtures.Names[index]);
            if (grids.Count != 1) throw new InvalidOperationException("Need one " + Fixtures.Names[index]);
            foreach (var e in grids) PinGrid(index,(IMyCubeGrid)e);
        }

        // Untimed setup. Cast only, so the first real Inspect takes exactly
        // one group snapshot, just like every subsequent arm.
        internal void PinGrid(int index, IMyCubeGrid grid)
        {
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks,b => blocks.Count <= 8192);
            Bits.Need(blocks.Count > 0 && blocks.Count <= 8192,"Expected 1 to 8192 blocks for ray selection");
            blocks.Sort((a,b) => b.Max.Y.CompareTo(a.Max.Y));
            var hits = new List<SurfaceHit>();
            for (int i=0; i<Math.Min(16,blocks.Count); i++)
            {
                var up = grid.WorldMatrix.Up;
                var origin = grid.GridIntegerToWorld(blocks[i].Max) + up * grid.GridSize * 2;
                var ray = new SelectionRay(origin,-up);
                Vector3D end;
                Bits.Need(ray.End(out end));
                hits.Clear();
                _world.Cast(origin,end,hits);
                int nearest;
                if (SelectionRay.First(hits,origin,end,out nearest) != null || hits[nearest].Id != grid.EntityId) continue;
                _ids[index] = grid.EntityId;
                _rays[index] = ray;
                return;
            }
            throw new InvalidOperationException("Cannot pin " + Fixtures.Names[index]);
        }
    }
}
