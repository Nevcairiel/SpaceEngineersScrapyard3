namespace Scrapyard.Tests
{
    public enum GameTestStatus
    {
        Running,
        Passed,
        Failed
    }

    /// <summary>What a test is given on each call.</summary>
    public sealed class GameTestContext
    {
        /// <summary>Ticks since this test started; 0 on the first call.</summary>
        public int Tick;

        /// <summary>Set by the test when it fails, to say why.</summary>
        public string Message;
    }

    /// <summary>
    /// A test that runs inside the game. It is called once per tick until it reports that it
    /// passed or failed, so it can wait for the game to do something.
    /// </summary>
    public interface IGameTest
    {
        string Name { get; }

        /// <summary>The test fails if it is still running after this many calls.</summary>
        int TimeoutTicks { get; }

        GameTestStatus Update(GameTestContext context);
    }

    /// <summary>
    /// A test that the runner gives one call to clean up when it abandons the test on its
    /// timeout. Every other way out of a test runs inside <see cref="IGameTest.Update"/>;
    /// on a timeout the runner stops calling it, so what the test holds would stay behind.
    /// </summary>
    public interface IAbandonableGameTest
    {
        /// <summary>
        /// Called once, after the runner has failed the test for its timeout and before the
        /// next test starts; <see cref="IGameTest.Update"/> is not called again. It releases
        /// what the test's update releases on a failure. A test that keeps an iterator leaves
        /// it alone here: the game's profiler miscounts an iterator disposed at a yield.
        /// </summary>
        void Abandon();
    }
}
