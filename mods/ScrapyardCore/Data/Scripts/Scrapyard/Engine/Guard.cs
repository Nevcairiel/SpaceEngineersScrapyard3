using System;

namespace Scrapyard.Engine
{
    /// <summary>
    /// What an update's guard has logged: an exception that comes in every update is logged
    /// when it changes, or once in <see cref="RelogUpdates"/>, with how often it came meanwhile.
    /// </summary>
    public sealed class Guard
    {
        // An exception caught in every update is logged again after this many updates.
        private const long RelogUpdates = 3600;

        private readonly string _what;
        private string _last;
        private long _loggedAt;
        private int _caught;

        public Guard(string what)
        {
            _what = what;
        }

        public Action<string> Write;

        public void Caught(Exception e, long update)
        {
            _caught++;
            string text = e.GetType().Name + ": " + e.Message;
            if (text == _last && update - _loggedAt < RelogUpdates)
                return;

            Write("Scrapyard: error: " + _what + " failed" + (_caught > 1 ? " " + _caught + " times since: " : ": ") + e);
            _last = text;
            _loggedAt = update;
            _caught = 0;
        }
    }
}
