using System;
using System.Collections.Generic;

namespace GroundProbe
{
    // Server-only evidence. Keep it with the snapshot until the untimed Check.
    internal sealed class Survey
    {
        private readonly long _grid, _planet, _support;
        private readonly int _index, _wheels, _marks, _terrain, _deck;
        private readonly bool _building;

        internal Survey(int index, long pinned, Snapshot s, Survey first)
        {
            _index = index;
            _grid = pinned;
            _planet = s.Planet;
            _building = s.Def.Piece.HasStatic;
            _wheels = s.Wheels;
            _marks = s.Marks.Length;
            Bits.Need(pinned != 0 && Array.IndexOf(s.Members,pinned) >= 0,"Pinned grid missing from group");
            Bits.Need(s.Members.Length <= 64,"Fixture exceeds 64 members");
            Bits.Need(_building == (index < 2),"Wrong static or dynamic fixture");
            Bits.Need(_wheels <= 8 && _marks <= 8,"Fixture exceeds eight wheel markers");
            Bits.Need(_building || _wheels > 0,"Rover has no wheels");
            Bits.Need(_marks == _wheels,"Missing wheel evidence");
            var seen = new HashSet<long>();
            foreach (var m in s.Marks)
            {
                Bits.Need(m.Wheel != 0 && seen.Add(m.Wheel) && Array.IndexOf(s.Members,m.Wheel) >= 0,
                    "Unsupported or duplicate wheel");
                if (m.Kind == 2 && m.Floor == _planet) _terrain++;
                else if (m.Kind == 1 && m.Floor != 0 && Array.IndexOf(s.Members,m.Floor) < 0) _deck++;
                else throw new InvalidOperationException("Wheel gap or unresolved support grid=" + m.Wheel);
                if (!_building)
                {
                    Bits.Need(_support == 0 || _support == m.Floor,"Mixed rover supports");
                    _support = m.Floor;
                }
            }
            if (index == 2) Bits.Need(_terrain == _wheels,"Dirt rover lost terrain support");
            if (index == 3) Bits.Need(_deck == _wheels,"Deck rover lost grid support");
            if (first != null)
            {
                Bits.Need(first._grid == pinned && first._planet == _planet,"Pinned grid or planet changed");
                Bits.Need(first._wheels == _wheels,"Wheel count changed");
                Bits.Need(first._support == _support,"Support identity changed");
            }
        }

        public string Record(Packet p)
        {
            return "survey run=" + p.Run + " side=server row=" + p.Row + " step=" + p.Step + " arm=" + p.Mode +
                " fixture=" + _index + " grid=" + _grid + " planet=" + _planet + " static=" + _building +
                " wheels=" + _wheels + " marks=" + _marks + " terrain=" + _terrain + " deck=" + _deck +
                " support=" + _support;
        }
    }
}
