using System.Collections.Generic;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    public sealed class WheelReading
    {
        public long Grid;
        public Vector3I Cell;
        public Vector3D Hub;
        public double Radius;
        public SurfaceHit? Hit;
        // One contact, or every surface used to establish a clearance.
        internal readonly List<SurfaceHit> Surfaces = new List<SurfaceHit>(3);
        internal readonly List<MatrixD> SupportWorlds = new List<MatrixD>(3);
        // Minimum clearance above the resting position across confirmed
        // probes, in metres. Any unresolved probe rules out reporting a gap.
        public double? Gap;
    }

    public sealed class WheelSurvey
    {
        public const int Limit = 8;
        public readonly List<WheelReading> Readings = new List<WheelReading>();
        public int Total, Samples, Casts;
        public bool Incomplete;
    }

    public sealed partial class Support
    {
        private WheelReading _reading;

        // Separate from Measure's aggregate decision. Every tyre has its
        // own evidence, including on a rover straddling a deck and terrain.
        public static WheelSurvey ReadWheels(LiveGroup group, Vector3D down, ISupportRays rays)
        {
            var result = new WheelSurvey();
            var probes = SupportColumns.WheelProbes(group, out result.Total);
            if (!PiecePose.Unit(down) || rays == null)
            {
                result.Incomplete = result.Total > 0;
                return result;
            }
            var survey = new Support();
            survey.Aim(down);
            foreach (var wheel in probes)
            {
                if (survey.Samples >= MaxColumns || survey.Casts >= MaxCasts) break;
                var reading = new WheelReading { Grid = wheel.Grid, Cell = wheel.Cell, Hub = wheel.Hub, Radius = wheel.Radius };
                survey._reading = reading;
                survey.Failure = null;
                survey._tied = false;
                survey.Sample(group, wheel.Hub + down * wheel.Radius, rays, wheel);
                if (!reading.Gap.HasValue) reading.Surfaces.Clear();
                if (reading.Hit.HasValue) reading.Surfaces.Add(reading.Hit.Value);
                result.Readings.Add(reading);
                if (survey.Failure != null || (!reading.Hit.HasValue && !reading.Gap.HasValue))
                    result.Incomplete = true;
            }
            result.Samples = survey.Samples;
            result.Casts = survey.Casts;
            result.Incomplete |= result.Readings.Count < result.Total;
            return result;
        }

        private bool OwnsUnderside(LiveGroup group, SupportColumns.Tyre wheel, SurfaceHit bottom)
        {
            if (!wheel.Unique || bottom.Id != wheel.Grid || Vector3D.Dot(bottom.Normal, _down) <= 0) return false;
            foreach (var hit in _hits)
                if (hit.Kind == SurfaceKind.Grid && hit.Id != bottom.Id && group.Contains(hit.Id) &&
                    Vector3D.Distance(hit.Point, bottom.Point) <= Tie) return false;
            return true;
        }

        private bool IsGap(SurfaceHit hit, Vector3D bottom)
        {
            return hit.Id != 0 && PiecePose.Unit(hit.Normal) && Vector3D.Dot(hit.Normal, -_down) > 0.2 &&
                Clearance(hit, bottom) > 0.008;
        }

        private void CheckGap(LiveGroup group, ISupportRays rays, SurfaceHit hit, Vector3D bottom)
        {
            var reverse = Vector3D.Normalize(_down * 2 - _tilt);
            var through = hit.Point - reverse * (Vector3D.Dot(hit.Point - bottom, _down) / Vector3D.Dot(reverse, _down));
            SurfaceHit second;
            if (First(group, rays, through, reverse, bottom, out second, true) ||
                Failure != null || _tied || second.Id != hit.Id || second.Kind != hit.Kind ||
                !IsGap(second, bottom) || (second.Point - hit.Point).LengthSquared() > 0.000025) return;
            _reading.Surfaces.Add(hit);
            _reading.Gap = Clearance(hit, bottom);
        }
    }
}
