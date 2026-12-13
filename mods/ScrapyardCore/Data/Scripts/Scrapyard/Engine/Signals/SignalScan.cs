using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Tracking;
using VRageMath;

namespace Scrapyard.Engine.Signals
{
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
        private readonly Action<List<Vector3D>> _players;
        private readonly List<Vector3D> _positions = new List<Vector3D>();

        public SignalScan(ClusterTable table, SignalSettings settings, Action<List<Vector3D>> players)
        {
            _table = table;
            _settings = settings;
            _players = players;
        }

        /// <summary>One simulation tick. Returns true when the scan queried the players and completed.</summary>
        public bool Update()
        {
            if (--_untilScan > 0)
                return false;
            _untilScan = IntervalTicks;

            var live = _table.Live;
            if (live.Count == 0)
                return false;

            try
            {
                // Finish reading the game before recording any visits. A failed read counts none.
                _players(_positions);
                if (_positions.Count != 0)
                {
                    for (int i = 0; i < live.Count; i++)
                        Discover(live[i], _positions, _settings.DiscoveryRange);
                }
                return true;
            }
            finally
            {
                _positions.Clear();
            }
        }

        /// <summary>A visit counts from the arrival of the anchor, even during placement.</summary>
        public static void Discover(ClusterRecord record, List<Vector3D> positions, double range)
        {
            if (record.Discovered || !ValidGeometry(record) || !ValidDistance(range))
                return;

            double reach = record.Radius + range;
            double limit = reach * reach;
            if (!ValidDistance(limit))
                return;

            for (int i = 0; i < positions.Count; i++)
            {
                if (positions[i].IsValid() && Vector3D.DistanceSquared(record.Centre, positions[i]) <= limit)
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
