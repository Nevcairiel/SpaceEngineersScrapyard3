using System.Collections.Generic;
using System.Globalization;
using Scrapyard.Engine.Tracking;
using VRageMath;

namespace Scrapyard.Engine.Directing
{
    /// <summary>A site a placement job has taken while it plans or spawns there.</summary>
    public struct Reservation
    {
        public long Job;
        public Vector3D Centre;

        /// <summary>In metres.</summary>
        public double Radius;
    }

    /// <summary>The sites the running placement jobs have taken, at most one per job.</summary>
    public sealed class Reservations
    {
        private readonly List<Reservation> _all = new List<Reservation>();

        /// <summary>Every reservation, in no particular order. Its own list: read it, don't change it.</summary>
        public IList<Reservation> All
        {
            get { return _all; }
        }

        /// <summary>Takes a site for a job. A job that has one already has it replaced.</summary>
        public void Reserve(long job, Vector3D centre, double radius)
        {
            var reservation = new Reservation { Job = job, Centre = centre, Radius = radius };
            int index = IndexOf(job);
            if (index >= 0)
                _all[index] = reservation;
            else
                _all.Add(reservation);
        }

        /// <summary>Gives the job's site free. Nothing happens for a job that has none.</summary>
        public void Release(long job)
        {
            int index = IndexOf(job);
            if (index >= 0)
                _all.RemoveAt(index);
        }

        private int IndexOf(long job)
        {
            for (int i = 0; i < _all.Count; i++)
            {
                if (_all[i].Job == job)
                    return i;
            }
            return -1;
        }
    }

    /// <summary>
    /// No player nearer to the circle than the distance. A player is measured straight
    /// through space, from their position to the candidate's centre less its radius, so one
    /// inside the circle is nearer than any distance. Players who are not alive are not
    /// looked at; the player who triggered the candidate is measured like any other. A
    /// player's position or a candidate's centre that is no finite number refuses nothing.
    /// The world is asked for its players at each call; what it throws is not
    /// caught here, and the next call starts with none of what it had given.
    /// </summary>
    public sealed class PlayersCheck : ISiteCheck
    {
        private readonly IDirectorWorld _world;
        private readonly double _minPlayerDistance;
        private readonly List<PlayerState> _players = new List<PlayerState>();

        public PlayersCheck(IDirectorWorld world, double minPlayerDistance)
        {
            _world = world;
            _minPlayerDistance = minPlayerDistance;
        }

        public string Name
        {
            get { return "players"; }
        }

        public string Refuse(SiteCandidate candidate)
        {
            _players.Clear();
            try
            {
                _world.Players(_players);
                for (int i = 0; i < _players.Count; i++)
                {
                    PlayerState player = _players[i];
                    if (!player.Alive)
                        continue;

                    double distance = Vector3D.Distance(player.Position, candidate.Centre) - candidate.Radius;
                    if (distance < _minPlayerDistance)
                    {
                        string name = string.IsNullOrEmpty(player.Name) ? player.Id.ToString(CultureInfo.InvariantCulture) : player.Name;
                        if (distance < 0)
                            return "player " + name + " is inside the circle, " + Metres(-distance) + " from its edge";
                        return "player " + name + " is " + Metres(distance) + " from the circle, nearer than " + Metres(_minPlayerDistance);
                    }
                }
                return null;
            }
            finally
            {
                // The states are not kept from one call to the next.
                _players.Clear();
            }
        }

        private static string Metres(double value)
        {
            return value.ToString("0", CultureInfo.InvariantCulture) + " m";
        }
    }

    /// <summary>
    /// Off the circle of every ended cluster and of every other job's site, and the clearance
    /// off every live cluster's, also one that is still being placed. Distances are between
    /// the centres, straight through space; circles that only touch do not refuse. The
    /// table's lists and the reservations are read as they are when asked, and nothing is
    /// changed. An entry whose centre or radius is no finite number refuses nothing.
    /// </summary>
    public sealed class ClustersCheck : ISiteCheck
    {
        private readonly ClusterTable _table;
        private readonly Reservations _reservations;
        private readonly double _minGridClearance;

        public ClustersCheck(ClusterTable table, Reservations reservations, double minGridClearance)
        {
            _table = table;
            _reservations = reservations;
            _minGridClearance = minGridClearance;
        }

        public string Name
        {
            get { return "clusters"; }
        }

        public string Refuse(SiteCandidate candidate)
        {
            // Over the lists by index: nothing is allocated for a candidate that passes.
            IList<EndedCluster> ended = _table.Ended;
            for (int i = 0; i < ended.Count; i++)
            {
                EndedCluster entry = ended[i];
                double distance;
                if (Overlaps(candidate, entry.Centre, entry.Radius, out distance))
                    return "an ended cluster has its centre " + Metres(distance) + " away, nearer than the two radii, " + Metres(candidate.Radius + entry.Radius);
            }

            IList<Reservation> reserved = _reservations.All;
            for (int i = 0; i < reserved.Count; i++)
            {
                Reservation entry = reserved[i];
                double distance;
                if (entry.Job != candidate.Job && Overlaps(candidate, entry.Centre, entry.Radius, out distance))
                    return "another placement's site (job " + entry.Job.ToString(CultureInfo.InvariantCulture) + ") has its centre " + Metres(distance)
                        + " away, nearer than the two radii, " + Metres(candidate.Radius + entry.Radius);
            }

            IList<ClusterRecord> live = _table.Live;
            for (int i = 0; i < live.Count; i++)
            {
                ClusterRecord record = live[i];
                double distance;
                if (Overlaps(candidate, record.Centre, record.Radius + _minGridClearance, out distance))
                    return "the live cluster " + record.Id.ToString(CultureInfo.InvariantCulture) + " has its centre " + Metres(distance)
                        + " away, nearer than the two radii and the clearance, " + Metres(candidate.Radius + record.Radius + _minGridClearance);
            }

            return null;
        }

        // Whether an entry's circle, widened to the radius given, comes nearer to the
        // candidate's centre than the two radii. One that is no finite number never does.
        private static bool Overlaps(SiteCandidate candidate, Vector3D centre, double radius, out double distance)
        {
            distance = 0;
            if (!centre.IsValid() || double.IsNaN(radius) || double.IsInfinity(radius))
                return false;

            distance = Vector3D.Distance(centre, candidate.Centre);
            return distance < candidate.Radius + radius;
        }

        private static string Metres(double value)
        {
            return value.ToString("0", CultureInfo.InvariantCulture) + " m";
        }
    }
}
