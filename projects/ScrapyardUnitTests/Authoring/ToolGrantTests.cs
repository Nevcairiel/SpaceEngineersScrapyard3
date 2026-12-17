using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Commands;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class ToolGrantTests
    {
        private class Bag : IToolInventory
        {
            public bool Live { get; set; } = true;
            public bool Available { get; set; } = true;
            public bool HasRoom { get; set; } = true;
            public int Items, Attempts, Insert = 1;
            public bool Empty => Items == 0;
            public bool HasOne => Items == 1;
            public void AddOne() { Attempts++; Items += Insert; }
        }

        [Fact]
        public void ResolvesOnlyTheCallerAndRechecksAccessBeforeInsertion()
        {
            var a = new Bag();
            var b = new Bag();
            int checks = 0;
            Assert.Equal(CommandChat.AdminsOnly, ToolGrant.Try(7, id => ++checks == 1, id => a));
            Assert.Equal(CommandChat.AdminsOnly, ToolGrant.Try(0, id => true, id => a));
            Assert.Equal(CommandChat.AdminsOnly, ToolGrant.Try(9, id => false, id => throw new System.Exception()));
            Assert.Null(ToolGrant.Try(8, id => id == 8, id => id == 8 ? b : a));
            Assert.Contains("already", ToolGrant.Try(8, id => true, id => b));
            Assert.Equal(0, a.Attempts);
            Assert.Equal(1, b.Attempts);
            Assert.Equal(1, b.Items);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void NonAdminGrantDoesNotInspectInventoryEvenWithATransferredTool(int owned)
        {
            var bag = new Bag { Items = owned };
            int reads = 0;
            string result = ToolGrant.Try(9, id => id == 7, id => { reads++; return bag; });
            Assert.Equal(CommandChat.AdminsOnly, result);
            Assert.Equal(0, reads);
            Assert.Equal(0, bag.Attempts);
            Assert.Equal(owned, bag.Items);
        }

        [Fact]
        public void DemotionKeepsTheToolButRevokesGrantUntilPromotion()
        {
            var bag = new Bag();
            bool admin = true;
            string Request() => ToolGrant.Try(7, id => admin, id => bag);

            Assert.Null(Request());
            admin = false;
            Assert.Equal(CommandChat.AdminsOnly, Request());
            Assert.Equal(1, bag.Items);
            bag.Items = 0; // The former admin gives away the tool.
            Assert.Equal(CommandChat.AdminsOnly, Request());
            Assert.Equal(0, bag.Items);
            Assert.Equal(1, bag.Attempts);
            admin = true;
            Assert.Null(Request());
            Assert.Equal(1, bag.Items);
            Assert.Equal(2, bag.Attempts);
        }

        [Fact]
        public void CharacterLostDuringAccessRecheckNeverReceivesAnItem()
        {
            var bag = new Bag();
            int checks = 0;
            string error = ToolGrant.Try(7, id =>
            {
                if (++checks == 2) bag.Live = false;
                return true;
            }, id => bag);
            Assert.Contains("character changed", error);
            Assert.Equal(0, bag.Attempts);
        }

        [Fact]
        public void MissingDeadOrFullNeverInserts()
        {
            var bag = new Bag { Live = false };
            Assert.Contains("live", ToolGrant.Try(7, id => true, id => null));
            Assert.Contains("live", ToolGrant.Try(7, id => true, id => bag));
            bag.Live = true;
            bag.Available = false;
            Assert.Contains("inventory", ToolGrant.Try(7, id => true, id => bag));
            bag.Available = true;
            bag.HasRoom = false;
            Assert.Contains("room", ToolGrant.Try(7, id => true, id => bag));
            Assert.Equal(0, bag.Attempts);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        public void UncertainInsertNeverRetries(int inserted)
        {
            var bag = new Bag { Insert = inserted };
            Assert.Equal(ToolGrant.Uncertain, ToolGrant.Try(7, id => true, id => bag));
            Assert.Equal(1, bag.Attempts);
        }
    }
}
