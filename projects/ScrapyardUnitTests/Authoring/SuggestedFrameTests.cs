using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Hud;
using Scrapyard.Engine.Prefabs;
using Scrapyard.UnitTests.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    /// <summary>Shift + LMB in Measure repeats a pick with the definition on show.</summary>
    public class SuggestedFrameTests : SelectionTestBase
    {
        private const string Fence = "A/Fence 01";
        private const int PreviewTicks = 1200;
        private static readonly ToolButtons ShiftLeft = new ToolButtons { Left = true, NewLeft = true, Shift = true };
        private static readonly ToolButtons ShiftRight = new ToolButtons { Right = true, NewRight = true, Shift = true };
        private readonly PrefabData _data = new PrefabBuilder("Fence").Grid(false).Armor(0, 0, 0).Armor(1, 0, 0).Build();
        private StructureDef _def;

        private LiveGroup Paste(long id) => Vehicle(id, _data, MatrixD.CreateTranslation(id, 0, 0));

        // The fence is a definition with a pivot and facing of its own. The aim is on a paste of it.
        private void Begin(bool direct, bool parent = false)
        {
            _def = Register("Fence 01", "Fence", data: _data);
            _def.Pivot = new Vector3(1.25, 0, 0);
            _def.Up = Vector3.Up;
            _def.Forward = Vector3.Right;
            _def.Piece = PieceMeasurer.Measure(_data, _def, null, null, new List<PieceProblem>());
            if (parent) _world.Target = _world.Parent = Paste(4);
            Equip(direct);
            Parent();
            _world.Target = Paste(8);
        }

        private void Suggest()
        {
            Click();
            Assert.Equal(Fence, _client.Last.Measured.Check.Hint);
            Assert.Null(_client.Last.Measured.Key);
            Assert.Single(_copies);
        }

        // Wait until the result on show has only this many ticks left.
        private void Age(int left)
        {
            while (Math.Round(_client.PreviewFraction * PreviewTicks) > left) Advance(1);
            Assert.NotNull(_client.Last);
        }

        private void Command(bool direct, string text)
        {
            if (direct) Type(text); else Deliver(text);
            Advance(ToolControls.PickSpacing);
        }

        [Theory]
        [InlineData(true, 0, "")]
        [InlineData(false, 0, "")]
        [InlineData(true, 1, "fixed ")]
        [InlineData(false, 1, "fixed ")]
        [InlineData(true, 2, "ground ")]
        [InlineData(false, 2, "ground ")]
        public void ShiftClickCopiesThePinOfTheTypedDefinition(bool direct, int cycles, string mode)
        {
            Begin(direct);
            for (int i = 0; i < cycles; i++) Press(ShiftRight);
            Suggest();
            Click(ShiftLeft);
            Assert.Equal(Fence, _client.Last.Measured.Key);
            Assert.False(_client.Last.Measured.Check.Different);
            Assert.True(_tool.Sent);
            Assert.Equal(2, _copies.Count);
            Assert.NotEqual(_copies[0], _copies[1]);
            Assert.Empty(_lines);
            Assert.Empty(_notifications);
            Command(direct, "measure " + mode + "as \"" + Fence + "\"");
            Assert.Equal(_copies[1], _copies[2]);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ShiftClickRepeatsTheDefinitionUntilAPlainClick(bool direct)
        {
            Begin(direct);
            Suggest();
            Click(ShiftLeft);
            Click(ShiftLeft);
            Assert.Equal(_copies[1], _copies[2]);
            _world.Target.Grids[0].World.Translation += Vector3D.Right;
            Click(ShiftLeft);
            Assert.Equal(Fence, _client.Last.Measured.Key);
            Assert.NotEqual(_copies[2], _copies[3]);
            Click();
            Assert.Null(_client.Last.Measured.Key);
            Assert.Equal(5, _copies.Count);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ShiftClickRepeatsATypedDefinitionWithThePlacementOnTheStrip(bool direct)
        {
            Begin(direct);
            Command(direct, "measure ground as \"" + Fence + "\"");
            Assert.Equal(PinMode.Ground, _client.Last.Values.Mode);
            Click(ShiftLeft);
            Assert.Equal(Fence, _client.Last.Measured.Key);
            Assert.Equal(PinMode.Fixed, _client.Last.Values.Mode);
            Assert.Equal(MeasureReason.Floor, _client.Last.Reason);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ShiftClickCorrectsTheParentInParentModeOnly(bool direct)
        {
            Begin(direct, parent: true);
            Assert.Equal(Fence, _client.From.Check.Hint);
            // In child mode the click is about the child, which has no definition on show yet.
            Click(ShiftLeft);
            Assert.Null(_client.From.Key);
            Assert.Null(_client.Last.Measured.Key);
            Assert.Single(_copies);

            Press(Right);
            _world.Target = _world.Parent;
            Click(ShiftLeft);
            Assert.Equal(Fence, _client.From.Key);
            Assert.True(_tool.Child);
            Assert.Null(_client.Last);
            Assert.Empty(_lines);

            // Another grid does not replace it.
            var from = _client.From;
            long generation = _client.Generation;
            Press(Right);
            _world.Target = Paste(12);
            Click(ShiftLeft);
            Assert.Equal(MeasureFailure.WrongGrid, _tool.Failure);
            Assert.Same(from, _client.From);
            Assert.Equal(generation, _client.Generation);
            Assert.False(_tool.Child);
            Click();
            Assert.Equal(12, _client.From.Hit);
            Assert.Null(_client.From.Key);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TheChildsDefinitionIsNotUsedForAParent(bool direct)
        {
            Begin(direct);
            Suggest();
            Press(Right);
            Assert.NotNull(_client.Last);
            Click(ShiftLeft);
            Assert.Equal(8, _client.From.Hit);
            Assert.Null(_client.From.Key);
        }

        [Theory]
        [InlineData(true, "grid", MeasureFailure.WrongGrid)]
        [InlineData(false, "grid", MeasureFailure.WrongGrid)]
        [InlineData(true, "miss", MeasureFailure.Aim)]
        [InlineData(false, "miss", MeasureFailure.Aim)]
        [InlineData(true, "camera", MeasureFailure.Aim)]
        [InlineData(false, "camera", MeasureFailure.Aim)]
        [InlineData(true, "static", MeasureFailure.StaticChild)]
        [InlineData(false, "static", MeasureFailure.StaticChild)]
        public void ARefusedShiftClickCanBeRepeated(bool direct, string cause, MeasureFailure failure)
        {
            Begin(direct);
            _def.ForceStatic = cause == "static";
            if (cause == "static") Press(ShiftRight);
            Suggest();
            var from = _client.From;
            var last = _client.Last;
            var target = _world.Target;
            // The old result would end before the author can aim again.
            Age(5);
            if (cause == "grid") _world.Target = Paste(12);
            if (cause == "miss") _world.Target = null;
            _missing = cause == "camera";
            Press(ShiftLeft);
            if (!direct && cause != "camera") _client.Receive(Answer(), true);
            Assert.Equal(failure, _tool.Failure);
            Assert.Same(from, _client.From);
            Assert.Same(last, _client.Last);
            Assert.False(_tool.Sent);
            Assert.Single(_copies);
            Advance(ToolControls.PickSpacing - 1);

            _world.Target = target;
            _missing = false;
            if (cause == "static") Press(ShiftRight); // Ground
            Click(ShiftLeft);
            Assert.Equal(Fence, _client.Last.Measured.Key);
            Assert.Equal(2, _copies.Count);
            Assert.Empty(_lines);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AResultEndsAfterTheLastShiftClick(bool direct)
        {
            Begin(direct);
            Suggest();
            Age(5);
            _world.Target = null;
            Press(ShiftLeft);
            if (!direct) _client.Receive(Answer(), true);
            Advance(PreviewTicks - 1);
            Assert.NotNull(_client.Last);
            Advance(1);
            Assert.Null(_client.Last);
        }

        [Theory]
        [InlineData("timeout")]
        [InlineData("send")]
        [InlineData("cancel")]
        [InlineData("put away")]
        public void ALostShiftClickCanBeRepeated(string cause)
        {
            Begin(false);
            Suggest();
            var last = _client.Last;
            Age(5);
            _sendFails = cause == "send";
            Press(ShiftLeft);
            if (cause == "timeout")
            {
                Assert.Equal(ToolPending.Child, _client.Pending);
                Advance(600);
                Assert.Equal(MeasureFailure.Timeout, _tool.Failure);
            }
            if (cause == "send") Assert.Equal(MeasureFailure.Unavailable, _tool.Failure);
            if (cause == "cancel")
            {
                Press(Right);
                Assert.False(_tool.Child);
                Press(Right);
            }
            if (cause == "put away")
            {
                var item = _focus.Item;
                _focus.Item = null;
                Advance(1);
                _focus.Item = item;
                Advance(1);
                _tool.Presented(true);
            }
            Assert.Equal(ToolPending.None, _client.Pending);
            Assert.Same(last, _client.Last);
            Assert.Single(_copies);
            _sendFails = false;
            Advance(ToolControls.PickSpacing);
            Click(ShiftLeft);
            Assert.Equal(Fence, _client.Last.Measured.Key);
            Assert.Equal(2, _copies.Count);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AFailedCopyCanBeRepeatedWithTheDefinition(bool direct)
        {
            Begin(direct);
            Suggest();
            _clipboardError = true;
            Click(ShiftLeft);
            Assert.Equal(MeasureFailure.Clipboard, _tool.Failure);
            Assert.False(_tool.Sent);
            Assert.Equal(Fence, _client.Last.Measured.Key);
            Assert.Single(_copies);
            _clipboardError = false;
            Click(ShiftLeft);
            Assert.Equal(Fence, _client.Last.Measured.Key);
            Assert.Equal(2, _copies.Count);
        }

        [Fact]
        public void AParentsTimeoutLosesTheParent()
        {
            Begin(false, parent: true);
            Press(Right);
            Press(ShiftLeft);
            Assert.Equal(ToolPending.From, _client.Pending);
            Advance(600);
            Assert.Null(_client.From);
            Click(ShiftLeft);
            Assert.Equal(8, _client.From.Hit);
            Assert.Null(_client.From.Key);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AWithdrawnResultStaysGoneAfterARefusal(bool parentLost)
        {
            Begin(false);
            Suggest();
            Press(ShiftLeft);
            Assert.NotNull(_client.Last);
            if (parentLost) _world.Watches[_world.Watches.Count - 1].Current = false;
            else
            {
                _client.Retire(_client.Last.Measured);
                _world.Target = Paste(12);
            }
            _client.Receive(Answer(), true);
            Assert.Equal(parentLost ? MeasureFailure.ParentLost : MeasureFailure.WrongGrid, _tool.Failure);
            Assert.Null(_client.Last);
            Assert.Equal(parentLost, _client.From == null);
            Assert.Single(_copies);
        }

        [Fact]
        public void AReplyThatCannotBeCopiedLeavesNoResult()
        {
            // The pin would be on show without ever reaching the clipboard.
            Begin(false);
            Suggest();
            Press(ShiftLeft);
            var late = Answer();
            _tool.Stop();
            _client.Receive(late, true);
            Assert.Single(_copies);
            Assert.Null(_client.Last);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AResultWithdrawnAfterThePressIsNotUsed(bool direct)
        {
            Begin(direct);
            Suggest();
            int pictures = _pictures;
            _tool.Sample(default);
            _tool.Sample(ShiftLeft);
            _client.Retire(_client.Last.Measured);
            _client.Update();
            Assert.Equal(pictures, _pictures);
            Assert.Equal(ToolPending.None, _client.Pending);
            Assert.Single(_copies);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ShiftHeldAfterChangingThePlacementAppliesTheSuggestion(bool direct)
        {
            Begin(direct);
            Suggest();
            Press(ShiftRight);
            _tool.Sample(new ToolButtons { Shift = true });
            _tool.Sample(ShiftLeft);
            _client.Update();
            if (!direct) _client.Receive(Answer(), true);
            Assert.Equal(Fence, _client.Last.Measured.Key);
            Assert.Equal(PinMode.Fixed, _client.Last.Values.Mode);
            Assert.Equal(MeasureReason.Explicit, _client.Last.Reason);
        }

        // --- the panel ---------------------------------------------------------------------------

        private static string[] Shown(PanelLayout panel) =>
            panel.Rows.Where(r => r.Visible).Select(r => r.Fitted).ToArray();

        // A parent and a child that both carry a suggestion.
        private void BothSuggest()
        {
            Begin(true, parent: true);
            Suggest();
            Assert.Equal(Fence, _client.Last.From.Check.Hint);
        }

        [Fact]
        public void AdviceNamesTheControlOfTheModeTheToolIsIn()
        {
            BothSuggest();
            var layout = new MeasureLayout((s, f) => new Vector2(s.Length * 13, 37) * f);
            string[] Lines(bool equipped)
            {
                layout.Prepare(new Vector2(1920, 1080), default, _client, _tool, equipped);
                Assert.True(layout.ShowDetails);
                return Shown(layout.Details).Where(l => l.StartsWith("Axes")).ToArray();
            }
            Assert.Equal(new[] { "Axes 90 deg. [RMB] Correct the parent", "Axes 90 deg. [Shift + LMB] Use Fence 01" }, Lines(true));
            Press(Right);
            Assert.Equal(new[] { "Axes 90 deg. [Shift + LMB] Use Fence 01", "Axes 90 deg. [RMB] Correct the child" }, Lines(true));
            Assert.Equal(new[] { "Axes 90 deg. Try /sy measure parent as", "Axes 90 deg. Try /sy measure as" }, Lines(false));
            Press(Right);
            Click(ShiftLeft);
            Assert.Equal(new[] { "Axes 90 deg. [RMB] Correct the parent" }, Lines(true));
        }

        [Theory]
        [InlineData(1.0, 0, "Pivot 1 m. ", "Pivot 1 m. ")]
        [InlineData(0, 0.5, "Lift 0.5 m. ", "Lift 0.5 m. ")]
        [InlineData(0, 0, "Check the child. ", "")]
        public void EveryDifferenceTakesTheSameEndings(double metres, double lift, string own, string other)
        {
            BothSuggest();
            var check = _client.Last.Measured.Check;
            check.Turn = 0;
            check.Metres = metres;
            check.Lift = lift;
            check.Unknown = metres == 0 && lift == 0;
            Assert.Contains(own + "[Shift + LMB] Use Fence 01", Shown(FitMeasurement(1920, 1080, child: true)));
            Assert.Contains(other + "[RMB] Correct the child", Shown(FitMeasurement(1920, 1080, child: false)));
        }

        [Theory]
        [InlineData(1920, 1080, true)]
        [InlineData(1920, 1080, false)]
        [InlineData(3440, 1440, true)]
        [InlineData(3440, 1440, false)]
        public void AdviceWithEveryWarningFitsInBothModes(int width, int height, bool child)
        {
            BothSuggest();
            foreach (var role in new[] { _client.From, _client.Last.Measured })
            {
                role.Problem = FrameProblem.Controls;
                role.Check.Groups = 2;
            }
            var lines = Shown(FitMeasurement(width, height, child));
            Assert.Contains("Groups respawn. Axes 90 deg. [Shift + LMB] Use Fence 01", lines);
            Assert.Contains("Groups respawn. Axes 90 deg. [RMB] Correct the " + (child ? "parent" : "child"), lines);
        }

        [Theory]
        [InlineData(1920, 1080)]
        [InlineData(3440, 1440)]
        public void ARefusalIsReadableBelowTheKeptResult(int width, int height)
        {
            BothSuggest();
            _world.Target = Paste(12);
            Click(ShiftLeft);
            float scale = height / 1080f;
            var layout = new MeasureLayout((s, f) => new Vector2(s.Length * 13, 37) * (f * scale));
            layout.Prepare(new Vector2(width, height), default, _client, _tool, true);
            Assert.True(layout.ShowStrip && layout.ShowDetails && layout.ShowFeedback);
            Assert.Equal("Different grid. Aim at the same one or release Shift.", string.Join(" ", Shown(layout.Feedback)));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ALongNameIsShortenedInsideTheAdvice(bool groups)
        {
            BothSuggest();
            var check = _client.Last.Measured.Check;
            check.Hint = "A/" + new string('x', 120) + "Fence 01";
            if (groups)
            {
                _client.Last.Measured.Problem = FrameProblem.Controls;
                check.Groups = 2;
            }
            var line = Assert.Single(Shown(FitMeasurement(1920, 1080, child: true)), l => l.Contains("[Shift + LMB]"));
            Assert.Contains("[Shift + LMB] Use x", line);
            Assert.EndsWith("\u2026ce 01", line);
        }

        [Fact]
        public void ShiftClickNamesTheGridThatNamedTheBuild()
        {
            // The pick hits the smaller grid, which can come off. The definition is about the other one.
            var data = new PrefabBuilder("Pair").Grid(false).Armor(0, 0, 0).Grid(false).Armor(5, 0, 0).Armor(6, 0, 0).Build();
            Register("Pair", "Pair", data: data).Pivot = Vector3.Right;
            Begin(false);
            _world.Target = Vehicle(40, data, MatrixD.CreateTranslation(30, 0, 0));
            Click();
            Assert.Equal(40, _client.Last.Measured.Hit);
            _world.Target.Grids.RemoveAt(1);
            Click(ShiftLeft);
            Assert.Equal(MeasureFailure.WrongGrid, _tool.Failure);
            Assert.Single(_copies);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ShiftClickAppliesAnIdThatChatCannotQuote(bool direct)
        {
            Register("Gate \"01\"", "Gate").Pivot = Vector3.Right;
            Begin(direct);
            _world.Target = SupportTests.Grid(9, 1);
            _world.Target.Grids[0].Name = "Gate";
            Click();
            Click(ShiftLeft);
            Assert.Equal("A/Gate \"01\"", _client.Last.Measured.Key);
            Assert.Equal(2, _copies.Count);
        }
    }
}
