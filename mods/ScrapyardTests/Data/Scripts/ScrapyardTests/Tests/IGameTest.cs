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
}
