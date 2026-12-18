using System;
using System.Collections.Generic;
using Scrapyard.Engine.Spawning;

namespace Scrapyard.UnitTests.Directing
{
    internal sealed class FakeFactions : IFactions
    {
        public readonly Dictionary<string, long> Founders = new Dictionary<string, long>();
        public readonly HashSet<long> Players = new HashSet<long>();
        public Exception Throws;

        /// <summary>Called when asked, before the answer. Null: nothing.</summary>
        public Action Asked;

        public long? FounderOf(string tag)
        {
            if (Asked != null)
                Asked();
            if (Throws != null)
                throw Throws;
            long founder;
            return Founders.TryGetValue(tag, out founder) ? founder : (long?)null;
        }

        public bool IsPlayer(long identity)
        {
            return Players.Contains(identity);
        }
    }
}
