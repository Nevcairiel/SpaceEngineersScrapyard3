using System;
using System.Collections.Generic;
using Xunit.Sdk;

namespace Scrapyard.UnitTests.Loot
{
    /// <summary>
    /// A generator that answers from one ordered script of the calls a test expects: each a
    /// <c>NextDouble()</c> with its answer, or a <c>Next(max)</c> with the expected bound and
    /// its answer. A call of the wrong method, with another bound, or past the end of the
    /// script fails at once; <see cref="AssertUsedUp"/> fails when calls are left.
    /// </summary>
    /// <remarks>
    /// Both methods are overridden: on .NET Framework <c>Next(int)</c> does not go through
    /// <c>NextDouble()</c>. The other methods fail, as nothing under test calls them.
    /// </remarks>
    internal sealed class RandomScript : Random
    {
        private sealed class Call
        {
            // A NextDouble(); else a Next(Max).
            public bool IsDouble;
            public int Max;
            public double Double;
            public int Int;
        }

        private readonly Queue<Call> _calls = new Queue<Call>();
        private int _made;

        /// <summary>Expects a <c>NextDouble()</c> next, answered with <paramref name="answer"/>.</summary>
        public RandomScript Double(double answer)
        {
            _calls.Enqueue(new Call { IsDouble = true, Double = answer });
            return this;
        }

        /// <summary>Expects a <c>Next(max)</c> next, answered with <paramref name="answer"/>.</summary>
        public RandomScript Below(int max, int answer)
        {
            if (max <= 0 || answer < 0 || answer >= max)
                throw new ArgumentException("The answer " + answer + " can't come of Next(" + max + ").");
            _calls.Enqueue(new Call { Max = max, Int = answer });
            return this;
        }

        /// <summary>The calls made so far.</summary>
        public int Made
        {
            get { return _made; }
        }

        public void AssertUsedUp()
        {
            if (_calls.Count > 0)
                throw new XunitException(_calls.Count + " scripted call(s) were not made, after " + _made + " made; the next expected is " + Describe(_calls.Peek()) + ".");
        }

        public override double NextDouble()
        {
            Call call = Take("NextDouble()");
            if (!call.IsDouble)
                throw new XunitException("Call " + _made + ": NextDouble() was made where " + Describe(call) + " was expected.");
            return call.Double;
        }

        public override int Next(int maxValue)
        {
            Call call = Take("Next(" + maxValue + ")");
            if (call.IsDouble || call.Max != maxValue)
                throw new XunitException("Call " + _made + ": Next(" + maxValue + ") was made where " + Describe(call) + " was expected.");
            return call.Int;
        }

        public override int Next()
        {
            throw new XunitException("Next() is not scripted.");
        }

        public override int Next(int minValue, int maxValue)
        {
            throw new XunitException("Next(" + minValue + ", " + maxValue + ") is not scripted.");
        }

        public override void NextBytes(byte[] buffer)
        {
            throw new XunitException("NextBytes is not scripted.");
        }

        protected override double Sample()
        {
            throw new XunitException("Sample is not scripted.");
        }

        private Call Take(string what)
        {
            _made++;
            if (_calls.Count == 0)
                throw new XunitException("Call " + _made + ": " + what + " was made past the end of the script.");
            return _calls.Dequeue();
        }

        private static string Describe(Call call)
        {
            return call.IsDouble ? "NextDouble()" : "Next(" + call.Max + ")";
        }
    }
}
