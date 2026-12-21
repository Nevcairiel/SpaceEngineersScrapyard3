using System;

namespace Scrapyard.Engine.Authoring
{
    // Both command refusal and queued report delivery can observe a demotion first.
    public sealed class AuthoringRevocation
    {
        private readonly Func<ulong, bool> _admin;
        private readonly Action<ulong> _loot, _ground, _measure;
        private readonly Action<Exception> _fault;

        public AuthoringRevocation(Func<ulong, bool> admin, Action<ulong> loot, Action<ulong> ground,
            Action<ulong> measure, Action<Exception> fault)
        {
            _admin = admin;
            _loot = loot;
            _ground = ground;
            _measure = measure;
            _fault = fault;
        }

        public bool ReportAdmin(ulong id)
        {
            if (_admin(id)) return true;
            Revoke(id);
            return false;
        }

        public void Revoke(ulong id)
        {
            // Even a failure in the fault sink must not strand the other selections.
            try { Attempt(_loot, id); }
            finally
            {
                try { Attempt(_ground, id); }
                finally { Attempt(_measure, id); }
            }
        }

        private void Attempt(Action<ulong> revoke, ulong id)
        {
            try { revoke?.Invoke(id); }
            catch (Exception ex) { _fault(ex); }
        }
    }
}
