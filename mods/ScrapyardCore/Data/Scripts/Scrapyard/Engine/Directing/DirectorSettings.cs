using System;
using System.Collections.Generic;
using System.Globalization;

namespace Scrapyard.Engine.Directing
{
    /// <summary>
    /// The director's values. The defaults are first values, to be tuned in the game; the
    /// world settings fill the same object (Director.*), and tests set their own.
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
        /// is made for them. Players in fast vehicles are held back by <see cref="SpawnCooldownTicks"/>.
        /// </summary>
        public double TravelDistanceTrigger = 1500;

        /// <summary>The chance, from 0 to 1, that a player who has travelled far enough gets an attempt.</summary>
        public double SpawnChancePerTrigger = 0.6;

        /// <summary>Ticks a player waits after an attempt that failed before the next: a minute.</summary>
        public int RetryDelayTicks = 3600;

        /// <summary>
        /// Ticks after a cluster of theirs landed in which a player gets no new attempt: two
        /// minutes. Their travel is noted and counted meanwhile. 0 or below: none.
        /// </summary>
        public int SpawnCooldownTicks = 7200;

        /// <summary>
        /// Metres above the ground under them up to which a player gets an attempt. Their travel
        /// is noted and counted higher up too. 0 or below: no limit.
        /// </summary>
        public double MaxPlayerAltitude = 4000;

        /// <summary>Metres around a player within which clusters are counted for the area's limit.</summary>
        public double AreaRadius = 15000;

        /// <summary>Clusters within <see cref="AreaRadius"/> of a player at which no new one is placed for them.</summary>
        public int MaxClustersPerArea = 15;

        /// <summary>Placements in flight at once, over all players.</summary>
        public int MaxSpawnsInFlight = 1;

        /// <summary>Metres along the surface from the player to the nearest point of a cluster's circle.</summary>
        public double MinSpawnDistance = 2500;

        /// <summary>Metres along the surface from the player to a cluster's centre at most.</summary>
        public double MaxSpawnDistance = 9000;

        /// <summary>Metres from any player to a cluster's circle at least.</summary>
        public double MinPlayerDistance = 2500;

        /// <summary>Metres from any grid's box and any live cluster to a cluster's circle at least.</summary>
        public double MinGridClearance = 2000;

        /// <summary>Candidate sites one placement job tries before it fails.</summary>
        public int MaxCandidatesPerJob = 96;

        /// <summary>Candidate sites a placement job may see refused by the checks in one tick, without planning them.</summary>
        public int CandidatesPerTick = 4;

        /// <summary>
        /// Sites with a plan that a placement job compares at most, while pieces of the cluster
        /// find no room. A site where all of them stand is taken at once. Below 1 is 1: the
        /// first site with a plan.
        /// </summary>
        public int PlansPerJob = 4;

        /// <summary>
        /// Metres a player moves level for the way they went to become their direction of
        /// travel. Slow travel adds up over several evaluations, as long as each note comes
        /// within <see cref="HeadingLifeTicks"/> of the one before.
        /// </summary>
        public double TravelSeen = 50;

        /// <summary>
        /// Ticks a direction of travel is kept after it was last set: two minutes. A player who
        /// has not gone <see cref="TravelSeen"/> metres level in that time has none, and the
        /// candidates around them are spread evenly. 0 or below: a direction is kept only in the
        /// evaluation that set it. Above 0 it must be more than the ticks between two evaluations
        /// of a player, <see cref="EvaluationIntervalTicks"/> rounded up to a multiple of
        /// <see cref="RunIntervalTicks"/>: ordinary notes come that far apart, and a note the life
        /// or more after the one before starts the way anew, so with a shorter life ordinary
        /// evaluations set no direction. A player who waits for a slot is looked at sooner, and
        /// can get a direction if the slot comes free before the heading's life is over.
        /// </summary>
        public int HeadingLifeTicks = 7200;

        /// <summary>What is wrong with the values, one line each. Empty: nothing.</summary>
        public List<string> Warnings()
        {
            var warnings = new List<string>();
            if (AreaRadius < MaxSpawnDistance)
                warnings.Add("AreaRadius " + AreaRadius.ToString("R", CultureInfo.InvariantCulture)
                    + " m is below MaxSpawnDistance " + MaxSpawnDistance.ToString("R", CultureInfo.InvariantCulture)
                    + " m. Increase AreaRadius to at least MaxSpawnDistance to count clusters on the far side of the ring.");
            // Evaluations come at run ticks: the gap between two of a player is the interval
            // rounded up to a multiple of the run interval, and one run for an interval of 0.
            long run = Math.Max(RunIntervalTicks, 1);
            long gap = EvaluationIntervalTicks <= 0 ? run : (EvaluationIntervalTicks + run - 1) / run * run;
            if (HeadingLifeTicks > 0 && HeadingLifeTicks <= gap)
                warnings.Add("HeadingLifeTicks " + HeadingLifeTicks + " does not exceed the evaluation gap of " + gap
                    + " ticks (EvaluationIntervalTicks " + EvaluationIntervalTicks + " rounded up to a multiple of RunIntervalTicks "
                    + RunIntervalTicks + "). As a result ordinary evaluations never set a direction of travel "
                    + "(a player who waits for a slot is looked at sooner, and can get a direction if the slot comes free before the heading's life is over). "
                    + "Set HeadingLifeTicks above " + gap + " or use zero for a single evaluation.");
            return warnings;
        }
    }
}
