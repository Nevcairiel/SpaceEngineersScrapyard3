using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Tracking;
using Scrapyard.Game;
using Scrapyard.Game.Directing;
using Scrapyard.Game.Spawning;
using VRageMath;

namespace Scrapyard.Tests.Content
{
    /// <summary>
    /// Starts placement jobs as the director does, for a theme that is given and a player who
    /// stands still at one of the places. They hand over the plan and spawn nothing.
    /// </summary>
    public sealed class ThemeJobs
    {
        /// <summary>What the failure of a job that has handed over its plan starts with.</summary>
        private const string HandedOver = "the spawn was not started";
        private const string NoSite = "no site in ";

        private const long Player = 1;

        // Over the ground, so that the player isn't in it.
        private const double Eyes = 2;

        /// <summary>The one player, and no planet: a job is given its planet.</summary>
        private sealed class OnePlayer : IDirectorWorld
        {
            public Vector3D Position;

            public void Players(List<PlayerState> into)
            {
                into.Add(new PlayerState { Id = Player, Name = "check", Alive = true, Position = Position });
            }

            public PlanetGround Planet(long id)
            {
                return null;
            }
        }

        private readonly CheckWorld _world;
        private readonly DirectorSettings _settings = new DirectorSettings();
        private readonly Dictionary<ThemeDef, ContentRegistry> _registries = new Dictionary<ThemeDef, ContentRegistry>();
        private long _jobs;

        public ThemeJobs(CheckWorld world)
        {
            _world = world;
        }

        /// <summary>The errors that the jobs wrote. Empty: none.</summary>
        public List<string> Errors { get; } = new List<string>();

        /// <param name="reservations">The sites others have taken. The job's own is in there until it ends.</param>
        /// <param name="planned">Gets the plan of the job when it finds a site. The job ends right after it.</param>
        public PlacementJob Start(ThemeDef theme, int seed, int place, Reservations reservations, Action<ClusterPlan> planned)
        {
            Vector3D ground = _world.Terrain.SurfaceAt(_world.Site(CheckPlaces.At(place, CheckPlaces.Count)));
            Vector3D up = Vector3D.Normalize(ground - _world.Ground.Centre);
            var player = new OnePlayer { Position = ground + up * Eyes };
            var parts = new PlacementParts
            {
                Content = Alone(theme),
                Settings = _settings,
                // Those of the director, in its order.
                Checks = new List<ISiteCheck>
                {
                    new PlayersCheck(player, _settings.MinPlayerDistance),
                    new ClustersCheck(new ClusterTable(), reservations, _settings.MinGridClearance),
                    new GridsCheck(_settings.MinGridClearance),
                    new SafeZonesCheck(),
                },
                Reservations = reservations,
                Factions = new GameFactions(),
                Spawn = (plan, owner, done) =>
                {
                    planned(plan);
                    return null;
                },
                Log = line =>
                {
                    if (line.StartsWith("Scrapyard: error:", StringComparison.Ordinal))
                        Errors.Add(line);
                },
            };
            return new PlacementJob(++_jobs, Player, seed, player.Position, Vector3D.Zero, _world.Ground, parts);
        }

        /// <summary>Whether a job that has ended looked at all its candidates and found no site.</summary>
        public static bool FoundNone(PlacementJob job)
        {
            return job.Failure != null && job.Failure.StartsWith(NoSite, StringComparison.Ordinal);
        }

        /// <summary>Whether a job that has ended handed over its plan.</summary>
        public static bool Found(PlacementJob job)
        {
            return job.Failure != null && job.Failure.StartsWith(HandedOver, StringComparison.Ordinal);
        }

        // The session's content with this theme only, so that the job can pick no other.
        private ContentRegistry Alone(ThemeDef theme)
        {
            ContentRegistry alone;
            if (_registries.TryGetValue(theme, out alone))
                return alone;

            ContentRegistry all = ScrapyardSession.Content;
            alone = new ContentRegistry(all.Log);
            foreach (KeyValuePair<string, StructureDef> pair in all.Structures)
                alone.Structures.Add(pair.Key, pair.Value);
            foreach (KeyValuePair<string, PoolDef> pair in all.Pools)
                alone.Pools.Add(pair.Key, pair.Value);
            alone.Themes.Add(theme.Key, theme);
            _registries.Add(theme, alone);
            return alone;
        }
    }
}
