using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Scrapyard.Engine.Authoring;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public class MeasureFailureTests : SelectionTestBase
    {
        // Keep the catalogue internal to the mod. Enumerate it here so new entries need expectations.
        private const BindingFlags Catalogue = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        [Fact]
        public void NamedMeasurementErrorsKeepTheirCodesAndPrivateDetailsOnTheWire()
        {
            var expected = new Dictionary<string, MeasureFailure>();
            void Expect(MeasureFailure code, params string[] names)
            {
                foreach (string name in names) expected.Add(name, code);
            }

            Expect(MeasureFailure.Access, "AdminsOnly", "InvalidOwner", "StaleSession", "CannotSelect");
            Expect(MeasureFailure.Unavailable, "NoTracking", "Disconnected", "SendFailed", "NoContent");
            Expect(MeasureFailure.Busy, "Busy");
            Expect(MeasureFailure.Timeout, "Timeout");
            Expect(MeasureFailure.Aim, "NoCamera", "BadRay", "OutsideWorld", "TooManyHits", "InvalidHit",
                "Obstructed", "EdgeHit", "NoTarget", "GridGone", "NoGroup");
            Expect(MeasureFailure.SizeLimit, "GridLimit", "CellLimit");
            Expect(MeasureFailure.PartialTracking, "PartialTracking");
            Expect(MeasureFailure.ConvertedBase, "ConvertedBase");
            Expect(MeasureFailure.ParentLost, "SelectParent", "ParentChanged", "GridChanged");
            Expect(MeasureFailure.SameGroup, "SameGroup");
            Expect(MeasureFailure.StaticChild, "StaticChild");
            Expect(MeasureFailure.Clipboard, "Clipboard");
            Expect(MeasureFailure.WrongGrid, "WrongGrid");
            Expect(MeasureFailure.Other, "InvalidId", "LocalFault", "ServerFault", "InvalidResult",
                "ReplyTooLong", "InvalidReply", "WatchFailed", "SelectionChanged", "InvalidMode",
                "UnavailableGrid", "MissingGrid", "DuplicateGrid", "JoinedSpawns", "HitLeft", "StillSpawning",
                "MissingId", "NoLiveMeasure", "InvalidComponents", "JoinedGroups", "UnknownFragment",
                "MissingBase", "MismatchedFragments", "TrackingChanged");

            var fields = typeof(MeasureError).GetFields(Catalogue).Where(f => f.FieldType == typeof(MeasureError));
            Assert.Equal(expected.Keys.OrderBy(n => n), fields.Select(f => f.Name).OrderBy(n => n));
            var request = Ticket(MeasureAction.From);
            foreach (var field in fields)
            {
                var error = Assert.IsType<MeasureError>(field.GetValue(null));
                Assert.True(expected[field.Name] == error.Code, field.Name + " returned " + error.Code);
                var reply = MeasureWire.ReadReply(MeasureWire.Reply(request, MeasureResult.Failed(error)), request);
                Assert.Equal(error.Code, reply.Failure);
                Assert.Equal(error.Detail, reply.Error);
                Assert.False(reply.EmptyMiss);
            }
        }

        [Fact]
        public void MeasurementCaptionsCoverEveryFailureAndAction()
        {
            var captions = new Dictionary<MeasureFailure, string>
            {
                [MeasureFailure.Access] = "Admin access required.",
                [MeasureFailure.Unavailable] = "Measurement unavailable. Check the session.",
                [MeasureFailure.Busy] = "Measurement busy. Wait a moment.",
                [MeasureFailure.Timeout] = "No reply. Check your connection.",
                [MeasureFailure.Aim] = "No clear target. Aim at a grid.",
                [MeasureFailure.SizeLimit] = "Build too large. Select a smaller group.",
                [MeasureFailure.PartialTracking] = "Partly tracked build. Select an intact copy.",
                [MeasureFailure.Detached] = "Detached grid. Aim at the original section.",
                [MeasureFailure.ConvertedBase] = "Restore the base to a station first.",
                [MeasureFailure.ParentLost] = "Parent lost. Select it again.",
                [MeasureFailure.SameGroup] = "Pick a child outside the parent's group.",
                [MeasureFailure.StaticChild] = "Static build. Choose Ground.",
                [MeasureFailure.Support] = "Support unclear. Use Shift + RMB to choose placement.",
                [MeasureFailure.NoGravity] = "No gravity. Choose Fixed.",
                [MeasureFailure.Ground] = "Ground unavailable. Try Fixed.",
                [MeasureFailure.StaticGround] = "Ground unavailable. Check the planet and gravity.",
                [MeasureFailure.Clipboard] = "Copy failed. Measure again.",
                [MeasureFailure.WrongGrid] = "Different grid. Aim at the same one or release Shift."
            };
            var fallback = new Dictionary<MeasureAction, string>
            {
                [MeasureAction.From] = "Can't select this grid. Try /sy measure parent for details.",
                [MeasureAction.Auto] = "Can't measure this grid. Try /sy measure for details.",
                [MeasureAction.Fixed] = "Can't measure this grid. Try /sy measure fixed for details.",
                [MeasureAction.Ground] = "Can't measure this grid. Try /sy measure ground for details.",
                [MeasureAction.Clear] = "Can't measure this grid. Try /sy measure for details."
            };
            foreach (MeasureFailure code in Enum.GetValues(typeof(MeasureFailure)))
            {
                if (code == MeasureFailure.None) continue;
                foreach (MeasureAction action in Enum.GetValues(typeof(MeasureAction)))
                    Assert.Equal(code == MeasureFailure.Other ? fallback[action] : captions[code],
                        MeasureError.Caption(code, action));
            }
        }

        private static MeasureError CatalogueError(string name, params object[] args) =>
            (MeasureError)typeof(MeasureError).GetMethod(name, Catalogue).Invoke(null, args);

        [Fact]
        public void SelectionFailuresDistinguishWatchLossAndAccessLoss()
        {
            Assert.Equal(MeasureFailure.Access, CatalogueError("SelectionLost", false).Code);
            Assert.Equal(MeasureFailure.ParentLost, CatalogueError("SelectionLost", true).Code);
            var cause = CatalogueError("Detached", "ScrapyardExample/Outpost");
            Assert.Equal(MeasureFailure.Detached, cause.Code);
            var lost = CatalogueError("ParentLost", cause, false);
            Assert.Equal(MeasureFailure.ParentLost, lost.Code);
            Assert.Equal(cause.Detail + " Select the parent with /sy measure parent.", lost.Detail);
            var ended = CatalogueError("ParentLost", cause, true);
            Assert.Equal(MeasureFailure.ParentLost, ended.Code);
            Assert.StartsWith("Tracking ended.", ended.Detail);
            Assert.EndsWith("Select the parent with /sy measure parent.", ended.Detail);
            Assert.Equal(MeasureFailure.Other, CatalogueError("BlockCount", true, null).Code);
            Assert.Equal(MeasureFailure.SizeLimit, CatalogueError("BlockCount", false, 1L).Code);
        }

        [Theory]
        [InlineData(true, true, MeasureFailure.StaticGround, false)]
        [InlineData(true, false, MeasureFailure.StaticGround, false)]
        [InlineData(false, true, MeasureFailure.Ground, true)]
        [InlineData(false, false, MeasureFailure.Ground, false)]
        public void GroundAdviceRespectsStaticChildren(bool requiresGround, bool terrain, MeasureFailure code, bool offerFixed)
        {
            var error = CatalogueError("Ground", "Projection failed.", requiresGround, terrain);
            Assert.Equal(code, error.Code);
            Assert.Contains("Projection failed.", error.Detail);
            Assert.Equal(offerFixed, error.Detail.Contains("/sy measure fixed"));
        }

        [Fact]
        public void SupportAdviceDistinguishesMissingGravityFromUncertainContacts()
        {
            Assert.Equal(MeasureFailure.Support, CatalogueError("SupportPoint", "Invalid point.").Code);
            var survey = new Support { Failure = "Unclear.", Floor = 2, Terrain = 3, Samples = 7 };
            var mixed = CatalogueError("UncertainSupport", survey);
            Assert.Equal(MeasureFailure.Support, mixed.Code);
            Assert.Contains("Contacts on grids 2, on terrain 3 (7 samples).", mixed.Detail);
            Assert.Contains("On a deck use /sy measure fixed. On terrain use /sy measure ground.", mixed.Detail);
            survey.NoGravity = true;
            var noGravity = CatalogueError("UncertainSupport", survey);
            Assert.Equal(MeasureFailure.NoGravity, noGravity.Code);
            Assert.Equal("Could not choose placement. Unclear. Use /sy measure fixed.", noGravity.Detail);
        }
    }
}
