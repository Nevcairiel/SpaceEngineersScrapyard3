using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Tracking;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Directing
{
    /// <summary>
    /// The director's rules, in a file for each subject. This file holds what only these
    /// tests use beyond <see cref="DirectorTestBase"/>.
    /// </summary>
    public partial class DirectorTests : DirectorTestBase
    {
        private const string Camp = "T/Camp";

        /// <summary>
        /// A generator whose doubles the test gives, one each, and whose ints count up from
        /// 1000; it counts what is drawn. The director draws nothing else of it.
        /// </summary>
        internal sealed class ScriptedRandom : Random
        {
            public readonly Queue<double> Doubles = new Queue<double>();
            public int Draws;
            public int NextInt = 1000;

            public override int Next()
            {
                Draws++;
                return NextInt++;
            }

            public override int Next(int maxValue)
            {
                throw new InvalidOperationException("not drawn by the director");
            }

            public override int Next(int minValue, int maxValue)
            {
                throw new InvalidOperationException("not drawn by the director");
            }

            public override double NextDouble()
            {
                Draws++;
                return Doubles.Dequeue();
            }

            public override void NextBytes(byte[] buffer)
            {
                throw new InvalidOperationException("not drawn by the director");
            }
        }

        // --- places and players ------------------------------------------------------------

        /// <summary>A job of the player's is in flight.</summary>
        private bool HasJob(long id)
        {
            return D.Jobs.Any(j => j.Player == id);
        }

        // --- time -------------------------------------------------------------------------

        private void To(long now, int budget = 10000)
        {
            while (_table.Now < now)
                Tick(budget);
        }

        /// <summary>A new player at a place gets their first cluster, and its outcome is applied.</summary>
        private PlayerTravel FirstCluster(long id, Vector3D at)
        {
            Put(Player(id, at));
            TickUntil(() => JobOf(id) != null);
            PlacementJob job = ToSpawning(id);
            EndSpawn(job);
            Tick();
            Assert.Null(JobOf(id));
            Assert.True(Rec(id).FirstUsed);
            return Rec(id);
        }

        private static ClusterPlan PlanAt(Vector3D centre)
        {
            var plan = new ClusterPlan
            {
                Theme = new ThemeDef { Mod = "A", Id = "Farm" },
                Seed = 42,
                Site = centre,
                Centre = centre,
                Radius = 60,
            };
            plan.Pieces.Add(new PlannedPiece { Structure = new StructureDef { Mod = "A", Id = "Barn" } });
            return plan;
        }

        private ClusterRecord OpenRecord(Vector3D centre)
        {
            return _table.Open(_table.TakeId(), PlanAt(centre));
        }

        /// <summary>The ground of planet A under its top, and under <see cref="OnA"/>(0).</summary>
        private static readonly Vector3D Top = CentreA + Up * RadiusA;

        /// <summary>The camp gets a second hut scattered around the first: a spawn with pieces after the anchor.</summary>
        private void TwoHuts()
        {
            _camp.Slots.Add(PlanContent.Slot("Hut", PlanContent.Scatter(20, 30)));
        }

        private int Errors()
        {
            return _log.Count(line => line.StartsWith("Scrapyard: error:", StringComparison.Ordinal));
        }

        // --- a job's first candidate -------------------------------------------------------------

        /// <summary>The first candidate a job draws, from where and with what heading it was given.</summary>
        private Vector3D FirstCandidate(PlacementJob job, Vector3D from, Vector3D heading, Vector3D centre, double radius)
        {
            var random = new Random(Seeds.Mix(~job.Seed));
            ThemeDef theme = ThemePick.From(_content.Registry, PlanContent.EarthLike, random, null);
            double bound = ClusterRoll.Roll(_content.Registry, theme, PlanContent.EarthLike, job.Seed).RadiusBound;
            return CandidateRing.Centre(from, centre, radius, heading, _settings.MinSpawnDistance + bound, _settings.MaxSpawnDistance, random);
        }

        /// <summary>Steps a job that was just made once; returns the first point it asked its terrain for.</summary>
        private static Vector3D FirstAsked(FakeTerrain terrain, Action step)
        {
            int at = terrain.Asked.Count;
            step();
            return terrain.Asked[at];
        }
    }
}
