using System;
using VRageMath;

namespace Scrapyard.Engine.Directing
{
    /// <summary>
    /// What the director keeps of one player. The travel point, the planet, whether the first
    /// attempt is used and whether an attempt is open are saved with the world; the rest is of
    /// this session and starts anew at a load.
    /// </summary>
    public sealed class PlayerTravel
    {
        /// <summary>The identity id the game gives the player in this world.</summary>
        public long Id;

        /// <summary>The player has a travel point. Saved.</summary>
        public bool HasPoint;

        /// <summary>Where the travel distance is measured from. Saved.</summary>
        public Vector3D Point;

        /// <summary>The entity id of the planet the travel point is on. Saved.</summary>
        public long Planet;

        /// <summary>The player's first attempt in this world, which skips the chance, is used. Saved.</summary>
        public bool FirstUsed;

        /// <summary>An attempt was opened and has had no outcome yet. Saved.</summary>
        public bool Open;

        /// <summary>The director's tick at which the player is evaluated next.</summary>
        public long EvaluateAt;

        /// <summary>The director's tick before which no attempt is made for the player after one that failed.</summary>
        public long RetryAt;

        /// <summary>The player was noted at an evaluation, and <see cref="Last"/> is where.</summary>
        public bool Seen;

        /// <summary>Where the player was at the last evaluation.</summary>
        public Vector3D Last;

        /// <summary>
        /// Where the way that gives the next heading starts: where the heading was last set, or
        /// where the player was first noted. Moves only when a heading is set.
        /// </summary>
        public Vector3D From;

        /// <summary>
        /// The direction of travel: a unit vector, level where the player was last noted, or
        /// zero when none was seen yet.
        /// </summary>
        public Vector3D Heading;

        /// <summary>A placement job of theirs runs.</summary>
        public bool InFlight;

        /// <summary>How the last attempt ended, in words for the status. Null: none ended yet.</summary>
        public string Outcome;
    }

    /// <summary>How far a player has travelled, and which way.</summary>
    public static class Travel
    {
        /// <summary>
        /// The distance from one point to another along a planet's surface, in metres: the
        /// angle between them as seen from the centre, times the radius. How high either point
        /// is does not count.
        /// </summary>
        public static double AlongSurface(Vector3D a, Vector3D b, Vector3D centre, double radius)
        {
            Vector3D from = a - centre;
            Vector3D to = b - centre;
            // The arc tangent keeps a small angle that the arc cosine of the dot product loses:
            // two points a metre apart on a small planet are one metre apart.
            return Math.Atan2(Vector3D.Cross(from, to).Length(), from.Dot(to)) * radius;
        }

        /// <summary>
        /// The player has travelled far enough for an attempt: they have no travel point yet,
        /// or it is on another planet than theirs, or they are at least <paramref name="trigger"/>
        /// metres from it along the surface. A travel point that can't be measured from is far
        /// enough: one that is no finite number, one within a metre of the planet's centre, and
        /// any on a planet whose radius is not above 0. A player on no planet, or one that
        /// <paramref name="planet"/> is not, is never far enough. The planet of the travel point
        /// is asked for nothing.
        /// </summary>
        public static bool FarEnough(PlayerTravel record, PlayerState state, PlanetGround planet, double trigger)
        {
            if (state.Planet == 0 || planet == null || planet.Id != state.Planet)
                return false;
            if (!record.HasPoint || record.Planet != state.Planet)
                return true;
            if (!(planet.Radius > 0) || (record.Point - planet.Centre).LengthSquared() < 1)
                return true;

            // Written so that a distance that is not a number is far enough: a point that can't
            // be measured from would hold the player on this planet for ever.
            return !(AlongSurface(record.Point, state.Position, planet.Centre, planet.Radius) < trigger);
        }

        /// <summary>
        /// Notes where the player is, as <see cref="PlayerTravel.Last"/>. The first note sets
        /// <see cref="PlayerTravel.From"/> there and gives no heading. Later, the level part of
        /// the way from <see cref="PlayerTravel.From"/>, the part across <paramref name="up"/>
        /// (a unit vector), becomes the heading once it is at least <paramref name="seen"/>
        /// metres, and From moves to the position. Until then From stays, so slow travel adds
        /// up, and the kept heading is made level at <paramref name="up"/>: zero when less than
        /// 1e-6 of it is left, unchanged when that can't be worked out (an up that is no
        /// number).
        /// <para>
        /// A way whose length is not a finite number sets no heading and leaves From where it
        /// is; a From that is not a finite number is replaced by the position, as at the first
        /// note, so that it is never stuck there.
        /// </para>
        /// </summary>
        public static void Note(PlayerTravel record, Vector3D position, Vector3D up, double seen)
        {
            if (!record.Seen || !record.From.IsValid())
            {
                record.From = position;
                if (record.Seen)
                    KeepLevel(record, up);
            }
            else
            {
                Vector3D way = position - record.From;
                Vector3D level = way - up * way.Dot(up);
                double length = level.Length();
                if (length >= seen && length > 0 && !double.IsInfinity(length))
                {
                    record.Heading = level / length;
                    record.From = position;
                }
                else
                {
                    KeepLevel(record, up);
                }
            }

            record.Last = position;
            record.Seen = true;
        }

        // The kept heading, made level at up.
        private static void KeepLevel(PlayerTravel record, Vector3D up)
        {
            Vector3D heading = record.Heading;
            Vector3D level = heading - up * heading.Dot(up);
            double length = level.Length();
            if (double.IsNaN(length) || double.IsInfinity(length))
                return;
            record.Heading = length < 1e-6 ? Vector3D.Zero : level / length;
        }
    }
}
