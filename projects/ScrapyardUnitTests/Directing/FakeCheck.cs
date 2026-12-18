using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Directing;

namespace Scrapyard.UnitTests.Directing
{
    /// <summary>A site check whose answer the test gives; it notes every candidate it is asked about.</summary>
    internal sealed class FakeCheck : ISiteCheck
    {
        private readonly Func<SiteCandidate, string> _refuse;

        public FakeCheck(string name, Func<SiteCandidate, string> refuse = null)
        {
            Name = name;
            _refuse = refuse ?? (c => null);
        }

        public string Name { get; private set; }

        /// <summary>Copies of what it was asked, in order.</summary>
        public readonly List<SiteCandidate> Asked = new List<SiteCandidate>();

        public string Refuse(SiteCandidate candidate)
        {
            Asked.Add(new SiteCandidate
            {
                Job = candidate.Job,
                Player = candidate.Player,
                Planet = candidate.Planet,
                Theme = candidate.Theme,
                Centre = candidate.Centre,
                Radius = candidate.Radius,
                Plan = candidate.Plan,
            });
            return _refuse(candidate);
        }

        public IEnumerable<SiteCandidate> AtCandidates
        {
            get { return Asked.Where(c => c.Plan == null); }
        }
    }
}
