using System;

namespace Scrapyard.UnitTests.Directing
{
    /// <summary>A generator that counts what is drawn from it.</summary>
    internal sealed class CountingRandom : Random
    {
        public int Draws;

        /// <summary>Called at each draw of a double, before it is drawn. Null: none.</summary>
        public Action OnDouble;

        public CountingRandom(int seed)
            : base(seed)
        {
        }

        public override int Next()
        {
            Draws++;
            return base.Next();
        }

        public override int Next(int maxValue)
        {
            Draws++;
            return base.Next(maxValue);
        }

        public override int Next(int minValue, int maxValue)
        {
            Draws++;
            return base.Next(minValue, maxValue);
        }

        public override double NextDouble()
        {
            if (OnDouble != null)
                OnDouble();
            Draws++;
            return base.NextDouble();
        }

        public override void NextBytes(byte[] buffer)
        {
            Draws++;
            base.NextBytes(buffer);
        }
    }
}
