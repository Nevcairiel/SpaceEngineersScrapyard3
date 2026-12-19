using System;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    public static partial class GroundWire
    {
        private sealed partial class Writer
        {
            private void Cell(Vector3I cell) { Put(cell.X, 4); Put(cell.Y, 4); Put(cell.Z, 4); }

            private void Wheels(WheelSurvey survey, Vector3D origin)
            {
                Put(survey?.Total ?? 0, 2);
                Put(survey?.Samples ?? 0, 1); Put(survey?.Casts ?? 0, 1);
                Put(survey != null && survey.Incomplete ? 1 : 0, 1);
                Put(survey?.Readings.Count ?? 0, 1);
                if (survey == null) return;
                foreach (var mark in survey.Readings)
                {
                    Put(mark.Grid); Cell(mark.Cell); Vector(mark.Hub); Float((float)mark.Radius);
                    Put(mark.Gap.HasValue ? 2 : mark.Hit.HasValue ? 1 : 0, 1);
                    if (mark.Gap.HasValue) Real(mark.Gap.Value);
                    Put(mark.Surfaces.Count, 1);
                    Put(mark.SupportWorlds.Count, 1);
                    foreach (var hit in mark.Surfaces)
                    {
                        Put((int)hit.Kind, 1); Put(hit.Id); Point((Vector3)(hit.Point - origin));
                    }
                    foreach (var pose in mark.SupportWorlds) Pose(pose);
                }
            }
        }

        private sealed partial class Reader
        {
            private Vector3I Cell() => new Vector3I((int)Get(4), (int)Get(4), (int)Get(4));

            private WheelSurvey Wheels(long[] ids, Vector3I?[] wheels, Vector3D origin, bool stale)
            {
                var survey = new WheelSurvey
                {
                    Total = Count(LivePiece.MaxBlocks, 2), Samples = Count(Support.MaxColumns),
                    Casts = Count(Support.MaxCasts), Incomplete = Count(1) != 0
                };
                int n = Count(WheelSurvey.Limit);
                Require(n <= survey.Total && (survey.Incomplete || n == survey.Total) &&
                    n <= survey.Samples && survey.Samples <= n * 3 && survey.Casts >= survey.Samples &&
                    survey.Casts <= survey.Samples * 3);
                int known = 0, matched = 0, confirmed = 0;
                foreach (var wheel in wheels) if (wheel.HasValue) known++;
                if (stale) Require(survey.Total == 0 && !survey.Incomplete);
                else Require(survey.Total >= known);
                for (int i = 0; i < n; i++)
                {
                    var mark = new WheelReading { Grid = Get(), Cell = Cell(), Hub = Vector(), Radius = Float() };
                    int member = Array.IndexOf(ids, mark.Grid);
                    Require(member >= 0 && (!wheels[member].HasValue || wheels[member] == mark.Cell));
                    if (wheels[member].HasValue) matched++;
                    // The snapshot allows at most a million cells. The longest
                    // side of a wheel cannot exceed that many large cells.
                    Require(mark.Radius > 0 && mark.Radius <= 1250000);
                    foreach (var prior in survey.Readings) Require(mark.Grid != prior.Grid || mark.Cell != prior.Cell);
                    int kind = Count(2);
                    if (kind == 2)
                    {
                        mark.Gap = Real();
                        Require(mark.Gap > 0 && mark.Gap <= 1);
                    }
                    int surfaces = Count(3), poses = Count(surfaces);
                    Require(kind == 0 ? surfaces == 0 && survey.Incomplete :
                        (kind == 1 ? surfaces == 1 : surfaces > 0) && (poses == surfaces || survey.Incomplete));
                    confirmed += surfaces;
                    for (int j = 0; j < surfaces; j++)
                    {
                        var hit = new SurfaceHit { Kind = (SurfaceKind)Count(2), Id = Get(), Point = origin + Point() };
                        Require(hit.Kind != SurfaceKind.Unknown && hit.Id != 0 && Array.IndexOf(ids, hit.Id) < 0 &&
                            hit.Point.LengthSquared() < 1e16 &&
                            Vector3D.Distance(hit.Point, mark.Hub) <= mark.Radius * 1.38 + 8);
                        mark.Surfaces.Add(hit);
                        if (kind == 1) mark.Hit = hit;
                    }
                    for (int j = 0; j < poses; j++) mark.SupportWorlds.Add(Pose());
                    survey.Readings.Add(mark);
                }
                // Each confirmed surface needs an underside cast and two
                // agreeing approaches. Unresolved probes can stop earlier.
                Require(confirmed <= survey.Samples && survey.Casts >= survey.Samples + 2 * confirmed);
                if (!stale) Require(known - matched <= survey.Total - n);
                return survey;
            }
        }
    }
}
