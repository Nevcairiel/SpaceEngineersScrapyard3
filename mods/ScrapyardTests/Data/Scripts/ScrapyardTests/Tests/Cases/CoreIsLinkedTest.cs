using Scrapyard.Engine;

namespace Scrapyard.Tests.Cases
{
    /// <summary>
    /// Proves the game compiled the core's scripts into the testing mod: this file only
    /// compiles there if engine code is part of the same assembly. (Mods may not ask a type
    /// for its assembly, so that can't be checked directly.)
    /// </summary>
    public sealed class CoreIsLinkedTest : IGameTest
    {
        public string Name
        {
            get { return "core-is-linked"; }
        }

        public int TimeoutTicks
        {
            get { return 1; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            IntRange range;
            string error;
            if (!IntRange.TryParse("4-6", out range, out error) || range.Min != 4 || range.Max != 6)
            {
                context.Message = "IntRange.TryParse(\"4-6\") gave " + range.Min + "-" + range.Max + ", error: " + error;
                return GameTestStatus.Failed;
            }

            return GameTestStatus.Passed;
        }
    }
}
