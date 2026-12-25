using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using VRageMath;

namespace Scrapyard.Engine.Planning
{
    public enum PlanState
    {
        Running,
        Planned,
        Rejected,
    }

    /// <summary>Finds a place for every piece of a rolled cluster at a site, a few spots at a time.</summary>
    /// <remarks>
    /// The work is an iterator that stops after every spot it tried. It is never disposed
    /// and never left early by a foreach: the game wraps iterator methods for its
    /// profiler, and its counts go wrong otherwise. Nothing is decided from the budget, so
    /// a job gives the same plan however it is stepped.
    /// </remarks>
    public sealed partial class PlanJob
    {
        /// <summary>How many spots a scattered piece tries, and how many headings the anchor.</summary>
        private const int ScatterTries = 8;

        private readonly RolledCluster _rolled;
        private readonly ITerrain _terrain;
        private readonly Vector3D _site;
        private readonly Random _random;
        private readonly IEnumerator<int> _work;

        private MapFrame _frame;
        private ClusterPlan _plan;

        // What the spot tried last cost, and why it failed.
        private int _cost;
        private string _reason;

        // For every planned piece: the nearest piece that stands on the terrain, from itself
        // up its parents, and its frame in that piece's. A plain pinned piece hangs on
        // another; every other piece stands on the terrain itself.
        private readonly List<int> _standing = new List<int>();
        private readonly List<MatrixD> _local = new List<MatrixD>();

        // Set when a required slot of a piece could not be placed: the piece can't stand
        // where it was put, and whoever put it there takes it back.
        private string _blocked;

        public PlanJob(RolledCluster rolled, ITerrain terrain, Vector3D site)
        {
            _rolled = rolled;
            _terrain = terrain;
            _site = site;
            _random = new Random(rolled.PlanSeed);
            _work = Work();
        }

        public PlanState State { get; private set; }

        /// <summary>When planned.</summary>
        public ClusterPlan Plan { get; private set; }

        /// <summary>When rejected: why the cluster can't be here.</summary>
        public string Rejection { get; private set; }

        /// <summary>Every terrain sample taken so far.</summary>
        public int Samples { get; private set; }

        /// <summary>
        /// What every spot tried so far has cost, as <see cref="Step"/> counts it against its
        /// budget: its samples, and 1 for a spot that took none. The work a caller counts
        /// against a tick's budget; <see cref="Samples"/> or more.
        /// </summary>
        public int Cost { get; private set; }

        // A final indivisible spot can carry the step past an int-sized budget.
        internal long StepCost { get; private set; }

        /// <summary>
        /// Goes on until the spots tried in this call have cost the budget: a spot costs its
        /// samples, and 1 if it took none (<see cref="Cost"/>). While there is a spot left to
        /// try, at least one is tried, and the last one may go over.
        /// </summary>
        public PlanState Step(int sampleBudget)
        {
            StepCost = 0;
            while (State == PlanState.Running)
            {
                if (!_work.MoveNext())
                {
                    // Only after an error that an earlier step threw: the work has no end without a result.
                    if (State == PlanState.Running)
                        Reject("planning broke off with an error");
                    break;
                }

                StepCost += _work.Current;
                if (StepCost >= sampleBudget)
                    break;
            }

            return State;
        }

