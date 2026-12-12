using System.Collections.Generic;

namespace Scrapyard.Engine.Directing
{
    /// <summary>
    /// The director's values. The defaults are first values, to be tuned in the game; tests
    /// set their own, and the settings file is to fill the same object.
    /// </summary>
    public sealed class DirectorSettings
    {
        /// <summary>Ticks from one run of the director to the next.</summary>
        public int RunIntervalTicks = 60;

        /// <summary>Players evaluated in one run at most.</summary>
        public int PlayersPerRun = 4;

        /// <summary>Ticks from one evaluation of a player to their next: 15 s.</summary>
        public int EvaluationIntervalTicks = 900;

        /// <summary>
        /// Metres along the surface a player travels from their travel point before an attempt
        /// is made for them. MES's default.
        /// </summary>
        public double TravelDistanceTrigger = 6000;

        /// <summary>The chance, from 0 to 1, that a player who has travelled far enough gets an attempt.</summary>
        public double SpawnChancePerTrigger = 0.6;

        /// <summary>Ticks a player waits after an attempt that failed before the next: a minute.</summary>
        public int RetryDelayTicks = 3600;

        /// <summary>Metres around a player within which clusters are counted for the area's limit.</summary>
        public double AreaRadius = 15000;

        /// <summary>Clusters within <see cref="AreaRadius"/> of a player at which no new one is placed for them.</summary>
        public int MaxClustersPerArea = 10;

        /// <summary>Placements in flight at once, over all players.</summary>
        public int MaxSpawnsInFlight = 1;

        /// <summary>Metres along the surface from the player to the nearest point of a cluster's circle.</summary>
        public double MinSpawnDistance = 2500;

        /// <summary>Metres along the surface from the player to a cluster's centre at most.</summary>
        public double MaxSpawnDistance = 10000;

        /// <summary>Metres from any player to a cluster's circle at least.</summary>
        public double MinPlayerDistance = 2500;

        /// <summary>Metres from any grid's box to a cluster's circle at least.</summary>
        public double MinGridClearance = 300;

        /// <summary>Candidate sites one placement job tries before it fails.</summary>
        public int MaxCandidatesPerJob = 24;

        /// <summary>Candidate sites a placement job may see refused by the checks in one tick, without planning them.</summary>
        public int CandidatesPerTick = 4;

        /// <summary>
        /// Metres a player moves level between two evaluations for the way they went to become
        /// their direction of travel.
        /// </summary>
        public double TravelSeen = 50;

        /// <summary>What is wrong with the values, one line each. Empty: nothing.</summary>
        public List<string> Warnings()
        {
            var warnings = new List<string>();
            if (AreaRadius < MaxSpawnDistance)
                warnings.Add("the director's AreaRadius is below its MaxSpawnDistance. A cluster placed at the far side of the ring is then not counted in the area of the player it was placed for; make AreaRadius at least MaxSpawnDistance");
            return warnings;
        }
    }
}
