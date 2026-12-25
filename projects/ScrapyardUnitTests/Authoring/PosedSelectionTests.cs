using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Hud;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    /// <summary>
    /// A tracked piece whose structure can lie in several poses: it is measured as built, and
    /// everything that shows the measure says so. For Ground see GroundDeliveryTests.
    /// </summary>
    public class PosedSelectionTests : SelectionTestBase
    {
        private const string Short = "Several poses. Use one as built.";

        private static string Long(string id) => id +
            " can lie in several poses, and which one this is isn't recorded. The measure is for the piece as built: check that this one is.";

        // The shed (10) or a vehicle as the parent, and another as the child.
        private void Measure(long from, long to, string mode = "")
        {
            _world.Parent = _world.Target = Member(from);
            Deliver("measure parent");
            _world.Target = Member(to);
            Deliver("measure " + mode);
            Assert.True(_client.Last != null, string.Join(" / ", _lines));
        }

        private static string[] Shown(PanelLayout panel) => panel.Rows.Where(r => r.Visible).Select(r => r.Fitted).ToArray();

        [Theory]
        [InlineData(20, 10)]
        [InlineData(10, 20)]
        public void ATrackedPieceWithATurnedPoseIsMeasuredWithAWarning(long from, long to)
        {
            StartDelivery(false, Warehouse());
            Measure(from, to);
            string plain = Assert.Single(_copies);
            Assert.DoesNotContain(_lines, line => line.Contains("poses"));
            Assert.Equal(ReplySeverity.Normal, CommandWire.Severity(_lines.Last()));

            Tips("Truck");
            _lines.Clear();
            Measure(from, to);

            Assert.Equal(new[] { plain, plain }, _copies);
            bool parent = from == 20;
            Assert.Equal(parent, _client.From.HasPoses);
            Assert.Equal(!parent, _client.Last.Measured.HasPoses);
            // Once for the parent when it was picked, and once for the measure.
            Assert.Equal(parent ? 2 : 1, _lines.Count(line => line.Contains(Long("T/Truck"))));
            Assert.Equal(ReplySeverity.Warning, CommandWire.Severity(_lines.Last()));
            Assert.Single(Shown(FitMeasurement(1920, 1080)), Short);
        }

        [Theory]
        [InlineData(21, "T/Truck")]
        [InlineData(10, "T/Truck", "T/Shed")]
        public void EachStructureOfAPairIsNamedOnce(long child, params string[] named)
        {
            var service = Warehouse();
            _table.Add(_record.Id, new Scrapyard.Engine.Tracking.TrackedGrid { EntityId = 21, Piece = 2, Structure = "T/Truck", Ownable = true });
            Tips("Truck");
            Tips("Shed");
            StartDelivery(false, service);
            Measure(20, child);

            Assert.True(_client.From.HasPoses && _client.Last.Measured.HasPoses);
            // A message holds all the rows of a measure.
            Assert.Equal(named.Select(Long), _lines.Last().Split('\n').Where(row => row.Contains("can lie in several poses")));
            Assert.Equal(2, Shown(FitMeasurement(1920, 1080)).Count(row => row == Short));
        }

        [Fact]
        public void APoseThatIsNotTurnedGivesNoWarning()
        {
            StartDelivery(false, Warehouse());
            Tips("Truck", false);
            Measure(20, 10);
            NoWarning();
        }

        [Theory]
        [InlineData("")]
        [InlineData(" as T/Truck")]
        public void AnUntrackedCopyGivesNoWarning(string frame)
        {
            StartDelivery(false, Warehouse());
            Tips("Truck");
            _table.Untrack(20);
            _world.Parent = _world.Target = Member(20);
            Deliver("measure parent" + frame);
            Assert.Equal(frame == "" ? FrameSource.Live : FrameSource.LiveOverride, _client.From.Source);
            _world.Target = Member(10);
            Deliver("measure");
            NoWarning();
        }

        [Fact]
        public void APartIsReadFromTheLiveGridsAndGivesNoWarning()
        {
            StartDelivery(false, Warehouse());
            Tips("Shed");
            Measure(20, 11);
            Assert.True(_client.Last.Measured.Part);
            NoWarning();
        }

        private void NoWarning()
        {
            Assert.False(_client.From.HasPoses || _client.Last.Measured.HasPoses);
            Assert.DoesNotContain(_lines, line => line.Contains("poses"));
            Assert.DoesNotContain(Short, Shown(FitMeasurement(1920, 1080)));
            Assert.DoesNotContain(Labels(1280, 720), line => line.Contains(Short));
        }

        // What the view writes where the window has no room for a panel.
        private string[] Labels(int width, int height)
        {
            var view = new MeasureView(_client, Bind);
            view.Update(1);
            var canvas = new Canvas();
            view.Draw(canvas, 1, new Vector2(width, height), Vector2.Zero, new Vector3D(0, 0, 100), Vector3D.Forward);
            return canvas.Labels.Select(label => label.Text).ToArray();
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TheWarningStandsBesideThatOfOtherGroups(bool parent)
        {
            StartDelivery(false, Warehouse());
            Tips("Shed");
            Measure(parent ? 10 : 20, parent ? 20 : 10);
            Assert.Equal(2, (parent ? _client.From : _client.Last.Measured).Groups);

            foreach (var size in new[] { new Point(1280, 720), new Point(1920, 1080), new Point(3440, 1440) })
            {
                string[] rows = Shown(FitMeasurement(size.X, size.Y));
                Assert.Single(rows, "Other groups respawn. Avoid duplicate slots.");
                Assert.Single(rows, Short);
            }

            string[] labels = Labels(960, 320);
            Assert.Single(labels, "Other groups respawn. Avoid duplicate slots.");
            Assert.Single(labels, Short);
            Assert.Contains(_lines, line => line.Contains("original prefab positions"));
            Assert.Contains(_lines, line => line.Contains(Long("T/Shed")));
        }

        [Fact]
        public void TheFullestMeasurePanelKeepsBothWarningsOfBothRoles()
        {
            var service = Warehouse();
            Tips("Shed");
            StartDelivery(false, service);
            Measure(20, 10);
            // Both as buildings with other groups, each hit beside its reference.
            foreach (var role in new[] { _client.From, _client.Last.Measured })
            {
                role.HasPoses = true;
                role.Notice = FrameNotice.OtherGroupsRespawn;
                role.Reference = role.Hit + 100;
                role.ReferenceName = "Reference grid";
            }

            var hidden = new Outlines { From = OutlineState.Hidden, Child = OutlineState.Hidden };
            foreach (var size in new[] { new Point(1280, 720), new Point(1920, 1080), new Point(3440, 1440) })
            {
                string[] rows = Shown(FitMeasurement(size.X, size.Y, outlines: hidden));
                Assert.Equal(2, rows.Count(row => row == "Other groups respawn. Avoid duplicate slots."));
                Assert.Equal(2, rows.Count(row => row == Short));
            }
        }

        [Theory]
        [InlineData(FrameSource.Live)]
        [InlineData(FrameSource.LiveOverride)]
        [InlineData(FrameSource.PrefabGroup)]
        public void ARoleThatIsNotTrackedCannotHavePoses(FrameSource source)
        {
            var service = Warehouse();
            _world.Target = _world.Parent = Member(source == FrameSource.PrefabGroup ? 11 : 20);
            if (source != FrameSource.PrefabGroup) _table.Untrack(20);
            var q = Ticket(MeasureAction.From);
            q.Use = source == FrameSource.LiveOverride ? "T/Truck" : null;
            var result = MeasureResult.Capture(service.From(_local, _ray, q.Use));
            Assert.Equal(source, result.From.Source);
            byte[] sent = MeasureWire.Reply(q, result);
            Assert.NotNull(MeasureWire.ReadReply(sent, q));

            // The writer refuses it, and so does the reader where another writer did not. The
            // flags stand after the outcome, the generation, the source and the notice.
            result.From.HasPoses = true;
            Assert.Null(MeasureWire.Reply(q, result));
            sent[47 + 1 + 8 + 2] |= 128;
            Assert.Null(MeasureWire.ReadReply(sent, q));
        }
    }
}
