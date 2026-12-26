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
    public class LiveFrameTests : SelectionTestBase
    {
        private void Begin(bool local)
        {
            StartDelivery(local);
            MeasureCommand(local, "parent");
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
            // The name alone points at the definition, whose Remote Control turns the frame.
            Assert.True(_client.Last.Measured.Check.Suggestion);
            Assert.Equal("A/Trailer", _client.Last.Measured.Check.Hint);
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
            MeasureCommand(local, "parent");
            Assert.Contains("1.25", _lines.Last());
            Assert.Contains("parent as", _lines.Last());
            Assert.Null(_client.From.Key);
            Assert.False(_client.From.Check.Unknown);
            var raw = _client.From.Drawing.ToPiece;
            MeasureCommand(local, "parent as House");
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
            Assert.Contains("parent as", _lines.Last());
            Assert.Contains("1.25", _lines.Last());
            var raw = _client.From.Drawing.ToPiece;
            Deliver("measure fixed");
            Assert.Contains("Check the parent, then measure again", _lines.Last());
            _world.Target = _world.Parent;
            Deliver("measure parent as Base");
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
                Assert.DoesNotContain("/sy measure parent as", _lines.Last());
                Assert.Contains("tracked copy", _lines.Last());
                return;
            }
            Assert.Contains("/sy measure parent as " + argument, _lines.Last());
            _world.Target = _world.Parent;
            Deliver("measure parent as " + argument);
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
            Assert.DoesNotContain("parent as", _lines.Last());
        }

        [Theory]
        [InlineData(false, false, "Saved axes differ by 90 deg")]
        [InlineData(true, false, "Parent axes differ by 90 deg")]
        [InlineData(true, true, "Child axes differ by 90 deg")]
        public void AxesDifferenceNamesWhatItComparedWith(bool suggestion, bool child, string summary)
        {
            // The chord between two unit axes a quarter turn apart.
            var check = new FrameCheck { Suggestion = suggestion, Hint = suggestion ? "A/House" : null, Turn = Math.Sqrt(2) };
            Assert.Equal(summary, check.Summary(child));
        }

        [Theory]
        [InlineData(false, false, "Saved pivot differs by 1.25 m")]
        [InlineData(true, false, "Parent pivot differs by 1.25 m")]
        [InlineData(true, true, "Child pivot differs by 1.25 m")]
        public void PivotDifferenceNamesWhatItComparedWith(bool suggestion, bool child, string summary)
        {
            var check = new FrameCheck { Suggestion = suggestion, Hint = suggestion ? "A/House" : null, Metres = 1.25 };
            Assert.Equal(summary, check.Summary(child));
        }

        // A build named like a definition with its own pivot and facing, on a parent without one.
        private StructureDef BeginTurned(bool local)
        {
            var data = new PrefabBuilder("Fence").Grid(false).Armor(0, 0, 0).Armor(1, 0, 0).Build();
            var def = Register("Fence 01", "Fence", data: data);
            def.Pivot = new Vector3(1.25, 0, 0);
            def.Up = Vector3.Up;
            def.Forward = Vector3.Right;
            def.Piece = PieceMeasurer.Measure(data, def, null, null, new List<PieceProblem>());
            Begin(local);
            _world.Target = Vehicle(8, data, MatrixD.CreateTranslation(3, 0, 0));
            return def;
        }

        private static string[] Shown(PanelLayout panel) => panel.Rows.Where(r => r.Visible).Select(r => r.Fitted).ToArray();

        [Theory]
        [InlineData(true, "", "as")]
        [InlineData(false, "", "as")]
        [InlineData(true, "fixed", "fixed as")]
        [InlineData(false, "fixed", "fixed as")]
        [InlineData(true, "ground", "ground as")]
        [InlineData(false, "ground", "ground as")]
        public void ChildAdviceNamesACommandThatRemovesTheDifference(bool local, string mode, string command)
        {
            BeginTurned(local);
            MeasureCommand(local, mode);
            var last = _client.Last;
            Assert.Null(last.Measured.Key);
            Assert.Equal(FrameSource.Live, last.Measured.Source);
            Assert.Null(last.From.Check);
            Assert.Contains("Child axes differ by 90 deg", _lines.Last());
            Assert.Contains("Check the child. Try /sy measure " + command + " \"A/Fence 01\"", _lines.Last());
            Assert.DoesNotContain("parent as", _lines.Last());
            Assert.Contains(Shown(FitMeasurement(1920, 1080)), line => line.Contains("Axes 90 deg. Try /sy measure " + command));
            Assert.DoesNotContain("A/Fence", string.Join("|", Shown(FitMeasurement(1920, 1080))));

            var view = new MeasureView(_client, Bind);
            view.Update(1);
            var canvas = new Canvas();
            canvas.Paint(view, width: 1920);
            Assert.Contains(canvas.Labels, line => line.Child && line.Text == "Axes 90 deg. Try /sy measure " + command);
            view.Unload();

            MeasureCommand(local, command + " \"A/Fence 01\"");
            Assert.Equal("A/Fence 01", _client.Last.Measured.Key);
            Assert.Equal(last.Values.Mode, _client.Last.Values.Mode);
            Assert.False(_client.Last.Measured.Check.Different);
            Assert.Equal(2, _copies.Count);
            Assert.NotEqual(_copies[0], _copies[1]);
        }

        [Theory]
        [InlineData(1920, 1080)]
        [InlineData(3440, 1440)]
        public void AdviceForBothRolesFitsThePanel(int width, int height)
        {
            BeginTurned(false);
            _world.Target = _world.Parent = Vehicle(4, new PrefabBuilder("Fence").Grid(false).Armor(0, 0, 0).Armor(1, 0, 0).Build(), MatrixD.Identity);
            Deliver("measure parent");
            _world.Target = Vehicle(8, new PrefabBuilder("Fence").Grid(false).Armor(0, 0, 0).Armor(1, 0, 0).Build(), MatrixD.CreateTranslation(3, 0, 0));
            Deliver("measure ground");
            foreach (var role in new[] { _client.From, _client.Last.Measured })
            {
                role.Problem = FrameProblem.Controls;
                role.Check.Groups = 2;
            }
            var lines = Shown(FitMeasurement(width, height));
            Assert.Contains("Groups respawn. Axes 90 deg. Try /sy measure parent as", lines);
            Assert.Contains("Groups respawn. Axes 90 deg. Try /sy measure ground as", lines);
        }

        [Fact]
        public void ChildAdviceLeavesThePinAsItWas()
        {
            BeginTurned(false);
            _world.Target.Grids[0].Name = "Nothing of that name";
            foreach (var mode in new[] { "", "fixed", "ground" }) Deliver("measure " + mode);
            Assert.Null(_client.Last.Measured.Check);
            _world.Target.Grids[0].Name = "Fence";
            foreach (var mode in new[] { "", "fixed", "ground" }) Deliver("measure " + mode);
            Assert.NotNull(_client.Last.Measured.Check);
            Assert.Equal(_copies.Take(3), _copies.Skip(3));
        }

        [Fact]
        public void ADynamicPasteOfAStaticStructureIsNotSentToARefusal()
        {
            BeginTurned(false).ForceStatic = true;
            Deliver("measure");
            Assert.Equal(PinMode.Fixed, _client.Last.Values.Mode);
            Assert.Contains("/sy measure as \"A/Fence 01\"", _lines.Last());
            Deliver("measure as \"A/Fence 01\"");
            Assert.Equal(PinMode.Ground, _client.Last.Values.Mode);

            // The author's own Fixed is refused with the reason.
            Deliver("measure fixed");
            Assert.Contains("/sy measure fixed as", _lines.Last());
            Deliver("measure fixed as \"A/Fence 01\"");
            Assert.Contains("require ground placement", _lines.Last());
            Assert.Equal(3, _copies.Count);
        }

        [Theory]
        [InlineData("Cart", null)]
        [InlineData("Shared", null)]
        [InlineData("Fence \"01\"", "Use a tracked copy to verify the saved frame.")]
        public void ChildAdviceNeedsOneDefinitionAndAUsableCommand(string name, string text)
        {
            Register("Cart", "Plain");
            Register("One", "Shared").Pivot = Vector3.Right;
            Register("Two", "Shared").Pivot = Vector3.Right;
            Register("Fence \"01\"", "Quoted").Pivot = Vector3.Right;
            Begin(false);
            Target(2, name);
            Deliver("measure");
            Assert.Equal(text != null, _client.Last.Measured.Check != null);
            Assert.DoesNotContain("/sy measure as", _lines.Last());
            if (text != null) Assert.Contains("Check the child. " + text, _lines.Last());
            Assert.Single(_copies);
        }

        [Fact]
        public void AChildIdTooLongToSuggestGivesNoAdvice()
        {
            Register(new string('x', 1023), "Long").Pivot = Vector3.Right;
            Begin(false);
            Target(2, "Long");
            Deliver("measure");
            Assert.Null(_client.Last.Measured.Check);
            Assert.Single(_copies);
        }

        [Fact]
        public void AdviceWithoutADifferenceNamesTheRoleToCheck()
        {
            BeginTurned(false);
            _world.Target = _world.Parent = Vehicle(4, new PrefabBuilder("Fence").Grid(false).Armor(0, 0, 0).Armor(1, 0, 0).Build(), MatrixD.Identity);
            Deliver("measure parent");
            _world.Target = Vehicle(8, new PrefabBuilder("Fence").Grid(false).Armor(0, 0, 0).Armor(1, 0, 0).Build(), MatrixD.CreateTranslation(3, 0, 0));
            Deliver("measure");
            foreach (var role in new[] { _client.From, _client.Last.Measured })
            {
                role.Check.Turn = role.Check.Metres = role.Check.Lift = 0;
                role.Check.Unknown = true;
            }
            var lines = Shown(FitMeasurement(1920, 1080));
            Assert.Contains("Check the parent. Try /sy measure parent as", lines);
            Assert.Contains("Check the child. Try /sy measure as", lines);
        }

        [Fact]
        public void ChildLiftAloneIsAdvisedForGroundOnly()
        {
            RegisterBuggy();
            Begin(false);
            _world.Target = Vehicle(20, WheelPivotTests.Rover(5), MatrixD.CreateTranslation(4, 0, 0));
            Deliver("measure fixed");
            Assert.Null(_client.Last.Measured.Check);
            Deliver("measure ground");
            Assert.True(_client.Last.Measured.Check.Lift > .06);
            Assert.Contains("ground lift", _lines.Last());
            Assert.Contains("/sy measure ground as", _lines.Last());
        }

        // Two grids, hit on the smaller one, with every text as long as the reply's fields take.
        private LiveGroup LongNamed(long id, char letter)
        {
            var name = new string(letter, 340);
            var data = new PrefabBuilder(name).Grid(false).Armor(0, 0, 0).Grid(false).Armor(5, 0, 0).Armor(6, 0, 0).Build();
            Register(name, name, data: data).Pivot = Vector3.Right;
            var group = Vehicle(id, data, MatrixD.CreateTranslation(id, 0, 0));
            group.Grids[0].Name = new string(letter, 200);
            group.Cell = Vector3I.Zero;
            group.Block = new string(letter, 128);
            return group;
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AReplyTooLongForTheChildAdviceKeepsThePin(bool local)
        {
            StartDelivery(local);
            _world.Target = _world.Parent = LongNamed(10, '\u8ECA');
            MeasureCommand(local, "parent");
            Assert.True(_client.From.Check.Suggestion);
            _world.Target = LongNamed(20, '\u5C4B');
            MeasureCommand(local, "fixed");
            // Only the packet to a guest has a limit.
            Assert.Equal(local, _client.Last.Measured.Check != null);
            Assert.NotNull(_client.Last.From.Check);
            Assert.StartsWith("<Pinned Yaw=\"0\">", Assert.Single(_copies));
        }

        [Fact]
        public void AReplyNeverLosesTheCheckOfAChildMeasuredWithAs()
        {
            // That check is a warning about the pin itself. It takes 34 bytes, so some of
            // these replies are only just too long with it.
            var parent = LongNamed(10, '\u8ECA');
            var child = LongNamed(20, '\u5C4B');
            child.Block = "B";
            int refused = 0, kept = 0;
            for (int length = 0; length <= 500; length += 20)
            {
                StartDelivery(false);
                _world.Target = _world.Parent = parent;
                Deliver("measure parent");
                child.Grids[0].Name = "g" + new string('g', length);
                _world.Target = child;
                Deliver("measure fixed as " + new string('\u5C4B', 340));
                if (_client.Last == null)
                {
                    Assert.Contains("Measurement too long", _lines.Last());
                    refused++;
                }
                else
                {
                    Assert.NotNull(_client.Last.Measured.Check);
                    kept++;
                }
            }
            Assert.True(refused > 0 && kept > 0, refused + " refused, " + kept + " kept");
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

        // A request of the tool, straight to the server.
        private MeasureResult Ask(bool local, MeasureAction action, long number, long generation = 0, string use = null, long expect = 0)
        {
            var q = Ticket(action, generation);
            q.Connection = local ? Guid.Empty : Connection;
            q.Number = number;
            q.Use = use;
            q.Expect = expect;
            for (int i = 0; i < 15; i++) _server.Update();
            if (local) return _server.Local(_local, q);
            _server.Receive(9, false, 7, MeasureWire.Request(q));
            _server.Update();
            return MeasureWire.ReadReply(_answers.Last(), q);
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(false, false)]
        public void ADefinitionMeantForAnotherGridIsRefused(bool local, bool child)
        {
            // The pick hits the smaller of the two grids. The other one names the build.
            var data = new PrefabBuilder("Pair").Grid(false).Armor(0, 0, 0).Grid(false).Armor(5, 0, 0).Armor(6, 0, 0).Build();
            Register("Pair", "Pair", data: data).Pivot = Vector3.Right;
            StartDelivery(local, Warehouse());
            var parent = Ask(local, MeasureAction.From, 1);
            Assert.Null(parent.Error);
            var action = child ? MeasureAction.Fixed : MeasureAction.From;
            long generation = child ? parent.Generation : 0;
            var pair = Vehicle(40, data, MatrixD.CreateTranslation(30, 0, 0));

            // One untracked build and one that Scrapyard tracks, which has an answer of its own to "as".
            int number = 2;
            foreach (var other in new[] { Vehicle(50, data, MatrixD.CreateTranslation(60, 0, 0)), Member(20) })
            {
                _world.Target = other;
                var refused = Ask(local, action, number++, generation, "A/Pair", 41);
                Assert.Equal(MeasureFailure.WrongGrid, refused.Failure);
                Assert.Equal(parent.Generation, refused.Generation);
                Assert.Equal(0, _world.Watches[0].Stops);
            }
            Assert.Single(_world.Watches);

            _world.Target = pair;
            var taken = Ask(local, action, number, generation, "A/Pair", 41);
            Assert.Null(taken.Error);
            var role = child ? taken.Measured : taken.From;
            Assert.Equal(40, role.Hit);
            Assert.Equal(41, role.Reference);
            Assert.Equal("A/Pair", role.Key);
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
            MeasureCommand(local, "parent as Buggy");
            _world.Target = Vehicle(20, WheelPivotTests.Rover(5), MatrixD.CreateTranslation(4, 0, 0));
            MeasureCommand(local, "fixed as Buggy");
            Assert.False(_client.Last.From.Check.Warn);
            Assert.False(_client.Last.Measured.Check.Warn);
            var panel = new PanelLayout(MeasurePanel.Rows, 0, (text, scale) => new Vector2(text.Length * 10, 20) * scale);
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
            Deliver("measure parent");
            Assert.Contains("ground lift", _lines.Last());
            Target(20, "Cart");
            Deliver("measure");
            Assert.StartsWith("<Pinned Yaw=\"0\">", Assert.Single(_copies));
            Assert.Null(_client.Last.From.Check);
            Assert.DoesNotContain("parent as", _lines.Last());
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
            Deliver("measure parent as Box");
            _world.Target = Vehicle(6, cart, MatrixD.CreateTranslation(1, 0, 0));
            _world.Target.Grids[0].Name = _world.Parent.Grids[0].Name;
            Deliver("measure fixed as Box");
            var rows = FitMeasurement(1920, 1080).Rows.Where(r => r.Visible).ToList();
            Assert.EndsWith("A/Box (1)", rows.Single(r => r.Label == "Parent").Fitted);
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
            Assert.StartsWith("<Pinned Yaw=\"0\">", Assert.Single(_copies));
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
            Assert.StartsWith("<Pinned Yaw=\"0\">", Assert.Single(_copies));
        }
    }
}
