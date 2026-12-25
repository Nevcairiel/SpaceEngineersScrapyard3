using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.Tests.Content
{
    /// <summary>One cluster of the tour.</summary>
    public sealed class TourCluster
    {
        public ThemeDef Theme;

        /// <summary>Which of its theme it is, from 1.</summary>
        public int Number;

        /// <summary>Where its site is on the map of the tour.</summary>
        public Vector2D Spot;

        public ClusterPlan Plan;
    }

    /// <summary>
    /// Stands some clusters of every theme apart from each other, a row for each theme, one
    /// spot tried at a time. Each looks around its own place in the row for the nearest spot
    /// where all that was rolled for it has room, and else takes the one that has room for most.
    /// </summary>
    /// <remarks>
    /// The first of a theme is the one of seed 0, whatever that gives. For each of the others
    /// it is the seed that shows most slots the theme has not shown yet, among these one with
    /// an anchor of its own, and among these the lowest. So a slot that comes in 7 % of the
    /// clusters is there to be looked at too, and one place of each theme is an ordinary one.
    /// </remarks>
    public sealed class TourLayout
    {
        public const int OfEachTheme = 3;

        /// <summary>From one first spot to the next, along a row and from row to row, in metres.</summary>
        public const double Between = 500;

        // In metres: the open ground between the circles of two clusters, how far from its
        // first spot a cluster is moved, and the way from one spot to the next.
        private const double Free = 20, Farthest = 2000, Move = 100;

        private const int Seeds = 500;

        private static readonly List<Vector2D> Around = Spiral();

        private readonly IList<ThemeDef> _themes;
        private readonly Func<ThemeDef, int, RolledCluster> _roll;
        private readonly Func<ThemeDef, int, Vector2D, ClusterPlan> _plan;

        // What the theme that is next has shown so far.
        private readonly HashSet<string> _shown = new HashSet<string>();
        private readonly HashSet<StructureDef> _anchors = new HashSet<StructureDef>();
        private readonly HashSet<int> _used = new HashSet<int>();

        // The cluster that is next, counted over all themes, with its seed, the spot around it
        // that is tried next and the best so far.
        private int _next, _seed = -1, _spot;
        private TourCluster _best;

        /// <param name="roll">What a seed gives a theme. Null: it does not come on this planet.</param>
        /// <param name="plan">The plan of that at a spot of the map. Null: it can't stand there.</param>
        public TourLayout(IList<ThemeDef> themes, Func<ThemeDef, int, RolledCluster> roll, Func<ThemeDef, int, Vector2D, ClusterPlan> plan)
        {
            _themes = themes;
            _roll = roll;
            _plan = plan;
            Placed = new List<TourCluster>();
            Missing = new List<KeyValuePair<ThemeDef, int>>();
        }

        public List<TourCluster> Placed { get; private set; }

        /// <summary>Those that found no spot, by their theme and their number in it.</summary>
        public List<KeyValuePair<ThemeDef, int>> Missing { get; private set; }

        /// <summary>The spots that the clusters of so many themes try first, in their order.</summary>
        public static List<Vector2D> FirstSpots(int themes)
        {
            var spots = new List<Vector2D>();
            for (int i = 0; i < themes * OfEachTheme; i++)
                spots.Add(FirstSpot(i));
            return spots;
        }

        /// <summary>Tries the next spot. False when nothing is left to try.</summary>
        public bool Step()
        {
            if (_next >= _themes.Count * OfEachTheme)
                return false;

            ThemeDef theme = _themes[_next / OfEachTheme];
            if (_seed < 0)
            {
                if (_next % OfEachTheme == 0)
                {
                    _shown.Clear();
                    _anchors.Clear();
                    _used.Clear();
                }

                _seed = NextSeed(theme);
                if (_seed < 0)
                {
                    End(theme);
                    return true;
                }
            }

            Vector2D spot = FirstSpot(_next) + Around[_spot++];
            ClusterPlan plan = _plan(theme, _seed, spot);
            if (plan != null && (_best == null || plan.Dropped.Count < _best.Plan.Dropped.Count) && IsFree(plan))
                _best = new TourCluster { Theme = theme, Number = _next % OfEachTheme + 1, Spot = spot, Plan = plan };
            if (_spot == Around.Count || (_best != null && _best.Plan.Dropped.Count == 0))
                End(theme);
            return true;
        }

        // Behind each other and to the right, for who looks along the map's forward, -Y.
        private static Vector2D FirstSpot(int number)
        {
            return new Vector2D(number % OfEachTheme * Between, -(number / OfEachTheme) * Between);
        }

        // Rings of spots, from the inside out.
        private static List<Vector2D> Spiral()
        {
            var spots = new List<Vector2D> { Vector2D.Zero };
            for (int ring = 1; ring * Move <= Farthest; ring++)
            {
                int count = (int)Math.Round(2 * Math.PI * ring);
                for (int i = 0; i < count; i++)
                {
                    double angle = 2 * Math.PI * i / count;
                    spots.Add(ring * Move * new Vector2D(Math.Cos(angle), Math.Sin(angle)));
                }
            }

            return spots;
        }

        // Ends the search for the next cluster with the best that was found.
        private void End(ThemeDef theme)
        {
            if (_best == null)
            {
                Missing.Add(new KeyValuePair<ThemeDef, int>(theme, _next % OfEachTheme + 1));
            }
            else
            {
                Placed.Add(_best);
                _anchors.Add(_best.Plan.Pieces[0].Structure);
                for (int i = 1; i < _best.Plan.Pieces.Count; i++)
                {
                    PlannedPiece piece = _best.Plan.Pieces[i];
                    _shown.Add(ThemeTally.NameOf(theme, piece.Slot, _best.Plan.Pieces[piece.Parent].Structure));
                }
            }

            _next++;
            _seed = -1;
            _spot = 0;
            _best = null;
        }

        private bool IsFree(ClusterPlan plan)
        {
            double radius = PlanExtent.Of(plan);
            foreach (TourCluster other in Placed)
            {
                if (Vector3D.Distance(plan.Centre, other.Plan.Centre) < radius + PlanExtent.Of(other.Plan) + Free)
                    return false;
            }

            return true;
        }

        // -1: the theme gives nothing here.
        private int NextSeed(ThemeDef theme)
        {
            int best = -1, bestSlots = 0;
            bool bestAnchor = false;
            for (int seed = 0; seed < Seeds; seed++)
            {
                if (_used.Contains(seed))
                    continue;
                RolledCluster rolled = _roll(theme, seed);
                if (rolled == null)
                    return -1;

                var names = new HashSet<string>();
                AddUnder(theme, rolled.Anchor, names);
                AddIn(theme, rolled.Slots, null, names);
                names.ExceptWith(_shown);
                bool anchor = !_anchors.Contains(rolled.Anchor.Pieces[0].Structure);
                if (best >= 0 && (names.Count < bestSlots || (names.Count == bestSlots && (bestAnchor || !anchor))))
                    continue;

                best = seed;
                bestSlots = names.Count;
                bestAnchor = anchor;
                if (_used.Count == 0)
                    break;
            }

            _used.Add(best);
            return best;
        }

        private static void AddIn(ThemeDef theme, List<RolledSlot> slots, StructureDef owner, HashSet<string> names)
        {
            foreach (RolledSlot slot in slots)
            {
                names.Add(ThemeTally.NameOf(theme, slot.Slot, owner));
                AddUnder(theme, slot, names);
            }
        }

        private static void AddUnder(ThemeDef theme, RolledSlot slot, HashSet<string> names)
        {
            foreach (RolledPiece piece in slot.Pieces)
                AddIn(theme, piece.Slots, piece.Structure, names);
        }
    }
}
