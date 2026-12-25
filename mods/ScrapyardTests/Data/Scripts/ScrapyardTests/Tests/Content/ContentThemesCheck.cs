using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Sandbox.ModAPI;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Game;

namespace Scrapyard.Tests.Content
{
    /// <summary>
    /// Looks for a site for every theme of the mod under check, as the director does for a
    /// player, and writes to Themes.txt in the mod's storage how often there was one, how
    /// many pieces each slot rolls and how many of them found room. Nothing is spawned. The
    /// script judges what is over a limit.
    /// </summary>
    public sealed class ContentThemesCheck : IGameTest
    {
        private const string ThemesFile = "Themes.txt";

        // Rolling costs next to nothing. With 20,000 a line of up to six pieces was off by 0.02.
        private const int Rolls = 100000;
        private const int RollsAtOnce = 100;

        // At one job a place a slot of 7 % would be rolled 14 times.
        private const int JobsAtAPlace = 5;

        // The work of one update, in milliseconds, and the samples before the clock is read again.
        private const double MostWork = 40;
        private const int SamplesAtOnce = 2000;

        private readonly ContentRequest _request;
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly StringBuilder _text = new StringBuilder();
        private IEnumerator<string> _run;

        public ContentThemesCheck(ContentRequest request)
        {
            _request = request;
        }

        public string Name
        {
            get { return "content-themes"; }
        }

        // The script has a time limit of its own.
        public int TimeoutTicks
        {
            get { return int.MaxValue; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            _clock.Restart();
            try
            {
                if (_run == null)
                    _run = Run().GetEnumerator();
                if (_run.MoveNext() && _run.Current == null)
                    return GameTestStatus.Running;
                context.Message = _run.Current;
            }
            catch (Exception e)
            {
                context.Message = e.ToString();
            }

            using (TextWriter writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(ThemesFile, typeof(ContentThemesCheck)))
                writer.Write(_text.ToString());
            return context.Message == null ? GameTestStatus.Passed : GameTestStatus.Failed;
        }

        private bool TimeIsUp
        {
            get { return _clock.Elapsed.TotalMilliseconds > MostWork; }
        }

        // Gives null to be called again in the next tick, or why the case fails.
        private IEnumerable<string> Run()
        {
            string problem;
            CheckWorld world = CheckWorld.Open(_request, out problem);
            if (world == null)
            {
                yield return problem;
                yield break;
            }

            var jobs = new ThemeJobs(world);
            foreach (ThemeDef theme in world.Themes)
            {
                // The content load warns of it.
                if (!(theme.Weight > 0))
                {
                    _text.Append(CheckLines.NoTheme(_request.Mod, theme, "its weight is 0")).Append('\n');
                    continue;
                }

                var tally = new ThemeTally(theme);
                for (int seed = 0; seed < Rolls; seed++)
                {
                    RolledCluster rolled = ClusterRoll.Roll(ScrapyardSession.Content, theme, world.Terrain.Info, seed);
                    if (rolled == null)
                        break;
                    tally.Rolled(rolled);
                    if (seed % RollsAtOnce == 0 && TimeIsUp)
                        yield return null;
                }

                if (tally.Rolls == 0)
                {
                    _text.Append(CheckLines.NoTheme(_request.Mod, theme, "not on this planet")).Append('\n');
                    continue;
                }

                for (int i = 0; i < CheckPlaces.Count * JobsAtAPlace; i++)
                {
                    // Seeds of its own, so that its figures don't change with the other themes.
                    int seed = (int)(CheckJobs.Hash(theme.Key + "|" + i) & int.MaxValue);
                    PlacementJob job = jobs.Start(theme, seed, i % CheckPlaces.Count, new Reservations(), tally.Planned);
                    while (job.State == PlacementState.Running)
                    {
                        job.Step(SamplesAtOnce);
                        if (TimeIsUp)
                            yield return null;
                    }

                    if (ThemeJobs.Found(job))
                    {
                        tally.Candidates += job.Candidates;
                    }
                    else if (ThemeJobs.FoundNone(job))
                    {
                        tally.NoSite();
                    }
                    else
                    {
                        yield return "theme " + theme.Key + ", job " + i + ": " + job.Failure;
                        yield break;
                    }
                }

                foreach (string line in CheckLines.Theme(_request.Mod, tally))
                    _text.Append(line).Append('\n');
            }

            if (jobs.Errors.Count > 0)
                yield return "a job wrote: " + jobs.Errors[0];
        }
    }
}
