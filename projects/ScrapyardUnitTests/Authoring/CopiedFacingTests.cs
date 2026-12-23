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
using Facing = VRageMath.Base6Directions.Direction;

namespace Scrapyard.UnitTests.Authoring
{
    /// <summary>
    /// A copy of a spawned piece has lost the control its definition takes the facing from.
    /// Naming the definition gives the copy the facing saved with it.
    /// </summary>
    public class CopiedFacingTests : SelectionTestBase
    {
        // An open row of blocks with the control inside its bounds.
        private static PrefabBuilder Cart(MatrixD? saved = null, bool inner = true)
        {
            var cart = new PrefabBuilder("Cart").Grid(saved: saved).Armor(0, 0, 0).Armor(3, 0, 0).Armor(0, 2, 0);
            return inner ? cart.Armor(2, 0, 0) : cart;
        }

        private static PrefabBuilder Control(PrefabBuilder cart, Facing forward = Facing.Left, Facing up = Facing.Up)
        {
            return cart.Remote(1, 0, 0, b => { b.Forward = forward; b.Up = up; });
        }

        private static PrefabBuilder Helper(PrefabBuilder cart) => cart.Block("Light", "Helper", 0, -3, 0, b => b.Name = "Remove");

        private StructureDef Define(PrefabData data, Vector3? pivot = null, bool keep = false, float? yaw = null)
        {
            var def = Register("Trailer", "Cart", data: data);
            var rules = new ProcessingRuleSet { Mod = "A", Id = "Trim" };
            if (!keep) rules.RemoveBlocks.Add(new RemoveBlocksRule { Type = "RemoteControl" });
            rules.RemoveBlocks.Add(new RemoveBlocksRule { Name = "Remove" });
            _content.ProcessingRuleSets.Add(rules.Key, rules);
            def.Processing.Add(rules.Key);
            def.Pivot = pivot;
            def.Yaw = yaw;
            def.Piece = PieceMeasurer.Measure(data, def, BlockRemoval.For(data, rules.RemoveBlocks), null, new List<PieceProblem>());
            return def;
        }

        private MeasureRole Measure(bool local, PrefabData build, string text, MatrixD? world = null)
        {
            _world.Target = Vehicle(8, build, world ?? MatrixD.Identity);
            if (text.StartsWith("parent")) _world.Parent = _world.Target;
            if (local) Type("measure " + text); else Deliver("measure " + text);
            return text.StartsWith("parent") ? _client.From : _client.Last.Measured;
        }

        private void Begin(bool local = false)
        {
            StartDelivery(local);
            if (local) Type("measure parent"); else Deliver("measure parent");
        }

        private static void Same(MatrixD expected, MatrixD actual)
        {
            Assert.Equal(0, Vector3D.Distance(expected.Forward, actual.Forward), 9);
            Assert.Equal(0, Vector3D.Distance(expected.Up, actual.Up), 9);
            Assert.Equal(0, Vector3D.Distance(expected.Translation, actual.Translation), 9);
        }

