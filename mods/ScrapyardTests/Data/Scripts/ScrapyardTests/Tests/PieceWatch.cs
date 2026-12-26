using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace Scrapyard.Tests
{
    /// <summary>What a spawned piece did up to now, as <see cref="PieceWatch"/> saw it.</summary>
    public sealed class PieceStanding
    {
        /// <summary>The number of its plan, and its own number in that plan.</summary>
        public int Plan, Index;
        public PlannedPiece Piece;

        /// <summary>The grids its prefab has, and those that came.</summary>
        public int Expected, Found;

        /// <summary>The blocks of its grids when they came, and those of its grids and parts now.</summary>
        public int BlocksAtAdd, BlocksNow;

        /// <summary>Those of its own grids that are still there.</summary>
        public int GridsNow;

        /// <summary>Grids that came later near the piece: parts that split off.</summary>
        public int Parts;

        /// <summary>The grids that hang together mechanically with its main one, itself included.</summary>
        public int InGroup;

        /// <summary>Its grids that are there, as is the grid that was to hold them by a rotor, piston or wheel, and do not hang together with that.</summary>
        public int Unlinked;

        /// <summary>Its grids that were to be static, are there and are not.</summary>
        public int StaticLost;

        /// <summary>The tick its first grid was seen in, -1 before.</summary>
        public int AddTick;

        /// <summary>Whether its main grid, the first with the most blocks, is static.</summary>
        public bool Static;

        /// <summary>How far its pivot is from its planned place, and its up from the planned one in degrees.</summary>
        public double Moved, Turned;

        /// <summary>The furthest any of its grids that was to be static is from its planned place, and the most one is turned, in degrees. 0 without one.</summary>
        public double StaticMoved, StaticTurned;

        /// <summary>The speed of its main grid.</summary>
        public double Speed;

        /// <summary>For a piece pinned to a dynamic one: how far it is from where it would be had it gone along with that. NaN for others.</summary>
        public double OffParent;

        /// <summary>The furthest any other grid or part of it is from where it was first seen, 0 without one.</summary>
        public double OthersMoved;

        /// <summary>How far the parent's pivot was from its planned place when this piece's first grid was seen. NaN without a parent.</summary>
        public double ParentMovedAtAdd;

        /// <summary>How far its pivot was above its planned place 10 and 60 ticks after it came, along the planned up.</summary>
        public double HeightAfter10, HeightAfter60;

        /// <summary>How far its up was from the planned one then, in degrees.</summary>
        public double TurnedAfter10, TurnedAfter60;

        /// <summary>Where its frame is now, by its main grid. Null: that grid is not there, and what is measured from it is NaN.</summary>
        public MatrixD? World;
    }

    /// <summary>
    /// Follows the pieces of spawned clusters: finds the grids that come into the world,
    /// gives each to the piece planned where it is, and measures what the pieces do.
    /// </summary>
    public sealed class PieceWatch
    {
        // A grid is the piece's when it is first seen this near the place it was planned at.
        private const double SameGrid = 0.5;

        private sealed class Part
        {
            public readonly IMyCubeGrid Grid;
            /// <summary>Where it was first seen.</summary>
            public readonly Vector3D From;

            public Part(IMyCubeGrid grid)
            {
                Grid = grid;
                From = grid.WorldMatrix.Translation;
            }
        }

        private sealed class Stand
        {
            public int Plan, Index;
            public PlannedPiece Piece;
            public Stand Parent;
            /// <summary>For each grid of the measure: the grid in the world, once it was seen.</summary>
            public Part[] Grids;
            public readonly List<Part> Parts = new List<Part>();
            public int Expected, Found, BlocksAtAdd, AddTick = -1;
            /// <summary>The grid the others are placed by: the first with the most blocks.</summary>
            public int Main = -1;
            public double ParentMovedAtAdd = double.NaN;
            public double HeightAfter10 = double.NaN, HeightAfter60 = double.NaN;
            public double TurnedAfter10 = double.NaN, TurnedAfter60 = double.NaN;
        }

        private readonly List<Stand> _stands = new List<Stand>();
        private readonly HashSet<long> _before;
        private readonly HashSet<long> _known = new HashSet<long>();

        /// <param name="plans">What is spawned. Pieces of different plans must not stand in the same place.</param>
        /// <param name="before">The ids of the grids that are in the world already.</param>
        public PieceWatch(IList<ClusterPlan> plans, HashSet<long> before)
        {
            _before = before;
            for (int p = 0; p < plans.Count; p++)
            {
                int first = _stands.Count;
                for (int i = 0; i < plans[p].Pieces.Count; i++)
                    _stands.Add(StandOf(p, i, plans[p].Pieces[i]));
                for (int i = first; i < _stands.Count; i++)
                {
                    if (_stands[i].Piece.Parent >= 0)
                        _stands[i].Parent = _stands[first + _stands[i].Piece.Parent];
                }
            }
        }

        /// <summary>The grids seen so far.</summary>
        public int Seen
        {
            get { return _known.Count; }
        }

        /// <summary>Those among them that are no piece's.</summary>
        public int Strangers { get; private set; }

        /// <summary>Finds the grids that came since the last call. To be called in every tick, with its number.</summary>
        public void Look(int tick)
        {
            // What a piece does in its first ticks, while the planet may have no collision shape under it yet.
            foreach (Stand stand in _stands)
            {
                int age = stand.AddTick < 0 ? -1 : tick - stand.AddTick;
                if (age != 10 && age != 60)
                    continue;

                MatrixD? now = PieceNow(stand);
                if (now == null)
                    continue;

                double height = Vector3D.Dot(now.Value.Translation - stand.Piece.World.Translation, stand.Piece.World.Up);
                double turned = Angle(now.Value.Up, stand.Piece.World.Up);
                if (age == 10)
                {
                    stand.HeightAfter10 = height;
                    stand.TurnedAfter10 = turned;
                }
                else
                {
                    stand.HeightAfter60 = height;
                    stand.TurnedAfter60 = turned;
                }
            }

            var entities = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(entities, entity => entity is IMyCubeGrid);
            foreach (IMyEntity entity in entities)
            {
                if (_before.Contains(entity.EntityId) || entity.MarkedForClose || !_known.Add(entity.EntityId))
                    continue;

                Take((IMyCubeGrid)entity, tick);
            }
        }

        /// <summary>What every piece did up to now, plan by plan in the order of their pieces.</summary>
        public IList<PieceStanding> Now()
        {
            var standings = new List<PieceStanding>(_stands.Count);
            foreach (Stand stand in _stands)
                standings.Add(StandingOf(stand));
            return standings;
        }

        private static Stand StandOf(int plan, int index, PlannedPiece piece)
        {
            PieceMeasure measure = piece.Structure.Piece;
            var stand = new Stand { Plan = plan, Index = index, Piece = piece, Grids = new Part[measure.Grids.Count] };
            for (int g = 0; g < measure.Grids.Count; g++)
            {
                if (measure.Grids[g].Blocks == 0)
                    continue;

                stand.Expected++;
                if (stand.Main < 0 || measure.Grids[g].Blocks > measure.Grids[stand.Main].Blocks)
                    stand.Main = g;
            }

            return stand;
        }

        // Gives a grid that came into the world to its piece.
        private void Take(IMyCubeGrid grid, int tick)
        {
            Vector3D at = grid.WorldMatrix.Translation;
            Stand best = null;
            int bestGrid = -1;
            double nearest = SameGrid;
            foreach (Stand stand in _stands)
            {
                PieceMeasure measure = stand.Piece.Structure.Piece;
                for (int g = 0; g < measure.Grids.Count; g++)
                {
                    if (measure.Grids[g].Blocks == 0 || stand.Grids[g] != null)
                        continue;

                    double distance = Vector3D.Distance(at, (measure.Grids[g].ToPiece * stand.Piece.World).Translation);
                    if (distance < nearest)
                    {
                        nearest = distance;
                        best = stand;
                        bestGrid = g;
                    }
                }
            }

            if (best != null)
            {
                if (best.Found == 0)
                {
                    best.AddTick = tick;
                    if (best.Parent != null)
                    {
                        MatrixD? parentNow = PieceNow(best.Parent);
                        best.ParentMovedAtAdd = parentNow == null ? double.NaN : Vector3D.Distance(parentNow.Value.Translation, best.Parent.Piece.World.Translation);
                    }
                }

                best.Grids[bestGrid] = new Part(grid);
                best.Found++;
                best.BlocksAtAdd += Blocks(grid);
                return;
            }

            // A part that split off: it is its piece's, the one with the nearest grid.
            double near = double.MaxValue;
            foreach (Stand stand in _stands)
            {
                foreach (Part other in stand.Grids)
                {
                    if (other == null || other.Grid.Closed)
                        continue;

                    double distance = Vector3D.Distance(at, other.Grid.WorldMatrix.Translation);
                    if (distance < near)
                    {
                        near = distance;
                        best = stand;
                    }
                }
            }

            if (best != null)
                best.Parts.Add(new Part(grid));
            else
                Strangers++;
        }

        private static PieceStanding StandingOf(Stand stand)
        {
            var standing = new PieceStanding
            {
                Plan = stand.Plan,
                Index = stand.Index,
                Piece = stand.Piece,
                Expected = stand.Expected,
                Found = stand.Found,
                BlocksAtAdd = stand.BlocksAtAdd,
                Parts = stand.Parts.Count,
                AddTick = stand.AddTick,
                Moved = double.NaN,
                Turned = double.NaN,
                Speed = double.NaN,
                OffParent = double.NaN,
                ParentMovedAtAdd = stand.ParentMovedAtAdd,
                HeightAfter10 = stand.HeightAfter10,
                HeightAfter60 = stand.HeightAfter60,
                TurnedAfter10 = stand.TurnedAfter10,
                TurnedAfter60 = stand.TurnedAfter60,
                World = PieceNow(stand),
            };

            for (int g = 0; g < stand.Grids.Length; g++)
            {
                Part grid = stand.Grids[g];
                if (grid == null || grid.Grid.Closed)
                    continue;

                standing.GridsNow++;
                standing.BlocksNow += Blocks(grid.Grid);
                GridMeasure measure = stand.Piece.Structure.Piece.Grids[g];
                if (IsUnlinked(stand, g))
                    standing.Unlinked++;
                if (measure.Static)
                {
                    if (!grid.Grid.IsStatic)
                        standing.StaticLost++;
                    MatrixD at = grid.Grid.WorldMatrix, planned = measure.ToPiece * stand.Piece.World;
                    standing.StaticMoved = Math.Max(standing.StaticMoved, Vector3D.Distance(at.Translation, planned.Translation));
                    standing.StaticTurned = Math.Max(standing.StaticTurned, Math.Max(Angle(at.Up, planned.Up), Angle(at.Forward, planned.Forward)));
                }

                if (g != stand.Main)
                    standing.OthersMoved = Math.Max(standing.OthersMoved, MovedOf(grid));
            }

            foreach (Part part in stand.Parts)
            {
                if (part.Grid.Closed)
                    continue;

                standing.BlocksNow += Blocks(part.Grid);
                standing.OthersMoved = Math.Max(standing.OthersMoved, MovedOf(part));
            }

            if (standing.World == null)
                return standing;

            MatrixD now = standing.World.Value;
            IMyCubeGrid main = stand.Grids[stand.Main].Grid;
            standing.Static = main.IsStatic;
            standing.Moved = Vector3D.Distance(now.Translation, stand.Piece.World.Translation);
            standing.Turned = Angle(now.Up, stand.Piece.World.Up);
            standing.Speed = main.Physics == null ? 0 : main.Physics.LinearVelocity.Length();
            var group = new List<IMyCubeGrid>();
            MyAPIGateway.GridGroups.GetGroup(main, GridLinkTypeEnum.Mechanical, group);
            standing.InGroup = group.Count;

            if (stand.Piece.Kind == PieceKind.Pinned && stand.Parent != null && !stand.Parent.Piece.Structure.Piece.HasStatic)
            {
                // Where it would be now, had it gone along with its parent.
                MatrixD? parentNow = PieceNow(stand.Parent);
                if (parentNow != null)
                    standing.OffParent = Vector3D.Distance(now.Translation, (stand.Piece.World * MatrixD.Invert(stand.Parent.Piece.World) * parentNow.Value).Translation);
            }

            return standing;
        }

        // Whether a grid that is there is not joined to the one that was to hold it, though that is there too.
        private static bool IsUnlinked(Stand stand, int g)
        {
            int parent = stand.Piece.Structure.Piece.Grids[g].Parent;
            Part holder = parent < 0 ? null : stand.Grids[parent];
            if (holder == null || holder.Grid.Closed)
                return false;

            var group = new List<IMyCubeGrid>();
            MyAPIGateway.GridGroups.GetGroup(holder.Grid, GridLinkTypeEnum.Mechanical, group);
            return !group.Contains(stand.Grids[g].Grid);
        }

        // Where the piece's frame is now, by its main grid. Null: that grid is not there.
        private static MatrixD? PieceNow(Stand stand)
        {
            Part main = stand.Main < 0 ? null : stand.Grids[stand.Main];
            if (main == null || main.Grid.Closed)
                return null;
            return MatrixD.Invert(stand.Piece.Structure.Piece.Grids[stand.Main].ToPiece) * main.Grid.WorldMatrix;
        }

        private static double MovedOf(Part part)
        {
            return Vector3D.Distance(part.Grid.WorldMatrix.Translation, part.From);
        }

        private static int Blocks(IMyCubeGrid grid)
        {
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks);
            return blocks.Count;
        }

        private static double Angle(Vector3D a, Vector3D b)
        {
            return Math.Acos(MathHelper.Clamp(Vector3D.Dot(Vector3D.Normalize(a), Vector3D.Normalize(b)), -1, 1)) * 180 / Math.PI;
        }
    }
}
