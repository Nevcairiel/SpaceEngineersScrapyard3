using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Planning;
using Xunit;

namespace Scrapyard.UnitTests.Loot
{
    public partial class LootQueueTests
    {
        // --- an exception the engine does not expect ----------------------------------------

        [Fact]
        public void AnExceptionWhileBeginningAPieceSkipsItAndTheClusterLeavesInTheNextUpdate()
        {
            // Malformed on purpose: a rule with neither Count nor Fraction makes the roll throw.
            var broken = new LootRule { Container = "Loot" };
            broken.Blocks.Add(new BlockMatch { Type = Cargo });
            Rules("Mod/Loot", broken);
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Add(1, plan);

            Wait();
            Assert.Equal(new[] { "Blocks 10" }, Tick());
            Assert.Single(_lines);
            Assert.StartsWith("Scrapyard: error: loot: the update failed: System.InvalidOperationException", _lines[0]);
            Assert.Equal(1, _queue.Pending);

            Assert.Empty(Tick());
            Assert.Equal(0, _queue.Pending);
            Assert.Empty(Tick());
            Assert.Single(_lines);
        }

        [Fact]
        public void AnExceptionWhileBeginningAPieceKeepsTheLaterPiecesAndTheClustersBehind()
        {
            // Malformed on purpose: a rule with neither Count nor Fraction makes the roll throw.
            var broken = new LootRule { Container = "Loot" };
            broken.Blocks.Add(new BlockMatch { Type = Cargo });
            Rules("Mod/Broken", broken);
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan one = Open(1, Plan(_theme, new StructureDef { Mod = "Mod", Id = "Bad", Loot = "Mod/Broken" }, _shed));
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Grid(1, 11, 1, B(Cargo, 11, 0));
            Add(1, one);
            ClusterPlan two = Open(2, 1);
            Grid(2, 20, 0, B(Cargo, 20, 0));
            Add(2, two);

            Wait();
            Assert.Equal(new[] { "Blocks 10" }, Tick());
            Assert.Single(_lines);
            Assert.StartsWith("Scrapyard: error: loot: the update failed: System.InvalidOperationException", _lines[0]);
            Assert.Equal(new[] { "Blocks 11", "Fill 1100 Loot", "Blocks 20", "Fill 2000 Loot" }, Tick());
            Assert.Equal(new[] { Summary(1, 1, 0, 0), Summary(2, 1, 0, 0) }, _lines.Skip(1));
            Assert.Equal(0, _queue.Pending);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ThrowFromTheWorldOnPurpose()
        {
            throw new InvalidOperationException("thrown from a named method");
        }

        [Fact]
        public void AnErrorLineHasAStackFrameOfTheException()
        {
            Rules("Mod/Loot", Counted("Loot", 1, 1, Cargo));
            ClusterPlan plan = Open(1, 1);
            Grid(1, 10, 0, B(Cargo, 10, 0));
            Once("Fill 1000 Loot", ThrowFromTheWorldOnPurpose);
            Add(1, plan);

            RunOut();
            Assert.StartsWith("Scrapyard: error: loot: cluster 1, structure 0, grid 10, block 1000: filling it from 'Loot': System.InvalidOperationException: thrown from a named method", _lines[0]);
            Assert.Contains("ThrowFromTheWorldOnPurpose", _lines[0]);
        }

        // --- an exception written while the queue unloads ----------------------------------------

        // An exception whose text is watched: how often it was asked for, and what asking does.
        private sealed class WatchedException : Exception
        {
            private readonly Action _onText;

            public WatchedException(Action onText) : base("watched")
            {
                _onText = onText;
            }

            public int Texts { get; private set; }

            public override string ToString()
            {
                Texts++;
                if (_onText != null)
                    _onText();
                return "WatchedException: watched";
            }
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void AnUnloadWhileTheExceptionIsWrittenKeepsTheLineOut(int at)
        {
            TwoFills();
            var e = new WatchedException(() => _queue.Unload());
            Once(TwoFillsCalls[at], () => { throw e; });

            Wait();
            Assert.Equal(TwoFillsCalls.Take(at + 1), Tick());
            Assert.Equal(1, e.Texts);
            Assert.Empty(_lines);
            Assert.Equal(0, _queue.Pending);
            Assert.Empty(Tick());
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void AnExceptionThrownAfterAnUnloadIsNotWritten(int at)
        {
            TwoFills();
            var e = new WatchedException(null);
            Once(TwoFillsCalls[at], () =>
            {
                _queue.Unload();
                throw e;
            });

            Wait();
            Assert.Equal(TwoFillsCalls.Take(at + 1), Tick());
            Assert.Equal(0, e.Texts);
            Assert.Empty(_lines);
            Assert.Equal(0, _queue.Pending);
        }
    }
}
