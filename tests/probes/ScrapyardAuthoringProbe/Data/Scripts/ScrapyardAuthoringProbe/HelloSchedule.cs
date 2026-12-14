namespace Scrapyard.AuthoringProbe
{
    // The local player can outlive the server's view of a registration.
    // Reserve the next attempt before sending, as a host may answer inline.
    public sealed class HelloSchedule
    {
        private long _due;

        public bool Begin(long now)
        {
            if (now < _due) return false;
            _due = now + 120;
            return true;
        }

        public void Received(long now)
        {
            _due = now + 1800;
        }
    }
}