        [Theory]
        [InlineData(true, true, true)]
        [InlineData(true, false, true)]
        [InlineData(false, true, true)]
        [InlineData(false, false, true)]
        [InlineData(true, true, false)]
        [InlineData(true, false, false)]
        [InlineData(false, true, false)]
        [InlineData(false, false, false)]
        public void ANamedCopyIsMeasuredLikeTheOriginal(bool local, bool parent, bool pivot)
        {
            // The grid is turned in the file and in the world, and the control lies on its side.
            var saved = MatrixD.CreateFromYawPitchRoll(.7, -1.1, .4);
            saved.Translation = new Vector3D(100, 5, -20);
            var world = MatrixD.CreateRotationY(.3);
            world.Translation = new Vector3D(20, 0, 7);
            var def = Define(Control(Cart(saved), Facing.Down, Facing.Left).Build(), pivot ? new Vector3(1.25f, .5f, -2) : (Vector3?)null);
            var original = Control(Cart(), Facing.Down, Facing.Left).Build();
            var copy = Cart().Build();
            string role = parent ? "parent" : "fixed", named = role + " as Trailer";
            Begin(local);

            var full = Measure(local, original, named, world);
            Assert.False(full.Check.Different);
            if (parent) MeasureNext(local);
            var plain = Measure(local, copy, role, world);
            Assert.True(plain.Check.Suggestion);
            Assert.True(plain.Check.Turn > 1);
            Assert.Contains("axes differ by", _lines.Last());
            if (parent) MeasureNext(local);

            var result = Measure(local, copy, named, world);
            Assert.False(result.Check.Warn);
            Assert.DoesNotContain("differ", _lines.Last());
            Same(def.Piece.Grids[0].ToPiece, result.Drawing.ToPiece);
            Same(full.Drawing.ToPiece, result.Drawing.ToPiece);
            if (parent) MeasureNext(local);
            Assert.Equal(3, _copies.Count);
            Assert.NotEqual(_copies[0], _copies[1]);
            Assert.Equal(_copies[0], _copies[2]);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ACopyIsTurnedOnceByTheYaw(bool control)
        {
            // The control lies on its side, so neither the grid's own axes nor a second turn look the same.
            Func<bool, PrefabData> build = with => (with ? Control(Cart(), Facing.Down, Facing.Left) : Cart()).Build();
            var data = build(true);
            var def = Define(data, yaw: 90);
            var plain = PieceMeasurer.Measure(data, new StructureDef(), null, null, new List<PieceProblem>()).Grids[0].ToPiece;
            Begin();
            var result = Measure(false, build(control), "fixed as Trailer");
            Assert.False(result.Check.Different);
            Same(def.Piece.Grids[0].ToPiece, result.Drawing.ToPiece);

            // What looked ahead looks to the left once the piece is turned to the right.
            var ahead = plain.Forward;
            Assert.Equal(0, Vector3D.Distance(new Vector3D(ahead.Z, ahead.Y, -ahead.X), result.Drawing.ToPiece.Forward), 9);
        }

        [Fact]
        public void AChangedCopyIsTurnedFromItsGrid()
        {
            Define(Control(Cart(), Facing.Down, Facing.Left).Build(), yaw: 90);
            Begin();
            var result = Measure(false, Cart().Armor(1, 0, 0).Build(), "fixed as Trailer");
            Assert.True(result.Check.Different);
            Assert.Equal(0, Vector3D.Distance(Vector3D.Left, result.Drawing.ToPiece.Forward), 9);
            Assert.Equal(0, Vector3D.Distance(Vector3D.Up, result.Drawing.ToPiece.Up), 9);
        }

        // Another build, to get a pin from the parent just measured.
        private void MeasureNext(bool local)
        {
            _world.Target = SupportTests.Grid(30, 9);
            if (local) Type("measure fixed"); else Deliver("measure fixed");
        }

        [Fact]
        public void ShiftClickClearsTheAxesOfACopy()
        {
            Define(Control(Cart()).Build());
            Equip();
            Parent();
            _world.Target = Vehicle(8, Cart().Build(), MatrixD.Identity);
            Click();
            Assert.Contains(Visible(), line => line.Contains("Axes 90 deg"));
            Click(new ToolButtons { Left = true, NewLeft = true, Shift = true });
            Assert.Equal("A/Trailer", _client.Last.Measured.Key);
            Assert.DoesNotContain(Visible(), line => line.Contains("Axes"));
        }

        private IEnumerable<string> Visible() => FitMeasurement(1920, 1080, true).Rows.Where(r => r.Visible).Select(r => r.Fitted);

        // Not proven to be the same grid, so the difference stays on show.
        private void KeepsItsAxes(PrefabData build)
        {
            Begin();
            var plain = Measure(false, build, "fixed").Drawing.ToPiece;
            var named = Measure(false, build, "fixed as Trailer");
            Assert.True(named.Check.Different);
            Assert.Equal(plain.Forward, named.Drawing.ToPiece.Forward);
            Assert.Equal(plain.Up, named.Drawing.ToPiece.Up);
        }

        [Fact]
        public void ACopyWithAnotherBlockInsideKeepsItsAxes()
        {
            Define(Control(Cart()).Build());
            KeepsItsAxes(Cart().Armor(1, 0, 0).Build());
        }

        [Fact]
        public void ACopyWithOtherBoundsKeepsItsAxes()
        {
            Define(Control(Cart()).Build());
            KeepsItsAxes(Cart(inner: false).Armor(4, 0, 0).Build());
        }

        [Fact]
        public void ABuildOfTheOtherGridSizeKeepsItsAxes()
        {
            Define(Control(new PrefabBuilder("Cart").Grid().Armor(0, 0, 0)).Build());
            // One block that fills the same box.
            KeepsItsAxes(new PrefabBuilder("Cart").Grid(false)
                .Block("CubeBlock", "Big", -2, -2, -2, b => b.Size = new Vector3I(5, 5, 5)).Build());
        }

        [Fact]
        public void AControlStillOnTheBuildDecides()
        {
            Define(Control(Cart()).Build());
            KeepsItsAxes(Control(Cart(), Facing.Right).Build());
        }

        [Fact]
        public void AControlThatStaysOnThePieceIsMissedOnACopy()
        {
            // Something else took its place, so count and bounds are the same.
            Define(Control(Cart()).Build(), keep: true);
            KeepsItsAxes(Cart().Armor(1, 0, 0).Build());
        }

        [Fact]
        public void SeatsLeftOnACopyDoNotDecide()
        {
            // A seat ranks below a Remote Control. These two face different ways.
            Func<PrefabBuilder> seats = () => Cart()
                .Cockpit(1, 1, 0, b => { b.ShipControl = false; b.Forward = Facing.Right; })
                .Cockpit(2, 1, 0, b => { b.ShipControl = false; b.Forward = Facing.Backward; });
            var def = Define(Control(seats()).Build());
            Begin();
            Assert.True(Measure(false, seats().Build(), "fixed").FrameIssue);
            var result = Measure(false, seats().Build(), "fixed as Trailer");
            Assert.False(result.Check.Warn);
            Assert.False(result.FrameIssue);
            Same(def.Piece.Grids[0].ToPiece, result.Drawing.ToPiece);
        }

        [Fact]
        public void TheControlMayHaveBeenOnAnotherGrid()
        {
            Func<bool, PrefabData> build = control =>
            {
                var small = new PrefabBuilder("Cart").Grid(false).Armor(0, 0, 0);
                if (control) Control(small);
                return small.Grid(saved: MatrixD.CreateTranslation(0, 5, 0)).Armor(0, 0, 0).Armor(1, 0, 0).Armor(0, 1, 0).Build();
            };
            Define(build(true));
            Begin();
            var full = Measure(false, build(true), "fixed as Trailer");
            var result = Measure(false, build(false), "fixed as Trailer");
            Assert.Equal(9, result.Reference);
            Assert.False(result.Check.Different);
            Same(full.Drawing.ToPiece, result.Drawing.ToPiece);
        }

        [Fact]
        public void AHelperLeftOnACopyKeepsTheGravityPoint()
        {
            Define(Helper(Control(Cart(), Facing.Down, Facing.Left)).Build(), new Vector3(1.25f, 0, 0));
            Begin();
            Measure(false, Helper(Control(Cart(), Facing.Down, Facing.Left)).Build(), "as Trailer");
            var expected = _world.GravityPoint;
            _world.GravityPoint = default;
            var copy = Measure(false, Helper(Cart()).Build(), "as Trailer");
            Assert.Equal(1, copy.Check.Excluded);
            Assert.False(copy.Check.Different);
            Assert.Equal(0, Vector3D.Distance(expected, _world.GravityPoint), 6);
        }

        [Fact]
        public void AHelperInPlaceOfAMissingBlockKeepsTheGravityPoint()
        {
            // With its control the damaged build has as many blocks as the piece has without.
            var damaged = Control(Cart(inner: false), Facing.Right).Build();
            var data = Control(Cart()).Build();
            var def = Define(data, new Vector3(1.25f, 0, 0));
            Begin();
            Assert.True(Measure(false, damaged, "as Trailer").Check.Different);
            var point = _world.GravityPoint;
            _world.GravityPoint = default;
            // Without removal there is only one measure to take the point from.
            def.Processing.Clear();
            def.Piece = PieceMeasurer.Measure(data, def, null, null, new List<PieceProblem>());
            Measure(false, damaged, "as Trailer");
            Assert.Equal(0, Vector3D.Distance(_world.GravityPoint, point), 6);
        }
    }
}
