using System;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    /// <summary>
    /// One shared surface, verified by the caller. A planet has a centre. On a
    /// plane all verticals are parallel. A map never queries terrain or gravity.
    /// </summary>
    public sealed class GroundMap
    {
        internal const string CurrentNote = "Measured current pivots. Terrain will set height and tilt again.";
        private readonly Vector3D _origin, _up;
        private readonly Vector3D? _centre;
        private readonly double _parentLift, _childLift;
        private readonly PiecePose _ancestor;
        private readonly bool _current;

        private GroundMap(Vector3D origin, Vector3D up, Vector3D? centre, bool current,
            double parentLift, double childLift, PiecePose ancestor)
        {
            _origin = origin;
            _up = up;
            _centre = centre;
            _current = current;
            _parentLift = parentLift;
            _childLift = childLift;
            _ancestor = ancestor;
        }

        /// <summary>Author a new layout on the level plane at the surface under the parent.</summary>
        public static GroundMap Current(Vector3D origin, Vector3D up, Vector3D? centre)
        {
            return new GroundMap(origin, up, centre, true, 0, 0, null);
        }

        /// <summary>
        /// Invert a known standing layout. Each lift is Bottom minus Box.Min.Y.
        /// For a fixed parent supply its nearest standing ancestor and that ancestor's lift.
        /// </summary>
        public static GroundMap Standing(Vector3D origin, Vector3D up, Vector3D? centre,
            double parentLift, double childLift, PiecePose parentAncestor = null)
        {
            return new GroundMap(origin, up, centre, false, parentLift, childLift, parentAncestor);
        }

        // A current layout knows the box contribution to PieceStand's lift.
        // Leave the unknown terrain fit to the new site. Standing maps already
        // supply the entire lift, including the box, to Project.
        internal static MatrixD CurrentPose(PiecePose pose, MatrixD world)
        {
            world.Translation += world.Up * pose.Measure.Box.Min.Y;
            return world;
        }

        internal bool IsCurrent => _current;

        internal string Measure(MatrixD parent, MatrixD child, out Measurement value)
        {
            value = null;
            if (!_origin.IsValid() || !PiecePose.Unit(_up))
                return "Ground placement needs a valid level plane and gravity.";
            Vector3D normal = Vector3D.Normalize(_up);
            if (_centre.HasValue && !MatchesOrigin(normal))
                return "The level plane and planet centre disagree.";

            MatrixD standing = parent;
            if (_ancestor != null)
            {
                string failure = PiecePose.Recover(_ancestor, "Standing ancestor", out standing);
                if (failure != null) return failure;
            }
            Vector3D from, forward, to, facing;
            string error = Project(standing, _parentLift, normal, out from, out forward);
            if (error != null) return "Parent: " + error;
            error = Project(child, _childLift, normal, out to, out facing);
            if (error != null) return "Child: " + error;

            Vector3D right = Vector3D.Cross(forward, normal);
            if (_ancestor != null)
            {
                // PinPlain accumulates the whole fixed chain before taking its XZ and turn.
                MatrixD local = PiecePose.Relative(standing, parent);
                from += local.Translation.X * right - local.Translation.Z * forward;
                Vector2D direction = Headings.Direction(PlanJob.PinnedTurn(local));
                forward = direction.X * right - direction.Y * forward;
                right = Vector3D.Cross(forward, normal);
            }

            Vector3D delta = to - from;
            var offset = new Vector3D(Vector3D.Dot(delta, right), 0, -Vector3D.Dot(delta, forward));
            double yaw = Headings.Of(new Vector2D(Vector3D.Dot(facing, right), -Vector3D.Dot(facing, forward)));
            value = new Measurement(offset, yaw, _current
                ? CurrentNote : null);
            return null;
        }

        private bool MatchesOrigin(Vector3D normal)
        {
            Vector3D radial = Vector3D.Normalize(_origin - _centre.Value);
            return (radial - normal).Length() <= 1e-5;
        }

        private string Project(MatrixD world, double lift, Vector3D normal, out Vector3D point, out Vector3D heading)
        {
            point = heading = Vector3D.Zero;
            Vector3D ground = world.Translation - world.Up * lift;
            Vector3D up = _centre.HasValue ? Vector3D.Normalize(ground - _centre.Value) : normal;
            double dot = Vector3D.Dot(up, normal);
            if (!ground.IsValid() || !PiecePose.Unit(up) || !(dot > 0.05))
                return "cannot project this position onto the shared ground map.";

            // Intersect the vertical with the site plane. PieceStand also adds a
            // multiple of the local vertical to Forward when fitting a slope.
            Vector3D v = ground - _origin;
            point = v - up * (Vector3D.Dot(v, normal) / dot);
            Vector3D level = world.Forward - up * Vector3D.Dot(world.Forward, up);
            if (level.Length() < PlanJob.NoHeadingLength)
                return "forward is nearly vertical. A ground heading is ambiguous.";
            heading = Vector3D.Normalize(level - up * (Vector3D.Dot(level, normal) / dot));
            return point.IsValid() && PiecePose.Unit(heading) ? null : "invalid ground projection.";
        }
    }
}
