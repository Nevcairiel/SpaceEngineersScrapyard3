using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Content.Schema;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    /// <summary>A local prediction using the effective bottom as the site.</summary>
    public sealed class GroundTrial
    {
        public readonly Vector3D Site;
        public readonly FrameSource Source;
        public readonly bool OtherGroups;
        public readonly float Effective;
        private readonly StructureDef _definition;
        private readonly Vector3D _forward;

        public float Offset => _definition.GroundOffset;
        public float MaxSlope => _definition.MaxSlope;
        public float MaxVariation => _definition.MaxHeightVariation;
        public float Burial => _definition.MinimumBurial;
        public bool Static => _definition.Piece.HasStatic;
        public BoundingBox Box => _definition.Piece.Box;

        private GroundTrial(LivePiece piece, StructureDef loaded, float burial, float? offset)
        {
            Site = GroundMap.CurrentPose(piece.Pose, piece.World).Translation;
            _forward = piece.World.Forward;
            Source = piece.Source;
            OtherGroups = piece.PrefabGroups > 1;
            Effective = loaded == null ? ContentDefaults.GroundOffset : loaded.GroundOffset;
            _definition = new StructureDef
            {
                Piece = piece.Pose.Measure,
                GroundOffset = offset ?? Effective,
                MaxSlope = loaded == null ? ContentDefaults.MaxSlope : loaded.MaxSlope,
                MaxHeightVariation = loaded == null ? ContentDefaults.MaxHeightVariation : loaded.MaxHeightVariation,
                MinimumBurial = loaded == null ? burial : loaded.MinimumBurial
            };
        }

        public static string Create(LivePiece piece, ContentRegistry content, float burial, float? offset, out GroundTrial trial)
        {
            trial = null;
            if (piece == null || piece.Pose == null) return "The selected grid is unavailable.";
            if (piece.IsPart) return "Inspect the main group of " + LivePiece.Label(piece.OwnerKey) + " to set its ground offset.";
            StructureDef loaded = null;
            if (piece.Source == FrameSource.Tracked)
            {
                if (content == null || !content.Structures.TryGetValue(piece.Key, out loaded) || loaded.Piece != piece.Pose.Measure)
                    return "The structure definition changed. Inspect again.";
            }
            else if (piece.Source != FrameSource.Live) return "Inspect without a named override.";
            if (offset.HasValue && (float.IsNaN(offset.Value) || float.IsInfinity(offset.Value)))
                return "Enter a finite ground offset.";
            trial = new GroundTrial(piece, loaded, burial, offset);
            return null;
        }

        internal PieceMeasure Measure => _definition.Piece;

        public long Work(double step)
        {
            int largest;
            return StandingPreview.Work(_definition.Piece, step, out largest);
        }

        // Charge this map-origin call separately from the standing samples.
        public string Start(PlanetGround planet, out StandingPreview preview)
        {
            return Begin(planet, null, out preview);
        }

        public string StartFit(PlanetGround planet, bool fresh, out StandingPreview preview)
        {
            return Begin(planet, fresh, out preview);
        }

        private string Begin(PlanetGround planet, bool? fresh, out StandingPreview preview)
        {
            preview = null;
            if (planet == null || planet.Terrain == null || !Site.IsValid()) return "No single planet at this grid.";
            var terrain = new CheckedTerrain(planet);
            var frame = new MapFrame(terrain, Site);
            if (!frame.Origin.IsValid() || !PiecePose.Unit(frame.Up)) return "Cannot read the planet surface.";
            var direction = new Vector2D(Vector3D.Dot(_forward, frame.Right), -Vector3D.Dot(_forward, frame.Forward));
            if (!(direction.Length() >= PlanJob.NoHeadingLength)) return "The grid faces nearly straight up or down.";
            double heading = Headings.Of(direction);
            if (double.IsNaN(heading) || double.IsInfinity(heading)) return "Cannot determine heading.";
            if (fresh.HasValue && !(Burial >= 0 && Burial <= float.MaxValue)) return "Invalid minimum burial.";
            preview = fresh.HasValue
                ? StandingPreview.ForOffsets(terrain, frame, _definition, heading, Site, fresh.Value)
                : new StandingPreview(terrain, frame, _definition, heading);
            return null;
        }

        // A missing height map can return the planet centre, which is finite
        // but cannot be used as a surface sample.
        private sealed class CheckedTerrain : ITerrain
        {
            private readonly PlanetGround _planet;
            internal CheckedTerrain(PlanetGround planet) { _planet = planet; }
            public double SampleStep => _planet.Terrain.SampleStep;
            public Vector3D UpAt(Vector3D point) => point.IsValid()
                ? _planet.Terrain.UpAt(point) : new Vector3D(double.NaN);
            public Vector3D SurfaceAt(Vector3D point)
            {
                if (!point.IsValid()) return new Vector3D(double.NaN);
                var surface = _planet.Terrain.SurfaceAt(point);
                return surface.IsValid() && (surface - _planet.Centre).LengthSquared() >= 1
                    ? surface : new Vector3D(double.NaN);
            }
        }
    }
}
