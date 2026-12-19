using System;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // One active calculation. Queued requests have neither a planet nor a sample buffer.
    internal sealed class GroundJob
    {
        private PlanetGround _planet;
        private ITerrain _terrain;
        private StandingPreview _preview;
        internal GroundAnchor Anchor;
        internal StandingFit Fit;
        internal Standing Result;
        internal StandingTrace Trace;
        internal Vector3D? Obstruction;
        internal bool Ready, Reused;

        internal bool Current(PlanetGround planet)
        {
            return planet != null && planet == _planet && planet.Terrain == _terrain && Anchor.OnPlanet(planet);
        }

        // Simulate the two independent counters, carrying the unused portion
        // of each through rectangle boundaries exactly as Traversal does.
        // Tick one includes origin and pivot. Verification needs its own tick.
        internal static long Ticks(GroundTrial trial, double step, int limit)
        {
            long calls = limit, reductions = 0, ticks = 1;
            var piece = trial.Measure;
            var box = piece.Box;
            int index = 0;
            long total = 2;
            do
            {
                long n = GroundSamples.Needed(box, step);
                if (n > GroundSamples.MostForOnePiece) break; // Planner reports the rectangle failure.
                total = checked(total + n);
                if (total > StandingPreview.MostCalls) return long.MaxValue;
                long need = n + (index == 0 ? 2 : 0);
                if (calls < need)
                {
                    long extra = (need - calls + limit - 1) / limit;
                    ticks = checked(ticks + extra);
                    reductions = 0;
                    calls += extra * limit;
                }
                calls -= need;
                reductions += n;
                if (reductions > GroundService.MaxReductions)
                {
                    long extra = (reductions - 1) / GroundService.MaxReductions;
                    ticks = checked(ticks + extra);
                    calls = limit;
                    reductions -= extra * GroundService.MaxReductions;
                }
            }
            while (piece.HasStatic && PieceStand.NextSmall(piece, ref index, out box));
            return ticks + 1;
        }

        internal string Start(GroundTrial trial, LivePiece piece, LiveGroup group, PlanetGround planet,
            GroundAction action, GroundAnchor previous, StandingFit cache, ref int calls, long remaining)
        {
            _planet = planet;
            _terrain = planet.Terrain;
            if (remaining < 2) return "No time left to verify the Ground result.";
            if (action == GroundAction.Adjust && cache != null && previous.Matches(trial, piece, group, planet, true))
            {
                Anchor = previous;
                Fit = cache;
                Result = cache.Evaluate(trial.Offset, out Obstruction);
                Ready = Reused = true;
                return null;
            }
            if (Ticks(trial, _terrain.SampleStep, calls) > remaining)
                return "The terrain check cannot finish before the Ground deadline.";
            Anchor = new GroundAnchor(trial, piece, group, planet);
            calls--;
            return trial.StartFit(planet, action == GroundAction.Copy, out _preview);
        }

        internal void Advance(ref int calls, ref int reductions)
        {
            if (Ready || !_preview.Advance(ref calls, ref reductions)) return;
            Result = _preview.Result.Value;
            Fit = _preview.Fit;
            Trace = _preview.Trace;
            Obstruction = Trace?.Obstruction;
            _preview = null;
            Ready = true;
        }
    }

    // Only immutable values survive the refresh. Compare each reading against
    // activation, never against the previous frame. Reuse requires exact boxes.
    internal sealed class GroundAnchor
    {
        private readonly MatrixD _world, _reference;
        internal readonly GroundMotion Motion;
        private readonly object _terrainToken;
        private readonly Vector3D _centre;
        private readonly double _step, _radius;
        private readonly BoundingBox _box;
        private readonly bool _static;
        private readonly float _slope, _variation, _burial, _effective;
        private readonly int[] _indices;
        private readonly BoundingBox[] _boxes;
        internal readonly Vector3D Site;
        internal readonly long Planet;

        internal MatrixD World => _world;
        internal MatrixD Reference => _reference;
        internal BoundingBox Box => _box;
        internal bool Static => _static;
        internal float MaxSlope => _slope;
        internal float MaxVariation => _variation;
        internal float Burial => _burial;
        internal int Eligible => _eligible;
        private readonly int _eligible;

        // A remote anchor has no planet handle or server-owned grid mapping.
        // SamePlacement still checks the displayed rules, frame and verdict.
        internal GroundAnchor(long planet, Vector3D site, MatrixD world, MatrixD reference,
            BoundingBox box, bool stationary, float slope, float variation, float burial,
            float effective, int eligible, GroundMotion motion)
        {
            Planet = planet;
            Site = site;
            _world = world;
            _reference = reference;
            _box = box;
            _static = stationary;
            _slope = slope;
            _variation = variation;
            _burial = burial;
            _effective = effective;
            _eligible = eligible;
            Motion = motion;
            _indices = new int[0];
            _boxes = new BoundingBox[0];
        }

        internal GroundAnchor(GroundTrial trial, LivePiece piece, LiveGroup group, PlanetGround planet)
        {
            Site = trial.Site;
            Planet = planet.Id;
            _terrainToken = planet.TerrainToken;
            _centre = planet.Centre;
            _radius = planet.Radius;
            _step = planet.Terrain.SampleStep;
            _world = piece.World;
            _reference = piece.Pose.GridWorld;
            Motion = new GroundMotion(piece, group);
            _box = trial.Box;
            _static = trial.Static;
            _slope = trial.MaxSlope;
            _variation = trial.MaxVariation;
            _burial = trial.Burial;
            _effective = trial.Effective;
            int index = 0, count = 0;
            BoundingBox box;
            while (_static && PieceStand.NextSmall(trial.Measure, ref index, out box)) count++;
            if (count > (StandingPreview.MostCalls - 2) / 9) throw new InvalidOperationException("Too many grids.");
            _eligible = count;
            _indices = new int[count];
            _boxes = new BoundingBox[count];
            index = 0;
            for (int i = 0; i < count; i++)
            {
                PieceStand.NextSmall(trial.Measure, ref index, out _boxes[i]);
                _indices[i] = index - 1;
            }
        }

        internal bool OnPlanet(PlanetGround planet)
        {
            return planet != null && planet.TerrainToken == _terrainToken && planet.Id == Planet && planet.Centre == _centre &&
                planet.Radius == _radius && planet.Terrain != null && planet.Terrain.SampleStep == _step;
        }

        // Geometry is retained independently of the sampled prefix. Include
        // unsampled small grids and their original indices on every comparison.
        internal bool SamePlacement(GroundAnchor other, Standing before, Standing after)
        {
            if (other == null || _terrainToken != other._terrainToken || Planet != other.Planet ||
                _centre != other._centre || _step != other._step || _radius != other._radius ||
                _static != other._static || _slope != other._slope || _variation != other._variation ||
                _burial != other._burial || _effective != other._effective || _eligible != other._eligible ||
                _indices.Length != other._indices.Length ||
                !GroundMotion.Close(_reference, other._reference) || !GroundMotion.Close(_world, other._world) ||
                !(Vector3D.Distance(Site, other.Site) <= GroundMotion.Metres) ||
                !SameBox(_box, other._box, other._world, false) ||
                before.Code != after.Code || before.Limit != after.Limit ||
                before.CheckedGrids != after.CheckedGrids || before.Samples != after.Samples ||
                !(Math.Abs(before.Bottom - after.Bottom) <= GroundMotion.Metres) ||
                !(Math.Abs(before.Slope - after.Slope) <= 0.1) ||
                !((Headings.Direction(before.Footprint.Heading) - Headings.Direction(after.Footprint.Heading)).Length()
                    <= GroundMotion.Direction) ||
                !GroundMotion.Close(before.World, after.World) ||
                !GroundMotion.SameBox(_box, before.World, other._box, after.World)) return false;
            for (int i = 0; i < _indices.Length; i++)
                if (_indices[i] != other._indices[i] ||
                    !SameBox(_boxes[i], other._boxes[i], other._world, false) ||
                    !GroundMotion.SameBox(_boxes[i], before.World, other._boxes[i], after.World)) return false;
            return true;
        }

        internal bool Matches(GroundTrial trial, LivePiece piece, LiveGroup group, PlanetGround planet, bool exact)
        {
            if (!OnPlanet(planet) || trial.Static != _static || trial.MaxSlope != _slope ||
                trial.MaxVariation != _variation || trial.Burial != _burial || trial.Effective != _effective ||
                !GroundMotion.Close(_world, piece.World) || !GroundMotion.Close(_reference, piece.Pose.GridWorld) ||
                Vector3D.Distance(Site, trial.Site) > GroundMotion.Metres || !Motion.Matches(null, group) ||
                !SameBox(_box, trial.Box, piece.World, exact)) return false;
            int index = 0, n = 0;
            BoundingBox box;
            while (_static && PieceStand.NextSmall(trial.Measure, ref index, out box))
            {
                if (n >= _indices.Length || _indices[n] != index - 1 ||
                    !SameBox(_boxes[n], box, piece.World, exact)) return false;
                n++;
            }
            return n == _indices.Length;
        }

        private bool SameBox(BoundingBox original, BoundingBox current, MatrixD world, bool exact)
        {
            if (exact && (original.Min != current.Min || original.Max != current.Max)) return false;
            return GroundMotion.SameBox(original, _world, current, world);
        }
    }
}
