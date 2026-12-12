using System;
using System.Collections.Generic;
using System.Globalization;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game.Entities;
using Scrapyard.Engine.Directing;
using VRageMath;

namespace Scrapyard.Game.Directing
{
    /// <summary>
    /// No enabled safe zone touches the circle: a zone refuses when the distance from the
    /// candidate's centre to it is at most the candidate's radius. The distance to a sphere
    /// zone is to its centre less its radius, to a box zone to the nearest point of the turned
    /// box, and 0 inside either, so a candidate wholly inside a zone, one of radius 0 among
    /// them, and one that only touches it are refused. Game thread only.
    /// </summary>
    /// <remarks>
    /// The game's own tests are not used: its sphere and turned-box intersections are strict
    /// and miss an exact contact, and the box's misses a sphere of radius 0 inside it. Its
    /// lookup, <see cref="MySessionComponentSafeZones.GetSafeZonesInAABB"/>, is no superset of
    /// the zones a box touches: it keeps each zone at its centre ± 501 m in cells of 5 km,
    /// while a box zone of 1000 m a side reaches 866 m from its centre. The box it is asked
    /// with is therefore made larger by 400 m on every side, and each
    /// zone it gives is tested here.
    /// </remarks>
    public sealed class SafeZonesCheck : ISiteCheck
    {
        // Metres added to every side of the box a lookup asks with: the farthest corner of the
        // largest box zone, 866 m, less the 501 m the lookup keeps, and more.
        private const double LookupPadding = 400;

        // Cleared before and after every lookup: nothing is kept from one call to the next.
        private readonly List<MySafeZone> _zones = new List<MySafeZone>();

        public string Name
        {
            get { return "safezones"; }
        }

        public string Refuse(SiteCandidate candidate)
        {
            Vector3D centre = candidate.Centre;
            double radius = candidate.Radius;
            _zones.Clear();
            try
            {
                Lookup(centre, radius, _zones);
                foreach (MySafeZone zone in _zones)
                {
                    if (!zone.Enabled || zone.MarkedForClose)
                        continue;

                    double distance = Distance(zone, centre);
                    if (distance <= radius)
                        return "the safe zone " + zone.EntityId.ToString(CultureInfo.InvariantCulture) + (distance > 0 ? " is " + distance.ToString("0", CultureInfo.InvariantCulture) + " m from its centre" : " holds its centre");
                }

                return null;
            }
            finally
            {
                _zones.Clear();
            }
        }

        /// <summary>
        /// Whether an enabled zone holds the point, by the game's <c>Contains(point)</c>, which is
        /// right for both shapes. <paramref name="buffer"/> is the caller's, cleared before and
        /// after.
        /// </summary>
        public static bool InEnabledZone(Vector3D point, List<MySafeZone> buffer)
        {
            buffer.Clear();
            try
            {
                Lookup(point, 0, buffer);
                foreach (MySafeZone zone in buffer)
                {
                    if (zone.Enabled && !zone.MarkedForClose && zone.Contains(point))
                        return true;
                }

                return false;
            }
            finally
            {
                buffer.Clear();
            }
        }

        // The distance from the point to the zone's shape; 0 inside it. Whether it is enabled does not count.
        private static double Distance(MySafeZone zone, Vector3D point)
        {
            if (zone.Shape == MySafeZoneShape.Sphere)
                return Math.Max(Vector3D.Distance(point, zone.PositionComp.GetPosition()) - zone.Radius, 0);

            // In the zone's own frame its box is its local box.
            BoundingBox local = zone.PositionComp.LocalAABB;
            Vector3D inZone = Vector3D.Transform(point, MatrixD.Invert(zone.WorldMatrix));
            return new BoundingBoxD(local.Min, local.Max).Distance(inZone);
        }

        // The zones the game's lookup gives for a sphere, asked with its box made larger by
        // the padding.
        private static void Lookup(Vector3D centre, double radius, List<MySafeZone> into)
        {
            double reach = Math.Max(radius, 0) + LookupPadding;
            MySessionComponentSafeZones.GetSafeZonesInAABB(new BoundingBoxD(centre - reach, centre + reach), into);
        }
    }
}