        private IEnumerator<int> Work()
        {
            _frame = new MapFrame(_terrain, _site);
            _cost = 1;
            _plan = new ClusterPlan
            {
                Theme = _rolled.Theme,
                Seed = _rolled.Seed,
                PlanSeed = _rolled.PlanSeed,
                LootSeed = _rolled.LootSeed,
                Site = _site,
                Centre = _frame.Origin,
                Up = _frame.Up,
                RadiusBound = _rolled.RadiusBound,
            };

            // The anchor: the first heading at which it stands.
            RolledSlot anchorSlot = _rolled.Anchor;
            RolledPiece anchor = anchorSlot.Pieces[0];
            bool stands = false;
            for (int i = 0; i < ScatterTries && !stands; i++)
            {
                double heading = AnyHeading();
                Standing standing = Stand(anchor.Structure, Vector2D.Zero, heading, true);
                if (standing.Failure == null)
                    standing = Stand(anchor.Structure, Vector2D.Zero, heading, false);

                _reason = standing.Failure;
                if (_reason == null)
                {
                    Add(anchor.Structure, anchorSlot.Slot, PieceKind.Anchor, -1, Vector2D.Zero, heading, standing);
                    stands = true;
                }

                yield return Spent();
            }

            if (!stands)
            {
                Reject("the anchor " + anchor.Structure.PieceName + " can't stand here: " + _reason);
                yield break;
            }

            // An anchor that starts a line: the line's pieces, then the anchor's own slots, then theirs.
            var anchorLine = new StandingLine { First = 0 };
            if (anchorSlot.Slot.Placement is LinePlacement)
            {
                _plan.Pieces[0].Line = 0;
                IEnumerator<int> rest = LineRest(anchor.Structure, _plan.Pieces[0].Spot, _plan.Pieces[0].Heading, 0, anchorSlot, anchorLine);
                while (rest.MoveNext())
                    yield return rest.Current;
            }

            IEnumerator<int> slots = PlaceSlots(0, anchor.Slots, true);
            while (slots.MoveNext())
                yield return slots.Current;

            slots = LineSlots(0, anchorSlot, anchorLine, false, 0);
            while (slots.MoveNext())
                yield return slots.Current;

            slots = PlaceSlots(0, _rolled.Slots, true);
            while (slots.MoveNext())
                yield return slots.Current;

            if (State == PlanState.Rejected)
                yield break;

            foreach (PlannedPiece piece in _plan.Pieces)
                _plan.Radius = Math.Max(_plan.Radius, piece.Footprint.Reach(Vector2D.Zero));

            Plan = _plan;
            State = PlanState.Planned;
        }

        // The slots of one parent, in their order; each placed piece's own slots straight
        // after it. A required slot that can't be placed rejects the site if it is the
        // theme's or the anchor's; under any other piece it blocks that piece, and the
        // slots after it are left.
        private IEnumerator<int> PlaceSlots(int parent, List<RolledSlot> slots, bool ofTheSite)
        {
            foreach (RolledSlot slot in slots)
            {
                if (State == PlanState.Rejected || _blocked != null)
                    continue;

                int placed = 0;
                string reason = null;
                var scatter = slot.Slot.Placement as ScatterPlacement;
                if (slot.Slot.Placement is LinePlacement)
                {
                    // One piece of a line that stands is enough for the slot, as one of any other.
                    int before = _plan.Pieces.Count;
                    IEnumerator<int> line = Line(parent, slot);
                    while (line.MoveNext())
                        yield return line.Current;

                    reason = _reason;
                    placed = _plan.Pieces.Count > before ? 1 : 0;
                }
                else
                {
                    foreach (RolledPiece piece in slot.Pieces)
                    {
                        int before = _plan.Pieces.Count;
                        IEnumerator<int> tries = scatter == null
                            ? Pin(parent, slot.Slot, piece)
                            : Scatter(parent, slot.Slot, piece, scatter.Distance, piece.Yaw ?? scatter.Yaw, scatter.FaceParent, false);
                        while (tries.MoveNext())
                            yield return tries.Current;

                        if (_plan.Pieces.Count == before)
                        {
                            reason = _reason;
                            Drop(piece, slot.Slot, parent, reason);
                        }
                        else
                        {
                            placed++;
                        }
                    }
                }

                if (placed == 0 && slot.Slot.Required)
                {
                    string failed = "the required slot " + slot.Slot.Ref + " could not be placed: " + reason;
                    if (ofTheSite)
                        Reject(failed);
                    else
                        _blocked = failed;
                }
            }
        }

