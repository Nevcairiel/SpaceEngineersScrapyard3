using System;
using System.Collections.Generic;
using Scrapyard.Engine;
using Xunit;

namespace Scrapyard.UnitTests
{
    public class GuardTests
    {
        private readonly List<string> _log = new List<string>();
        private readonly Guard _guard;

        public GuardTests()
        {
            _guard = new Guard("the test's update") { Write = _log.Add };
        }

        [Fact]
        public void AnErrorIsWrittenWhole()
        {
            var e = new InvalidOperationException("no luck");
            _guard.Caught(e, 7);

            Assert.Equal("Scrapyard: error: the test's update failed: " + e, Assert.Single(_log));
        }

        [Fact]
        public void AnErrorOfEveryUpdateIsWrittenOnceAndAgainAfterAMinuteWithItsCount()
        {
            // The first comes in update 100, so it is due again in update 3700.
            for (long update = 100; update < 3700; update++)
                _guard.Caught(new InvalidOperationException("no luck"), update);
            Assert.Single(_log);

            _guard.Caught(new InvalidOperationException("no luck"), 3700);
            Assert.Equal(2, _log.Count);
            Assert.StartsWith("Scrapyard: error: the test's update failed 3600 times since: System.InvalidOperationException: no luck", _log[1]);

            // Counted anew from there.
            for (long update = 3701; update < 7300; update++)
                _guard.Caught(new InvalidOperationException("no luck"), update);
            Assert.Equal(2, _log.Count);
            _guard.Caught(new InvalidOperationException("no luck"), 7300);
            Assert.Contains("failed 3600 times since", _log[2]);
        }

        [Fact]
        public void AnotherErrorIsWrittenAtOnceWithHowManyCameMeanwhile()
        {
            _guard.Caught(new InvalidOperationException("no luck"), 1);
            _guard.Caught(new InvalidOperationException("no luck"), 2);
            _guard.Caught(new InvalidOperationException("another"), 3);
            _guard.Caught(new ArgumentException("another"), 4);

            Assert.Equal(3, _log.Count);
            Assert.StartsWith("Scrapyard: error: the test's update failed 2 times since: System.InvalidOperationException: another", _log[1]);
            Assert.StartsWith("Scrapyard: error: the test's update failed: System.ArgumentException: another", _log[2]);
        }
    }
}
