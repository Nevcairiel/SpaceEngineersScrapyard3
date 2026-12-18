using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Hud;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Prefabs;
using Scrapyard.UnitTests.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public partial class SelectionTests
    {
        private StructureDef Register(string id, string prefab, string mod = "A", PrefabData data = null)
        {
            var def = new StructureDef { Id = id, Mod = mod, Prefab = prefab };
            data = data ?? new PrefabBuilder(prefab).Grid(false).Armor(0, 0, 0).Build();
            def.Piece = PieceMeasurer.Measure(data, def, null, null, new List<PieceProblem>());
            _content.Structures.Add(def.Key, def);
            return def;
        }

        private void Begin(bool local)
        {
            StartDelivery(local);
            MeasureCommand(local, "from");
            Target(2, "Cart");
        }

        private void Target(long id, string name)
        {
            _world.Target = SupportTests.Grid(id, 1);
            _world.Target.Grids[0].Name = name;
        }

        private void MeasureCommand(bool local, string action)
        {
            if (local) Type("measure " + action);
            else Deliver("measure " + action);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void KeyedOriginalPreservesOrientationAndRawContacts(bool local)
        {
            var data = new PrefabBuilder("Cart").Grid().Armor(0,0,0)
                .Remote(1,0,0,b => b.Forward = Base6Directions.Direction.Left)
                .Block("Light", "Helper", 0,-1,0,b => b.Name = "Remove").Build();
            var def = Register("Trailer", "Cart", data: data);
            var rules = new ProcessingRuleSet { Mod = "A", Id = "Trim" };
            rules.RemoveBlocks.Add(new RemoveBlocksRule { Type = "RemoteControl" });
            rules.RemoveBlocks.Add(new RemoveBlocksRule { Name = "Remove" });
            _content.ProcessingRuleSets.Add(rules.Key, rules);
            def.Processing.Add(rules.Key);
            def.Piece = PieceMeasurer.Measure(data, def, BlockRemoval.For(data, rules.RemoveBlocks), null, new List<PieceProblem>());
            Begin(local);
            _world.Target = Vehicle(8, data, MatrixD.CreateTranslation(2, 0, 0));
            _world.Target.Grids[0].Data.Blocks.Reverse();
            MeasureCommand(local, "");
            var raw = _world.GravityPoint;
            Assert.Null(_client.Last.Measured.Key);
            Assert.Null(_client.Last.Measured.Check);
            MeasureCommand(local, "as Trailer");
            var child = _client.Last.Measured;
            Assert.Equal(2, child.Check.Excluded);
            Assert.False(child.Check.Different);
            Assert.Equal(3, _world.Target.Grids[0].Data.Blocks.Count);
            Assert.Equal(raw, _world.GravityPoint);
            Assert.Equal(def.Piece.Grids[0].ToPiece, child.Drawing.ToPiece);
            Assert.Equal(2, _copies.Count);
            Assert.NotEqual(_copies[0], _copies[1]);
            Assert.All(_copies, pin => Assert.Equal("Pinned", XElement.Parse(pin).Name.LocalName));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ParentAdviceIncludesChangeAfterVirtualRemoval(bool local)
        {
            var data = new PrefabBuilder("House").Grid().Armor(0,0,0)
                .Block("Light", "Helper", 1,0,0, b => b.Name = "Remove").Build();
            var def = Register("House", "House", data: data);
            var rules = new ProcessingRuleSet { Mod = "A", Id = "Trim" };
            rules.RemoveBlocks.Add(new RemoveBlocksRule { Name = "Remove" });
            _content.ProcessingRuleSets.Add(rules.Key, rules);
            def.Processing.Add(rules.Key);
            def.Piece = PieceMeasurer.Measure(data, def, BlockRemoval.For(data, rules.RemoveBlocks), null, new List<PieceProblem>());
            StartDelivery(local);
            _world.Target = _world.Parent = Vehicle(1, data, MatrixD.Identity);
            MeasureCommand(local, "from");
            Assert.Contains("1.25", _lines.Last());
            Assert.Contains("from as", _lines.Last());
            Assert.Null(_client.From.Key);
            Assert.False(_client.From.Check.Unknown);
            var raw = _client.From.Drawing.ToPiece;
            MeasureCommand(local, "from as House");
            Assert.Equal(1.25, Vector3D.Distance(raw.Translation, _client.From.Drawing.ToPiece.Translation), 6);
            Assert.False(_client.From.Check.Different);
        }

        [Fact]
        public void ParentAdviceDoesNotApplyUntilExplicit()
        {
            var def = Register("Base", "grid1");
            def.Pivot = new Vector3(1.25, 0, 0);
            Begin(false);
            Assert.True(_client.From.Check.Suggestion);
            Assert.Null(_client.From.Key);
            Assert.Contains("from as", _lines.Last());
            Assert.Contains("1.25", _lines.Last());
            var raw = _client.From.Drawing.ToPiece;
            Deliver("measure fixed");
            Assert.Contains("Check From, then measure again", _lines.Last());
            _world.Target = _world.Parent;
            Deliver("measure from as Base");
            Assert.Equal(1.25, Vector3D.Distance(raw.Translation, _client.From.Drawing.ToPiece.Translation), 6);
        }

        [Theory]
        [InlineData("Fence\"01", "A/Fence\"01")]
        [InlineData("Fence 01", "\"A/Fence 01\"")]
        [InlineData("Fence \"01\"", null)]
        public void ParentAdviceOffersOnlyUsableCommands(string id, string argument)
        {
            Register(id, "grid1").Pivot = Vector3.Right;
            Begin(false);
            if (argument == null)
            {
                Assert.DoesNotContain("/sy measure from as", _lines.Last());
                Assert.Contains("tracked copy", _lines.Last());
                return;
            }
            Assert.Contains("/sy measure from as " + argument, _lines.Last());
            _world.Target = _world.Parent;
            Deliver("measure from as " + argument);
            Assert.Equal("A/" + id, _client.From.Key);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void StaticFlagAloneDoesNotSuggestFrom(bool force, bool saved)
        {
            var def = Register("House", "grid1");
            def.ForceStatic = force;
            def.Piece.HasStatic = saved;
            _world.Target = _world.Parent = SupportTests.Grid(1, 1);
            Begin(false);
            Assert.Null(_client.From.Check);
            Assert.DoesNotContain("from as", _lines.Last());
        }

        [Theory]
        [InlineData(false, "Saved axes differ by 90 deg")]
        [InlineData(true, "From axes differ by 90 deg")]
        public void AxesDifferenceNamesWhatItComparedWith(bool suggestion, string summary)
        {
            // The chord between two unit axes a quarter turn apart.
            var check = new FrameCheck { Suggestion = suggestion, Hint = suggestion ? "A/House" : null, Turn = Math.Sqrt(2) };
            Assert.Equal(summary, check.Summary());
        }

        [Fact]
        public void OversizeQualifiedIdDoesNotSuggestFrom()
        {
            Register(new string('x', 1023), "grid1").Pivot = Vector3.Right;
            Begin(false);
            Assert.Null(_client.From.Check);
            Deliver("measure fixed");
            Assert.Single(_copies);
        }

        private void RegisterBuggy()
        {
            var data = WheelPivotTests.Rover(0);
            data.Grids[0].Blocks[1].TopBlockId = 42;
            data.Grids[1].Blocks[0].EntityId = 42;
            Register("Buggy", "Rover", data: data);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void WheelLiftOnlyMattersForGround(bool local)
        {
            RegisterBuggy();
            _world.Target = _world.Parent = Vehicle(10, WheelPivotTests.Rover(5), MatrixD.Identity);
            StartDelivery(local);
            MeasureCommand(local, "from as Buggy");
            _world.Target = Vehicle(20, WheelPivotTests.Rover(5), MatrixD.CreateTranslation(4, 0, 0));
            MeasureCommand(local, "fixed as Buggy");
            Assert.False(_client.Last.From.Check.Warn);
            Assert.False(_client.Last.Measured.Check.Warn);
            var panel = new PanelLayout(8, 0, (text, scale) => new Vector2(text.Length * 10, 20) * scale);
            MeasurePanel.Populate(panel, _client.From, _client.Last);
            Assert.True(panel.Prepare(new Vector2(1920, 1080), 88, 500, default));
            Assert.Equal(2, panel.Rows.Count(row => row.Visible && row.Label == "As" && row.Fitted.Contains("Buggy")));
            Assert.Equal(1f, _client.PreviewFraction);
            Assert.DoesNotContain("ground lift", _lines.Last());
            MeasureCommand(local, "ground as Buggy");
            Assert.True(_client.Last.From.Check.Lift > .06);
            Assert.True(_client.Last.Measured.Check.Lift > .06);
            Assert.Contains("ground lift", _lines.Last());
            Assert.Equal(2, _copies.Count);
        }

        [Fact]
        public void AutomaticFixedDoesNotRepeatGroundOnlyAdvice()
        {
            RegisterBuggy();
            _world.Target = _world.Parent = Vehicle(10, WheelPivotTests.Rover(5), MatrixD.Identity);
            StartDelivery();
            Deliver("measure from");
            Assert.Contains("ground lift", _lines.Last());
            Target(20, "Cart");
            Deliver("measure");
            Assert.StartsWith("<Pinned>", Assert.Single(_copies));
            Assert.Null(_client.Last.From.Check);
            Assert.DoesNotContain("from as", _lines.Last());
            Deliver("measure ground");
            Assert.Contains("ground lift", _lines.Last());
            Assert.Contains("measure again", _lines.Last());
        }

        [Theory]
        [InlineData(.003, false)]
        [InlineData(.0165, false)]
        [InlineData(.025, true)]
        public void SuspensionTravelWarning(double travel, bool warn)
        {
            RegisterBuggy();
            Begin(false);
            _world.Target = Vehicle(20, WheelPivotTests.Rover(0), MatrixD.Identity);
            _world.Target.Grids[1].World.Translation -= Vector3D.Up * travel;
            Deliver("measure fixed as Buggy");
            var check = _client.Last.Measured.Check;
            Assert.Equal(travel, check.Metres, 6);
            Assert.Equal(warn, check.Warn);
            Assert.Equal(warn, _lines.Last().Contains("Saved pivot differs"));
            Assert.Single(_copies);
        }

        [Fact]
        public void HandheldCompactOverrideKeepsBothNameMarkers()
        {
            var cart = new PrefabBuilder("Cart").Grid().Cockpit(0, 0, 0)
                .Cockpit(1, 0, 0, b => b.Forward = Base6Directions.Direction.Left).Build();
            Register("Box", "Cart");
            Equip(false);
            _world.Target = _world.Parent = Vehicle(5, cart, MatrixD.Identity);
            _world.Parent.Grids[0].Name = "Workshop Cargo Shuttle MK VIII";
            Deliver("measure from as Box");
            _world.Target = Vehicle(6, cart, MatrixD.CreateTranslation(1, 0, 0));
            _world.Target.Grids[0].Name = _world.Parent.Grids[0].Name;
            Deliver("measure fixed as Box");
            var rows = FitMeasurement(1920, 1080).Rows.Where(r => r.Visible).ToList();
            Assert.EndsWith("A/Box (1)", rows.Single(r => r.Label == "From").Fitted);
            Assert.EndsWith("A/Box (2)", rows.Single(r => r.Label == "Measured").Fitted);
        }

        [Fact]
        public void ConflictingCockpitsRetainTheLiveWarning()
        {
            var cart = new PrefabBuilder("Cart").Grid().Cockpit(0,0,0)
                .Cockpit(1,0,0,b => b.Forward = Base6Directions.Direction.Left).Build();
            Register("Box", "Cart", data: cart);
            Begin(false);
            _world.Target = Vehicle(5, cart, MatrixD.Identity);
            Deliver("measure fixed as Box");
            Assert.False(_client.Last.Measured.Check.Different);
            Assert.True(_client.Last.Measured.FrameIssue);
            Assert.Contains("equally good", _lines.Last());
            Assert.Contains("Set Up and Forward on the structure", _lines.Last());
            Assert.StartsWith("<Pinned>", Assert.Single(_copies));
        }

        [Theory]
        [InlineData("House", true)]
        [InlineData("A/House", true)]
        [InlineData("Depot", true)]
        [InlineData("house", false)]
        [InlineData("House ", false)]
        [InlineData("Shared", false)]
        [InlineData("Other", false)]
        public void ParentAdviceRequiresOneExactDefinition(string name, bool suggest)
        {
            Register("House", "Depot").Pivot = Vector3.Right;
            Register("Other", "Shared");
            Register("Also", "Shared");
            Register("Last", "Other");
            _world.Target = _world.Parent;
            _world.Parent.Grids[0].Name = name;
            Begin(false);
            Assert.Equal(suggest, _client.From.Check?.Suggestion == true);
            Assert.Null(_client.From.Key);
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void OversizeChildKeepsFromForRetry(bool local)
        {
            // The bare name fits the request but qualification exceeds the reply field.
            var name = new string('a', 1024);
            Register(name, "Cart");
            Begin(local);
            MeasureCommand(local, "fixed as " + name);
            Assert.Contains("oversized", _lines.Last());
            Assert.NotNull(_client.From);
            Assert.Empty(_copies);
            MeasureCommand(local, "fixed");
            Assert.StartsWith("<Pinned>", Assert.Single(_copies));
        }
    }
}
