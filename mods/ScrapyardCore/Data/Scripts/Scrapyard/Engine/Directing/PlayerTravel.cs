using System;
using VRageMath;

namespace Scrapyard.Engine.Directing
{
    /// <summary>
    /// What the director keeps of one player, in memory for as long as the director lives:
    /// after a restart every player is new to the director.
    /// </summary>
    public sealed class PlayerTravel
    {
        /// <summary>The identity id the game gives the player in this world.</summary>
        public long Id;

        /// <summary>The player has a travel point.</summary>
        public bool HasPoint;

        /// <summary>Where the travel distance is measured from.</summary>
        public Vector3D Point;

        /// <summary>The entity id of the planet the travel point is on.</summary>
        public long Planet;

        /// <summary>The player's first attempt, which skips the chance, is used.</summary>
        public bool FirstUsed;

        /// <summary>An attempt was opened and has had no outcome yet.</summary>
        public bool Open;

        /// <summary>
        /// The director's tick from which the player is due for an evaluation. One who waits for
        /// a slot is due earlier, at a run that finds a slot free.
        /// </summary>
        public long EvaluateAt;

        /// <summary>The director's tick before which no attempt is made for the player after one that failed.</summary>
        public long RetryAt;

        /// <summary>The player was noted, at an evaluation, since the record was made.</summary>
        public bool Seen;

        /// <summary>
        /// Where the way that gives the next heading starts: where the heading was last set, or
        /// where the player was first noted. Moves only when a heading is set.
        /// </summary>
        public Vector3D From;

        /// <summary>
        /// The direction of travel: a unit vector, level where the player was last noted, or
        /// zero when none was seen yet, since the last change of planet, or within its life.
        /// </summary>
        public Vector3D Heading;

        /// <summary>The entity id of the planet the player was on at the last note.</summary>
        public long NotedPlanet;

        /// <summary>The director's tick at which <see cref="Heading"/> was last set from a way.</summary>
        public long HeadingSetAt;

        /// <summary>The director's tick at which the player was last noted.</summary>
        public long NotedAt;

        /// <summary>
        /// The director's tick from which the player waits for a free placement slot: their
        /// evaluation found every slot busy. 0: not waiting.
        /// </summary>
        public long WaitingSince;

        /// <summary>
        /// The director's tick before which no attempt is made for the player after a cluster of
        /// theirs landed.
        /// </summary>
        public long CooldownUntil;

        /// <summary>
        /// The number of the last placement job made for the player; numbers rise with each job
        /// and begin at 1. 0: none yet.
        /// </summary>
        public long LastJob;

        /// <summary>How the last attempt ended, in words for the status. Null: none ended yet.</summary>
        public string Outcome;

        // The outcome when it is private: it holds an exception's message, which must not leave
        // the server. Null otherwise.
        internal string PrivateOutcome;

        // The outcome for reports: a fixed sentence in place of a private one. Compared as text,
        // so that an outcome written to Outcome directly is shown as it is.
        internal string ReportOutcome => PrivateOutcome == Outcome && Outcome != null ? "Spawn failed. Check the server log." : Outcome;

        // Sets how the last attempt ended, and whether that text is private.
        internal void SetOutcome(string text, bool isPrivate)
        {
            Outcome = text;
            PrivateOutcome = isPrivate ? text : null;
        }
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
        /// Whether a player is higher above the ground under them than
        /// <paramref name="most"/> metres, with the height. For a most of 0 or below, and where
        /// the height is no number, they never are.
        /// </summary>
        public static bool TooHigh(Vector3D position, Vector3D ground, Vector3D centre, double most, out double height)
        {
            height = Vector3D.Distance(position, centre) - Vector3D.Distance(ground, centre);
            return most > 0 && height > most;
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
        /// Notes the player at <paramref name="position"/> on the planet
        /// <paramref name="planet"/> at the tick <paramref name="now"/>. The first note, and a
        /// note on another planet than the last one, sets <see cref="PlayerTravel.From"/> there,
        /// clears the heading and remembers the planet. Later, the level part of the way from
        /// <see cref="PlayerTravel.From"/>, the part across <paramref name="up"/> (a unit
        /// vector), becomes the heading once it is at least <paramref name="seen"/> metres; From
        /// moves to the position and the tick is remembered. Until then From stays, so slow
        /// travel adds up. A heading set <paramref name="headingLife"/> ticks ago or longer
        /// becomes zero then (for a life of 0 or below, at every note that does not set one),
        /// and From still stays; a younger one is made level at <paramref name="up"/>: zero
        /// when less than 1e-6 of it is left, unchanged when that can't be worked out (an up
        /// that is no number).
        /// <para>
        /// A note that comes <paramref name="headingLife"/> ticks or more after the previous one,
        /// for a life above 0, is like a first note on its planet: whatever the player did in
        /// between, such as dying and coming back far away, is no way travelled.
        /// </para>
        /// <para>
        /// A way whose length is not a finite number sets no heading and leaves From where it
        /// is; a From that is not a finite number is replaced by the position, as at the first
        /// note but with the heading kept or expired as above, so that it is never stuck there.
        /// </para>
        /// </summary>
        public static void Note(PlayerTravel record, long planet, Vector3D position, Vector3D up, long now, double seen, long headingLife)
        {
            if (!record.Seen || record.NotedPlanet != planet || headingLife > 0 && now - record.NotedAt >= headingLife)
            {
                record.From = position;
                record.Heading = Vector3D.Zero;
                record.NotedPlanet = planet;
            }
            else if (!record.From.IsValid())
            {
                record.From = position;
                KeepOrExpire(record, up, now, headingLife);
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
                    record.HeadingSetAt = now;
                }
                else
                {
                    KeepOrExpire(record, up, now, headingLife);
                }
            }

            record.NotedAt = now;
            record.Seen = true;
        }

        // A heading past its life becomes zero; a younger one is made level at up.
        private static void KeepOrExpire(PlayerTravel record, Vector3D up, long now, long headingLife)
        {
            if (record.Heading != Vector3D.Zero && (headingLife <= 0 || now - record.HeadingSetAt >= headingLife))
            {
                record.Heading = Vector3D.Zero;
                return;
            }

            KeepLevel(record, up);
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
