using System;
using System.Collections.Generic;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Spawning;

namespace Scrapyard.UnitTests.Spawning
{
    /// <summary>
    /// Pieces that come into the world a set number of steps after they were started, or
    /// fail then, or never answer. The test counts the steps in <see cref="Step"/>.
    /// </summary>
    public sealed class FakePieceFactory : IPieceFactory
    {
        private sealed class Handle : IPieceHandle
        {
            public FakePieceFactory Factory;
            public string Id;
            public int Answers;
            public string Fails;
            public bool Failing;
            public bool Discarded;
            public bool DiscardThrows;
            public bool KeepHeldThrows;
            private bool _keepHeld;

            public bool KeepHeld
            {
                get { return _keepHeld; }
                set
                {
                    _keepHeld = value;
                    Factory.Note(Id, Factory.Step + (value ? "+" : "-"));
                    if (KeepHeldThrows)
                        throw new InvalidOperationException("KeepHeld of " + Id + " throws");
                }
            }

            public PieceProgress Progress
            {
                get
                {
                    if (Discarded || Factory.Step < Answers)
                        return PieceProgress.Working;
                    return Failing ? PieceProgress.Failed : PieceProgress.InWorld;
                }
            }

            public string Failure
            {
                get { return Progress == PieceProgress.Failed ? Fails : null; }
            }

            public void Discard()
            {
                Discarded = true;
                Factory.Discarded.Add(Id + "@" + Factory.Step);
                if (DiscardThrows)
                    throw new InvalidOperationException("discarding " + Id + " throws");
            }
        }

        private readonly Dictionary<string, int> _after = new Dictionary<string, int>();
        private readonly Dictionary<string, string> _fails = new Dictionary<string, string>();
        private readonly HashSet<string> _discardThrows = new HashSet<string>();
        private readonly HashSet<string> _keepHeldThrows = new HashSet<string>();
        private readonly Dictionary<string, List<string>> _held = new Dictionary<string, List<string>>();

        /// <summary>The step the job is in, counted by the test from 1.</summary>
        public int Step;

        /// <summary>"Id@step" of each Start, in the order they came.</summary>
        public readonly List<string> Started = new List<string>();

        /// <summary>"Id@step" of each Discard.</summary>
        public readonly List<string> Discarded = new List<string>();

        public readonly List<long> Owners = new List<long>();

        /// <summary>The tag of each Start, in the order they came.</summary>
        public readonly List<PieceTag> Tags = new List<PieceTag>();

        /// <summary>The piece of this structure answers this many steps after its start instead of in the next.</summary>
        public void After(string id, int steps)
        {
            _after[id] = steps;
        }

        public void Fails(string id, string why)
        {
            _fails[id] = why;
        }

        /// <summary>It fails and its handle gives no reason, which a handle should not do.</summary>
        public void FailsWithoutWords(string id)
        {
            _fails[id] = null;
        }

        /// <summary>Discarding the piece of this structure throws, after it was noted as discarded.</summary>
        public void DiscardThrows(string id)
        {
            _discardThrows.Add(id);
        }

        /// <summary>Setting KeepHeld on the piece of this structure throws, after it was noted.</summary>
        public void KeepHeldThrows(string id)
        {
            _keepHeldThrows.Add(id);
        }

        /// <summary>
        /// Every value KeepHeld was set to on the pieces of this structure, in the order they
        /// came: "3+" held in step 3, "5-" let go in step 5, apart by spaces. Empty: never set.
        /// </summary>
        public string Held(string id)
        {
            List<string> held;
            return _held.TryGetValue(id, out held) ? string.Join(" ", held) : "";
        }

        private void Note(string id, string value)
        {
            List<string> held;
            if (!_held.TryGetValue(id, out held))
                _held[id] = held = new List<string>();
            held.Add(value);
        }

        public void NeverAnswers(string id)
        {
            _after[id] = int.MaxValue / 2;
        }

        public IPieceHandle Start(PlannedPiece piece, long owner, PieceTag tag)
        {
            string id = piece.Structure.Id;
            int after;
            string fails;
            bool failing = _fails.TryGetValue(id, out fails);
            Started.Add(id + "@" + Step);
            Owners.Add(owner);
            Tags.Add(tag);
            return new Handle { Factory = this, Id = id, Answers = Step + (_after.TryGetValue(id, out after) ? after : 1), Fails = fails, Failing = failing, DiscardThrows = _discardThrows.Contains(id), KeepHeldThrows = _keepHeldThrows.Contains(id) };
        }
    }
}
