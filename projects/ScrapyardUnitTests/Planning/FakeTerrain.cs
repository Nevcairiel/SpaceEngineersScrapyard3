using System;
using System.Collections.Generic;
using Scrapyard.Engine.Planning;
using VRageMath;

namespace Scrapyard.UnitTests.Planning
{
    /// <summary>
    /// Terrains for tests. All are given in world coordinates and count how often their
    /// surface is asked for; tests get world points and directions for them from a MapFrame.
    /// Where one wraps another, read the outermost one's count: an inner one also counts
    /// what a test asks of it directly.
    /// </summary>
    public abstract class FakeTerrain : ITerrain
    {
        /// <summary>How often <see cref="SurfaceAt"/> was called, on this terrain itself.</summary>
        public int Calls;

        /// <summary>The widest step, as on a large planet, unless a test sets another.</summary>
        public double SampleStep { get; set; } = GroundSamples.LargestStep;

        public abstract Vector3D UpAt(Vector3D point);

        /// <summary>Every point the surface was asked for, in order, once a test sets a list here.</summary>
        public List<Vector3D> Asked;

        public Vector3D SurfaceAt(Vector3D point)
        {
            Calls++;
            if (Asked != null)
                Asked.Add(point);
            return Surface(point);
        }

        protected abstract Vector3D Surface(Vector3D point);
    }

    /// <summary>Level ground at a height; up is +Y.</summary>
    public sealed class FlatTerrain : FakeTerrain
    {
        private readonly double _height;

        public FlatTerrain(double height = 0)
        {
            _height = height;
        }

        public override Vector3D UpAt(Vector3D point)
        {
            return Vector3D.Up;
        }

        protected override Vector3D Surface(Vector3D point)
        {
            return new Vector3D(point.X, _height, point.Z);
        }
    }

    /// <summary>A plane through the world's origin that falls by an angle towards a level direction; up is +Y.</summary>
    public sealed class SlopeTerrain : FakeTerrain
    {
        private readonly double _fall;
        private readonly Vector3D _downhill;

        public SlopeTerrain(double degrees, Vector3D downhill)
        {
            _fall = Math.Tan(degrees * Math.PI / 180);
            _downhill = Vector3D.Normalize(new Vector3D(downhill.X, 0, downhill.Z));
        }

        public override Vector3D UpAt(Vector3D point)
        {
            return Vector3D.Up;
        }

        protected override Vector3D Surface(Vector3D point)
        {
            double along = point.X * _downhill.X + point.Z * _downhill.Z;
            return new Vector3D(point.X, -_fall * along, point.Z);
        }
    }

    /// <summary>A ball. A point is projected along the line to the centre, as the game does it.</summary>
    public sealed class SphereTerrain : FakeTerrain
    {
        private readonly Vector3D _centre;
        private readonly double _radius;

        public SphereTerrain(Vector3D centre, double radius)
        {
            _centre = centre;
            _radius = radius;
        }

        public override Vector3D UpAt(Vector3D point)
        {
            return Vector3D.Normalize(point - _centre);
        }

        protected override Vector3D Surface(Vector3D point)
        {
            return _centre + Vector3D.Normalize(point - _centre) * _radius;
        }
    }

    /// <summary>Another terrain with a disc of it raised: a block with steep sides.</summary>
    public sealed class BumpTerrain : FakeTerrain
    {
        private readonly ITerrain _inner;
        private readonly Vector3D _centre;
        private readonly double _radius;
        private readonly double _height;

        /// <param name="centre">A point on the inner terrain's surface.</param>
        public BumpTerrain(ITerrain inner, Vector3D centre, double radius, double height)
        {
            _inner = inner;
            _centre = centre;
            _radius = radius;
            _height = height;
            SampleStep = inner.SampleStep;
        }

        public override Vector3D UpAt(Vector3D point)
        {
            return _inner.UpAt(point);
        }

        protected override Vector3D Surface(Vector3D point)
        {
            Vector3D surface = _inner.SurfaceAt(point);
            if (Vector3D.Distance(surface, _centre) > _radius)
                return surface;
            return surface + _inner.UpAt(surface) * _height;
        }
    }

    /// <summary>Another terrain moved in the world. It is asked, and answers, where it is now.</summary>
    public sealed class MovedTerrain : FakeTerrain
    {
        private readonly FakeTerrain _inner;
        private readonly Vector3D _by;

        /// <summary>Makes the point that is given of the inner terrain's. Null: it is moved, no more.</summary>
        public Func<Vector3D, Vector3D> Given;

        public MovedTerrain(FakeTerrain inner, Vector3D by)
        {
            _inner = inner;
            _by = by;
            SampleStep = inner.SampleStep;
        }

        public override Vector3D UpAt(Vector3D point)
        {
            return _inner.UpAt(point - _by);
        }

        protected override Vector3D Surface(Vector3D point)
        {
            Vector3D near = _inner.SurfaceAt(point - _by);
            return Given == null ? near + _by : Given(near);
        }
    }

    /// <summary>
    /// Another terrain left as it is around a point and furrowed everywhere else: beyond
    /// the clear radius the ground rises and drops like a saw's teeth, going outwards, so
    /// that nothing out there passes a small height variation.
    /// </summary>
    public sealed class RidgeTerrain : FakeTerrain
    {
        private readonly ITerrain _inner;
        private readonly Vector3D _centre;
        private readonly double _clearRadius;
        private readonly double _height;
        private readonly double _period;

        /// <param name="centre">A point on the inner terrain's surface.</param>
        public RidgeTerrain(ITerrain inner, Vector3D centre, double clearRadius, double height, double period)
        {
            _inner = inner;
            _centre = centre;
            _clearRadius = clearRadius;
            _height = height;
            _period = period;
            SampleStep = inner.SampleStep;
        }

        public override Vector3D UpAt(Vector3D point)
        {
            return _inner.UpAt(point);
        }

        protected override Vector3D Surface(Vector3D point)
        {
            Vector3D surface = _inner.SurfaceAt(point);
            double beyond = Vector3D.Distance(surface, _centre) - _clearRadius;
            if (beyond <= 0)
                return surface;
            double tooth = beyond / _period;
            return surface + _inner.UpAt(surface) * (_height * (tooth - Math.Floor(tooth)));
        }
    }
}
