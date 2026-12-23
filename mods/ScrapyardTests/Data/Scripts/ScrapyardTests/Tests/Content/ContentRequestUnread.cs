namespace Scrapyard.Tests.Content
{
    /// <summary>Stands in for the content checks when their request can't be read, and fails with the reason.</summary>
    public sealed class ContentRequestUnread : IGameTest
    {
        private readonly string _reason;

        public ContentRequestUnread(string reason)
        {
            _reason = reason;
        }

        public string Name
        {
            get { return "content-request"; }
        }

        public int TimeoutTicks
        {
            get { return 1; }
        }

        public GameTestStatus Update(GameTestContext context)
        {
            context.Message = _reason;
            return GameTestStatus.Failed;
        }
    }
}
