using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Tracking;
using VRageMath;

namespace Scrapyard.Engine.Signals
{
    /// <summary>A connected human, including while waiting for a character.</summary>
    public struct SignalPlayer
    {
        public readonly ulong SteamId;
        public readonly Vector3D? Position;

        public SignalPlayer(ulong steamId, Vector3D? position)
        {
            SteamId = steamId;
            Position = position.HasValue && position.Value.IsValid() ? position : null;
        }
    }

    /// <summary>A cluster's marker as of one selection, independent of the record and theme.</summary>
    public struct SignalMarker
    {
        public long Id;
        public Vector3D Centre;
        public string Label;
        public int Colour;
    }

    /// <summary>Shared discovery for one server session. Only selection depends on the signal switches.</summary>
    public sealed class SignalScan
    {
        private const int IntervalTicks = 120;
        private int _untilScan = 1;
        private readonly ClusterTable _table;
        private readonly SignalSettings _settings;
        private readonly Action<List<SignalPlayer>> _players;
        private readonly List<SignalPlayer> _roster = new List<SignalPlayer>();
        private readonly SignalServer _delivery;
        private long _tick;

        public SignalScan(ClusterTable table, SignalSettings settings, Action<List<SignalPlayer>> players,
            SignalServer delivery = null)
        {
            _table = table;
            _settings = settings;
            _players = players;
            _delivery = delivery;
        }

        /// <summary>One simulation tick. Returns true when the scan queried the players and completed.</summary>
        public bool Update()
        {
            _tick++;
            if (--_untilScan > 0)
                return false;
            _untilScan = IntervalTicks;

            var live = _table.Live;
            bool deliver = _delivery != null && _delivery.Enabled && _delivery.Registrations > 0;
            if (live.Count == 0 && !deliver)
                return false;

            try
            {
                // Finish reading the game before recording any visits. A failed read counts none.
                _players(_roster);
                if (_roster.Count != 0)
                {
                    for (int i = 0; i < live.Count; i++)
                        Discover(live[i], _roster, _settings.DiscoveryRange);
                }
                if (deliver)
                    _delivery.Sample(this, _roster, _tick);
                return true;
            }
            finally
            {
                _roster.Clear();
            }
        }

        /// <summary>A visit counts from the arrival of the anchor, even during placement.</summary>
        public static void Discover(ClusterRecord record, List<SignalPlayer> roster, double range)
        {
            if (record.Discovered || !ValidGeometry(record) || !ValidDistance(range))
                return;

            double reach = record.Radius + range;
            double limit = reach * reach;
            if (!ValidDistance(limit))
                return;

            for (int i = 0; i < roster.Count; i++)
            {
                Vector3D? position = roster[i].Position;
                if (position.HasValue && Vector3D.DistanceSquared(record.Centre, position.Value) <= limit)
                {
                    record.Discovered = true;
                    return;
                }
            }
        }

        /// <summary>Replaces the result with eligible markers in live order. Call after discovery for all players.</summary>
        public void Select(ContentRegistry content, List<SignalMarker> into)
        {
            into.Clear();
            if (!_settings.Enabled)
                return;

            var live = _table.Live;
            for (int i = 0; i < live.Count; i++)
            {
                ClusterRecord record = live[i];
                if (record.Discovered || record.Placing || !ValidGeometry(record) || string.IsNullOrEmpty(record.Theme))
                    continue;

                ThemeDef theme;
                if (!content.Themes.TryGetValue(record.Theme, out theme) || !_settings.Allows(theme))
                    continue;

                into.Add(new SignalMarker
                {
                    Id = record.Id,
                    Centre = record.Centre,
                    Label = theme.Signal.Label,
                    Colour = theme.Signal.Colour
                });
            }
        }

        private static bool ValidGeometry(ClusterRecord record)
        {
            return record.Centre.IsValid() && ValidDistance(record.Radius);
        }

        private static bool ValidDistance(double value)
        {
            return value >= 0 && !double.IsInfinity(value);
        }
    }
}