        // Takes back a piece that was placed and everything placed or dropped under it
        // since: they are the end of both lists.
        private void TakeBack(int piece, int dropped)
        {
            _plan.Pieces.RemoveRange(piece, _plan.Pieces.Count - piece);
            _standing.RemoveRange(piece, _standing.Count - piece);
            _local.RemoveRange(piece, _local.Count - piece);
            _plan.Dropped.RemoveRange(dropped, _plan.Dropped.Count - dropped);
        }

        // Stands a piece at a spot if it has room there. It is asked for room twice: with
        // its level rectangle before any ground is sampled, and, as one without a static
        // grid lies on the slope and covers other ground than when level, again as it
        // lies. _reason says what was wrong, and is null when it stands.
        private Standing StandClear(StructureDef structure, Vector2D spot, double heading, MapRect level, Room room)
        {
            var standing = default(Standing);
            _reason = Crowded(structure, level, null, room);
            if (_reason != null)
                return standing;

            standing = Stand(structure, spot, heading, false);
            _reason = standing.Failure;
            if (_reason == null && !structure.Piece.HasStatic)
                _reason = Crowded(structure, standing.Footprint, standing.World, room);
            return standing;
        }

        // The heading a slot gives its piece: facing its parent and turned by its yaw from
        // there, or its parent's heading turned by its yaw, or any. Only the last draws.
        private double HeadingBy(bool faceParent, float? yaw, double towardsParent, double parentHeading)
        {
            if (faceParent)
                return towardsParent + (yaw != null ? Headings.FromDegrees(yaw.Value) : 0);
            if (yaw != null)
                return parentHeading + Headings.FromDegrees(yaw.Value);
            return AnyHeading();
        }

        private double AnyHeading()
        {
            return 2 * Math.PI * _random.NextDouble();
        }

        // Where an offset in a piece's frame lies on the map; its height is not used.
        private static Vector2D Beside(PlannedPiece piece, Vector3D offset)
        {
            return piece.Spot + Headings.Turn(new Vector2D(offset.X, offset.Z), piece.Heading);
        }

        private Standing Stand(StructureDef structure, Vector2D spot, double heading, bool quickLook)
        {
            Standing standing = PieceStand.At(_terrain, _frame, structure, spot, heading, quickLook);
            _cost += standing.Samples;
            return standing;
        }

        // What the spot just tried cost. One that took no sample counts as one, so that a
        // step's work has an end.
        private int Spent()
        {
            int cost = Math.Max(_cost, 1);
            Samples += _cost;
            Cost += cost;
            _cost = 0;
            return cost;
        }

        private int Add(StructureDef structure, SlotDef slot, PieceKind kind, int parent, Vector2D spot, double heading, Standing standing)
        {
            return Add(structure, slot, kind, parent, spot, heading, standing.World, standing.Footprint, standing.Bottom);
        }

        private int Add(StructureDef structure, SlotDef slot, PieceKind kind, int parent, Vector2D spot, double heading, MatrixD world, MapRect footprint,
            double bottom)
        {
            _standing.Add(_plan.Pieces.Count);
            _local.Add(MatrixD.Identity);
            _plan.Pieces.Add(new PlannedPiece
            {
                Structure = structure,
                Slot = slot,
                Kind = kind,
                Parent = parent,
                World = world,
                Spot = spot,
                Heading = heading,
                Footprint = footprint,
                Bottom = bottom,
            });
            return _plan.Pieces.Count - 1;
        }

        // A gap in a line has no structure and is not a piece that could be dropped.
        private void Drop(RolledPiece piece, SlotDef slot, int parent, string reason)
        {
            if (piece.Structure != null)
                _plan.Dropped.Add(new DroppedPiece { Structure = piece.Structure, Slot = slot, Parent = parent, Reason = reason });
        }

        private void Reject(string reason)
        {
            Rejection = reason;
            State = PlanState.Rejected;
        }
    }
}
