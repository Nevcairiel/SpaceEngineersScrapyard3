using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Directing;
using Scrapyard.Engine.Planning;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Settings;
using Scrapyard.UnitTests.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    public sealed partial class GroundDeliveryTests : SelectionTestBase
    {
        private GroundService _serviceGround;
        private GroundServer _host;
        private GroundClient _ground;
        private Guest _guest;
        private GroundDraft Draft => _ground.Draft;
        private readonly List<byte[]> _text = new();
        private CommandChat _input;
        private bool _direct, _replyFails;
        private int _refs;
        private Action _onAccess, _duringFocus;
        private FakeTerrain _terrain = new FlatTerrain(10);
        private Vector3D _planetCentre = new Vector3D(0, -60000, 0);

        private void Start(bool direct = false, SelectionService service = null)
        {
            StartDelivery(direct, service, cancelGround: () => _ground.CancelCopy());
            _direct = direct;
            _world.Parent = _world.Target;
            _world.Parent.Grids[0].Data.Static = _world.Parent.Grids[0].Data.Large = true;
            var planet = new PlanetGround { Id = 91, Centre = _planetCentre, Terrain = _terrain };
            _serviceGround = new GroundService(service ?? _service, _ => planet, new WorldSettings(), _world.Access.Connected)
            {
                Fault = ex => throw ex
            };
            _host = new GroundServer(_serviceGround, _server, _world.Access, _ => _world.Peer,
                _ => !_world.Denied, _ => ++_refs == 1, (id, data) =>
                {
                    Assert.Equal(9UL, id);
                    _answers.Add(data);
                    return !_replyFails;
                }, ex => throw ex);
            _focus = new ToolFocus { Body = new object(), Item = new object(), Visible = true };
            _guest = new Guest(_world);
            _ground = new GroundClient(_guest, direct ? _host.Local : null,
                () => direct ? throw new Exception("Host consulted peer") : Connection,
                () => direct ? _world.Player : _world.Visitor, () => { _onAccess?.Invoke(); return !_world.Denied; },
                () => { _pictures++; return _missing ? null : _ray; },
                bytes => { _sent.Add(bytes); return !_sendFails; }, _lines.Add,
                xml => { _beforeCopy?.Invoke(); if (_clipboardError) throw new Exception(); _copies.Add(xml); },
                () => { _reports.Cancel(); _client.CancelCopy(); }, () => _refs++, () =>
                {
                    var callback = _duringFocus;
                    _duringFocus = null;
                    callback?.Invoke();
                    return _focus;
                });
            _host.Direct = _ground.Direct;
            _input = new CommandChat(bytes => { _text.Add(bytes); return true; }, (_, _) => { }, ex => throw ex);
            _input.BindAuthoring(_ground, _client, _reports);
            _ground.Update();
        }

        private void Enter(string tail = "")
        {
            bool broadcast = true;
            _input.Entered("/sy ground" + tail, ref broadcast);
            Assert.False(broadcast);
        }

        private void Tick(int count = 1)
        {
            for (int i = 0; i < count; i++)
            {
                int reads = _world.Reads;
                _ground.Update();
                _host.Update();
                Assert.InRange(_world.Reads - reads, 0, 1);
                _server.Update();
            }
        }

        private byte[] AnswerGround()
        {
            int before = _answers.Count;
            if (!_direct) _host.Receive(9, false, 7, _sent.Last());
            Tick(16);
            return _direct ? null : Assert.Single(_answers.Skip(before));
        }

        private void DeliverGround()
        {
            var bytes = AnswerGround();
            if (!_direct) _ground.Receive(bytes, true);
            Assert.False(Draft.Pending);
        }

        private void Inspect(bool direct = false)
        {
            Start(direct);
            Enter(" -1.50");
            Assert.Equal(0, _world.Reads);
            DeliverGround();
            Assert.True(Draft.Visible && Draft.Local, string.Join(" / ", _lines));
            Assert.Equal(-1.5f, Draft.View.Offset);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ToolAdjustsTypedTrialWithoutMessagesAndChatCopiesIt(bool direct)
        {
            Inspect(direct);
            int sent = _sent.Count, casts = _world.Casts, calls = _terrain.Calls;
            WheelInput(2);
            Assert.Equal(-1, Draft.View.Offset);
            Assert.Equal(sent, _sent.Count);
            Assert.Equal(casts, _world.Casts);
            Assert.Equal(calls, _terrain.Calls);
            _missing = true;
            Enter(" copy");
            Assert.Empty(_copies);
            DeliverGround();
            Assert.Equal("GroundOffset=\"-1\"", Assert.Single(_copies));
            Assert.Equal("GroundOffset=\"-1\". Sent to clipboard. Paste to verify.", _lines.Last());
            Enter(" clear");
            Assert.Null(Draft.View);
            Assert.Equal(1, _pictures);
            if (direct) Assert.Empty(_sent);
        }

        [Theory]
        [InlineData(" 1,5")]
        [InlineData(" -1.23456789012345")]
        [InlineData(" copy x")]
        [InlineData(" \"unterminated")]
        [InlineData(" NaN")]
        [InlineData(" clear 0")]
        public void BadSyntaxWithdrawsCopyWithoutSendingText(string bad)
        {
            Inspect();
            Enter(" copy");
            var bytes = AnswerGround();
            Enter(bad);
            Assert.Empty(_text);
            Assert.Contains("/sy", _lines.Last());
            _ground.Receive(bytes, true);
            Assert.Empty(_copies);
            Assert.True(Draft.NeedsRefresh);
            Assert.Equal(GroundAction.Cancel, GroundWire.Read(_sent.Last(), Connection).Request.Action);
        }

        [Theory]
        [InlineData("body")]
        [InlineData("item")]
        [InlineData("hidden")]
        [InlineData("typing")]
        [InlineData("access")]
        [InlineData("visitor")]
        [InlineData("disconnect")]
        [InlineData("cancel")]
        [InlineData("timeout")]
        [InlineData("clear")]
        [InlineData("unload")]
        public void LateToolSuccessCannotWrite(string lost)
        {
            Inspect();
            GroundClick(Left);
            var bytes = AnswerGround();
            switch (lost)
            {
                case "body": _focus.Body = new object(); break;
                case "item": _focus.Item = new object(); break;
                case "hidden": _focus.Visible = false; break;
                case "typing": _focus.Typing = true; break;
                case "access": _world.Denied = true; break;
                case "visitor": _world.Visitor = new object(); break;
                case "disconnect": _world.Peer = new ReportPeer(Guid.NewGuid()); break;
                case "cancel": _ground.CancelCopy(); break;
                case "timeout": Tick(600); break;
                case "clear": Enter(" clear"); break;
                case "unload": _ground.Unload(); break;
            }
            _ground.Receive(bytes, true);
            Assert.Empty(_copies);
            Assert.False(Draft.Pending);
            if (lost is "access" or "visitor" or "disconnect" or "clear" or "unload")
            {
                Assert.Null(Draft.View);
                Assert.All(_world.Bindings, binding => Assert.False(binding.Current));
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CancellationInsideFinalAccessCheckWithdrawsWriteAndFeedback(bool clear)
        {
            Inspect();
            Enter(" copy");
            var bytes = AnswerGround();
            int reached = 0;
            _onAccess = () =>
            {
                if (Draft.Decision != GroundDecision.Verified) return;
                _onAccess = null;
                reached++;
                if (clear) Enter(" clear");
                else _ground.CancelCopy();
            };
            _ground.Receive(bytes, true);
            Assert.Equal(1, reached);
            Assert.Empty(_copies);
            Assert.DoesNotContain(_lines, line => line.Contains(ReportClient.Sent));
        }

        [Theory]
        [InlineData(SelectionLoss.Closed)]
        [InlineData(SelectionLoss.Access)]
        [InlineData(SelectionLoss.Moved)]
        public void LossDuringFinalAccessCheckCannotPresentRetiredSnapshot(SelectionLoss cause)
        {
            Inspect();
            Enter(" copy");
            var bytes = AnswerGround();
            int reached = 0;
            _onAccess = () =>
            {
                if (Draft.Decision != GroundDecision.Verified) return;
                _onAccess = null;
                reached++;
                var view = Draft.View;
                _ground.Receive(GroundWire.Lost(Connection, view.Trial, view.Revision, cause), true);
            };
            _ground.Receive(bytes, true);
            Assert.Equal(1, reached);
            Assert.Empty(_copies);
            Assert.False(Draft.Visible);
            Assert.DoesNotContain(_lines, line => line.Contains(ReportClient.Sent));
        }

        [Fact]
        public void ClipboardPermissionIsConsumedBeforeReentryAndFailure()
        {
            Inspect();
            Enter(" copy");
            var first = AnswerGround();
            int writes = 0;
            _beforeCopy = () => { writes++; _ground.Receive(first, true); };
            _clipboardError = true;
            _ground.Receive(first, true);
            _ground.Receive(first, true);
            Assert.Equal(1, writes);
            Assert.Contains("Clipboard failed", _lines.Last());
            Assert.Empty(_copies);
            _clipboardError = false;
            Enter(" copy");
            DeliverGround();
            Assert.Equal(2, writes);
            Assert.Equal("GroundOffset=\"-1.5\"", Assert.Single(_copies));
            Assert.Equal("GroundOffset=\"-1.5\". Sent to clipboard. Paste to verify.", _lines.Last());
        }

        [Fact]
        public void LostCopyAcknowledgementResynchronisesWithoutWriting()
        {
            Inspect();
            Enter(" copy");
            var old = AnswerGround();
            _ground.Cancel();
            Enter(" copy");
            var current = AnswerGround();
            var ticket = GroundWire.Read(_sent.Last(), Connection);
            Assert.Equal(GroundAction.Refresh, ticket.Request.Action);
            Assert.Equal(GroundStatus.Stale, GroundWire.ReadReply(current, ticket).Status);
            _ground.Receive(current, true);
            _ground.Receive(old, true);
            Assert.Contains("Changed", _lines.Last());
            Assert.Empty(_copies);
            Enter(" copy");
            DeliverGround();
            Assert.Single(_copies);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        public void DemotionDuringFirstInspectionRetiresTicket(int ticks)
        {
            Start();
            Enter();
            _host.Receive(9, false, 7, _sent.Single());
            Tick(ticks);
            _world.Denied = true;
            _host.Update();
            _world.Denied = false;
            var denied = Assert.Single(_answers);
            Assert.Equal(GroundStatus.Denied, GroundWire.ReadReply(denied, GroundWire.Read(_sent.Single(), Connection)).Status);
            _ground.Receive(denied, true);
            Assert.False(Draft.Pending);
            Assert.Null(Draft.View);
            Assert.Equal(0, _serviceGround.Waiting);
            Assert.All(_world.Watches, w => Assert.False(w.Current));
        }

        [Fact]
        public void SenderDirectionSessionAndNumberFencePicks()
        {
            Start();
            Enter();
            var packet = _sent.Single();
            _host.Receive(0, false, 7, packet);
            _host.Receive(7, false, 7, packet);
            _host.Receive(9, true, 7, packet);
            _world.Peer = new ReportPeer(Guid.NewGuid());
            _host.Receive(9, false, 7, packet);
            Tick();
            Assert.Equal(0, _world.Reads);
            Enter();
            var request = _sent.Last();
            _host.Receive(9, false, 7, request);
            _host.Receive(9, false, 7, request);
            Assert.Equal(0, _world.Reads);
            Tick(18);
            var bytes = Assert.Single(_answers);
            _host.Receive(9, false, 7, request);
            Tick();
            Assert.Single(_answers);
            _ground.Receive(bytes, false);
            Assert.True(Draft.Pending);
            _ground.Receive(bytes, true);
            Assert.True(Draft.Visible);
        }

        [Fact]
        public void FailureToSendRestoresInputAndUnreplicatedGridCannotBind()
        {
            Start();
            _sendFails = true;
            Enter();
            Assert.False(Draft.Pending);
            _sendFails = false;
            Enter();
            var bytes = AnswerGround();
            _world.MissingBody = true;
            _ground.Receive(bytes, true);
            Assert.False(Draft.Visible);
            _world.MissingBody = false;
            _ground.Receive(bytes, true);
            Assert.False(Draft.Visible);
            Enter();
            DeliverGround();
            Assert.True(Draft.Visible);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ServerModeKeepsFitAndRechecksAbsoluteValue(bool direct)
        {
            _world.Target = GroundWireTests.PacketGroup(64, 128);
            Start(direct);
            Enter(" -0.5");
            DeliverGround();
            Assert.True(Draft.Visible);
            Assert.False(Draft.Local);
            Assert.False(Draft.NeedsRefresh);
            var calls = _terrain.Calls;
            GroundClick(new ToolButtons { Left = true, NewLeft = true, Shift = true });
            Assert.True(Draft.Pending);
            DeliverGround();
            Assert.Equal(calls, _terrain.Calls);
            Assert.True(Draft.Snapshot.Reused);
            Assert.Equal(-0.25f, Draft.View.Offset);
            Enter(" copy");
            DeliverGround();
            Assert.True(_terrain.Calls > calls);
            Assert.Equal("GroundOffset=\"-0.25\"", Assert.Single(_copies));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void NewReportOrPinWithdrawsGroundCopy(bool report)
        {
            Inspect();
            Enter(" copy");
            var held = AnswerGround();
            if (report)
            {
                bool broadcast = true;
                _input.Entered("/sy errors", ref broadcast);
                Assert.False(broadcast);
            }
            else
            {
                // Starting a child pick cancels all older clipboard producers.
                Type("measure");
            }
            _ground.Receive(held, true);
            Assert.Empty(_copies);
            Assert.True(Draft.NeedsRefresh);
        }

        [Fact]
        public void GroundCopyRetiresOldReportBeforeLateDelivery()
        {
            Inspect();
            Type("content");
            var report = ReportWire.Read(_reportData.Last(), Connection);
            Enter(" copy");
            _reports.Receive(ReportWire.Part(report, new byte[] { 65 }, 0), true);
            Assert.Empty(_copies);
            DeliverGround();
            Assert.Equal("GroundOffset=\"-1.5\"", Assert.Single(_copies));
        }

        [Fact]
        public void MovedNoticeOvertakingInspectFencesTheUndeliveredTrial()
        {
            Start();
            Enter();
            var bytes = AnswerGround();
            _world.Parent.Grids[0].World.Translation += Vector3D.Right;
            Tick();
            Assert.Equal(2, _answers.Count);
            var notice = _answers.Last();
            Assert.True(GroundWire.ReadLoss(notice, Connection, out _, out _, out var cause));
            Assert.Equal(SelectionLoss.Moved, cause);
            // The late snapshot would bind again if the client ignored the
            // server notice. Remove position as an independent reason to fail.
            _world.Parent.Grids[0].World.Translation -= Vector3D.Right;
            _ground.Receive(notice, true);
            _ground.Receive(bytes, true);
            Assert.Null(Draft.View);
            Assert.False(Draft.Pending);
            Assert.Empty(_copies);
        }

        [Fact]
        public void CancelBeforeFirstUpdatePreventsPickEvenIfPacketsReorder()
        {
            Start();
            Enter();
            var inspect = Assert.Single(_sent);
            _ground.Cancel();
            _host.Receive(9, false, 7, _sent.Last());
            _host.Receive(9, false, 7, inspect);
            Tick(20);
            Assert.Equal(0, _world.Reads);
            Assert.Empty(_world.Watches);
            Assert.Empty(_answers);
        }

        [Fact]
        public void NewHostCopyInsideClipboardCannotRepeatOldPermission()
        {
            Inspect(true);
            _beforeCopy = () => { _beforeCopy = null; Enter(" copy"); };
            Enter(" copy");
            Tick(20);
            Assert.Equal(2, _copies.Count);
            Assert.False(Draft.Pending);
        }

        [Fact]
        public void InvalidCorrelatedAnswerRetiresPermissionBeforeValidDuplicate()
        {
            Inspect();
            Enter(" copy");
            var bytes = AnswerGround();
            _ground.Receive(bytes.Concat(new byte[] { 1 }).ToArray(), true);
            _ground.Receive(bytes, true);
            Assert.True(Draft.NeedsRefresh);
            Assert.Empty(_copies);
            Assert.False(Draft.Pending);
        }

        [Fact]
        public void FailedServerDeliveryDropsWatchAndNoLongerOffersCopy()
        {
            Start();
            Enter();
            _replyFails = true;
            AnswerGround();
            Assert.False(Assert.Single(_world.Watches).Current);
            Assert.Equal(0, _serviceGround.Waiting);
        }

        [Fact]
        public void CompetingHostAndGuestUseOnlyOneFullReadPerTick()
        {
            Start();
            Enter();
            _host.Receive(9, false, 7, _sent.Single());
            var local = new GroundTicket(Guid.Empty, Guid.NewGuid(), new GroundRequest { Ray = _ray, Number = 1 });
            GroundReply answer = null;
            _host.Direct = b => answer = GroundWire.ReadReply(b, local);
            Assert.True(_host.Local(local));
            Assert.Equal(0, _world.Reads);
            Tick(10);
            Assert.Equal(GroundStatus.Busy, answer.Status);
            _ground.Receive(Assert.Single(_answers), true);
            Assert.True(Draft.Visible);
            _host.Unload();
            _ground.Unload();
            Assert.All(_world.Bindings.Concat(_world.Watches), b => Assert.False(b.Current));
        }

        private LiveGrid SelectedWheel(bool direct)
        {
            Start(direct);
            _world.Parent.Grids[0].Data.Static = false;
            var wheel = SupportTests.Grid(2, 1).Grids[0];
            var block = Assert.Single(wheel.Data.Blocks);
            block.Type = "Wheel";
            wheel.Wheels.Add(block.Min);
            wheel.World = MatrixD.CreateTranslation(2, 0, 2);
            _world.Parent.Grids.Add(wheel);
            _world.Parent.Hit = wheel.Id;
            _world.Floors[999] = new GroundBody { World = MatrixD.Identity };
            return wheel;
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void FailedWheelSurveyPreservesTerrainAndVerifiedCopy(bool direct)
        {
            SelectedWheel(direct);
            int faults = 0;
            _serviceGround.Fault = ex => faults++;
            _world.OnDown = () => throw new InvalidOperationException("Wheel survey unavailable.");
            Enter(" 0.25");
            DeliverGround();
            Assert.Equal(1, faults);
            Assert.True(Draft.Visible, string.Join(" / ", _lines));
            Assert.True(Draft.Snapshot.Wheels.Incomplete);
            Assert.Equal(1, Draft.Snapshot.Wheels.Total);
            Assert.Empty(Draft.Snapshot.Wheels.Readings);
            Assert.Null(Draft.Marker(0));
            Enter(" copy");
            DeliverGround();
            Assert.Equal(2, faults);
            Assert.Equal("GroundOffset=\"0.25\"", Assert.Single(_copies));
        }

        [Theory]
        [InlineData(0.25, false)]
        [InlineData(0.015, true)]
        public void FirstBindingChecksReportedHubEvenInsideChassis(double drift, bool valid)
        {
            var wheel = SelectedWheel(false);
            Enter(" 0.25");
            var bytes = AnswerGround();
            var decoded = GroundWire.ReadReply(bytes, GroundWire.Read(_sent.Last(), Connection));
            Assert.NotNull(Assert.Single(decoded.Wheels.Readings).Hit);
            var server = wheel.World;
            wheel.World.Translation += Vector3D.Up * drift;
            _ground.Receive(bytes, true);
            Assert.Equal(valid, Draft.Visible);
            Enter(" copy");
            if (!valid)
            {
                Assert.False(Draft.Pending);
                Assert.Single(_sent);
                Assert.Empty(_copies);
                return;
            }
            // The server and guest each see their own fixed hub. A verified
            // copy must not reset the guest's original motion tolerance.
            wheel.World = server;
            _host.Receive(9, false, 7, _sent.Last());
            for (int i = 0; i < 16; i++) _host.Update();
            wheel.World.Translation += Vector3D.Up * drift;
            _ground.Receive(_answers.Last(), true);
            Assert.Equal("GroundOffset=\"0.25\"", Assert.Single(_copies));
            wheel.World.Translation += Vector3D.Up * 0.021;
            _ground.Update();
            Assert.False(Draft.Visible);
        }

        [Fact]
        public void ReturningToSameOffsetDoesNotAuthorizeEarlierCopy()
        {
            Inspect();
            Enter(" copy");
            var earlier = AnswerGround();
            _ground.Cancel();
            Enter(" copy");
            DeliverGround();
            float original = Draft.View.Offset;
            WheelInput(1);
            Assert.NotEqual(original, Draft.View.Offset);
            WheelInput(-1);
            Assert.Equal(original, Draft.View.Offset);
            _ground.Receive(earlier, true);
            Assert.Empty(_copies);
            Enter(" copy");
            DeliverGround();
            Assert.Single(_copies);
        }

        [Fact]
        public void ReplacementPeerCannotInheritPendingSelection()
        {
            Start();
            Enter();
            _host.Receive(9, false, 7, _sent.Single());
            Tick();
            Assert.Equal(1, _serviceGround.Waiting);
            _world.Peer = new ReportPeer(Guid.NewGuid());
            Tick(10);
            Assert.All(_world.Watches, w => Assert.False(w.Current));
            Assert.Empty(_answers);
            Assert.False(Draft.Pending);
            Enter();
            DeliverGround();
            Assert.True(Draft.Visible);
        }

        [Fact]
        public void ClearOvertakesQueuedCopyAndLeavesNoWatch()
        {
            Inspect();
            Enter(" copy");
            foreach (var b in _sent.Skip(1)) _host.Receive(9, false, 7, b);
            int before = _sent.Count;
            Enter(" clear");
            foreach (var b in _sent.Skip(before).Reverse()) _host.Receive(9, false, 7, b);
            Tick(16);
            Assert.False(Draft.Pending);
            Assert.Null(Draft.View);
            Assert.Empty(_copies);
            Assert.All(_world.Watches.Concat(_world.Bindings), w => Assert.False(w.Current));
        }

        [Fact]
        public void InvalidUnrelatedCommandWithdrawsGroundCopyBeforeTextDelivery()
        {
            Inspect();
            Enter(" copy");
            var bytes = AnswerGround();
            bool broadcast = true;
            _input.Entered("/sy debug maybe", ref broadcast);
            Assert.False(broadcast);
            Assert.Single(_text);
            Assert.False(Draft.Pending);
            Assert.True(Draft.NeedsRefresh);
            _ground.Receive(bytes, true);
            Assert.Empty(_copies);
        }

        [Fact]
        public void VerifiedCopyRetainsTheOriginalGuestMotionAnchor()
        {
            var wheel = SelectedWheel(false);
            Enter(" 0.25");
            DeliverGround();
            Enter(" copy");
            var bytes = AnswerGround();
            // The guest moves 15 mm before delivery, then a further 10 mm.
            // Only the original anchor sees the full 25 mm.
            wheel.World.Translation += Vector3D.Up * 0.015;
            _ground.Receive(bytes, true);
            Assert.Single(_copies);
            Assert.True(Draft.Visible);
            wheel.World.Translation += Vector3D.Up * 0.010;
            _ground.Update();
            Assert.False(Draft.Visible);
            Assert.True(Draft.NeedsRefresh);
        }

        [Fact]
        public void DirectHostSharesPickWindowInBothDirections()
        {
            Start(true);
            Enter();
            Type("measure parent");
            Assert.Contains("Measurement busy", Assert.Single(_lines));
            Assert.Equal(0, _world.Reads);
            Tick(MeasureServer.PickWindow);
            Assert.True(Draft.Visible);
            Type("measure parent");
            Assert.NotNull(_client.From);
            int reads = _world.Reads;
            Enter();
            Assert.Contains("Ground busy", _lines.Last());
            Assert.False(Draft.Pending);
            Assert.Equal(reads, _world.Reads);
            Tick(MeasureServer.PickWindow);
            Enter();
            Assert.True(Draft.Pending);
        }

        private GroundTicket GuestPick(long number) => new(Connection, Guid.NewGuid(),
            new GroundRequest { Action = GroundAction.Inspect, Number = number, Ray = _ray });

        [Fact]
        public void NonAdminReceivesOnlyOneRefusalForTheSession()
        {
            Start();
            _world.Denied = true;
            var first = GuestPick(1);
            _host.Receive(9, false, 7, GroundWire.Request(first));
            for (int i = 2; i <= 5; i++)
            {
                Tick(MeasureServer.PickWindow);
                _host.Receive(9, false, 7, GroundWire.Request(GuestPick(i)));
            }
            Assert.Equal(GroundStatus.Denied, GroundWire.ReadReply(Assert.Single(_answers), first).Status);
            Assert.Equal(0, _world.Reads);
            Assert.Empty(_world.Watches);
        }

        [Fact]
        public void ClosedAfterMovedStillRetiresTheSameTrial()
        {
            Inspect();
            var view = Draft.View;
            _answers.Clear();
            _world.Parent.Grids[0].World.Translation += Vector3D.Right;
            _host.Update();
            var watch = Assert.Single(_world.Watches);
            watch.Current = false;
            watch.Cause = SelectionLoss.Closed;
            _host.Update();
            Assert.Equal(2, _answers.Count);
            for (int i = 0; i < _answers.Count; i++)
            {
                Assert.True(GroundWire.ReadLoss(_answers[i], Connection, out var trial, out var revision, out var cause));
                Assert.Equal(view.Trial, trial);
                Assert.Equal(view.Revision, revision);
                Assert.Equal(i == 0 ? SelectionLoss.Moved : SelectionLoss.Closed, cause);
                _ground.Receive(_answers[i], true);
            }
            Assert.Null(Draft.View);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void MalformedFitRetiresPendingTicketImmediately(bool direct)
        {
            _world.Target = GroundWireTests.PacketGroup(9, 1);
            Start(direct);
            if (direct) _host.Direct = b => _ground.Direct(GroundWireTests.ShortenChecks(b, 7));
            Enter(" -0.5");
            var bytes = AnswerGround();
            if (!direct) _ground.Receive(GroundWireTests.ShortenChecks(bytes, 7), true);
            Assert.False(Draft.Pending);
            Assert.Null(Draft.View);
            Assert.Contains("Invalid Ground response", Assert.Single(_lines));
            Assert.Empty(_copies);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ExcessPicksShareOneBusyReplyPerWindowWithMeasure(bool groundFirst)
        {
            Start();
            _host.Receive(9, false, 7, GroundWire.Request(GuestPick(1)));
            void Measure()
            {
                Type("measure parent");
                _server.Receive(9, false, 7, _sent.Last());
            }
            if (!groundFirst) Measure();
            for (int i = 2; i <= 201; i++)
                _host.Receive(9, false, 7, GroundWire.Request(GuestPick(i)));
            if (groundFirst) Measure();
            Assert.Equal(groundFirst, GroundWire.Family(Assert.Single(_answers)));
            Assert.Equal(0, _world.Reads);
            Tick(MeasureServer.PickWindow);
            _answers.Clear();
            _host.Receive(9, false, 7, GroundWire.Request(GuestPick(202)));
            var extra = GuestPick(203);
            _host.Receive(9, false, 7, GroundWire.Request(extra));
            Assert.Equal(GroundStatus.Busy, GroundWire.ReadReply(Assert.Single(_answers), extra).Status);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, false)]
        [InlineData(false, true)]
        public void InterruptedTypedCopyReportsMovementOnce(bool direct, bool serverFirst)
        {
            Inspect(direct);
            _lines.Clear();
            _answers.Clear();
            Enter(" copy");
            if (!direct) _host.Receive(9, false, 7, _sent.Last());
            Tick();
            _world.Parent.Grids[0].World.Translation += Vector3D.Right;
            if (!serverFirst) _ground.Update();
            _host.Update();
            foreach (var bytes in _answers) _ground.Receive(bytes, true);
            _ground.Update();
            Assert.False(Draft.Pending);
            Assert.True(Draft.NeedsRefresh);
            Assert.Empty(_copies);
            Assert.Contains("moved", Assert.Single(_lines));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void MandatoryPacketOverflowReleasesTheServerWatch(bool direct)
        {
            _world.Target = GroundWireTests.PacketGroup(64, 128, 8);
            Start(direct);
            var complete = _serviceGround.Completed;
            _serviceGround.Completed = (id, reply) =>
            {
                GroundWireTests.Surfaces(reply, 3);
                complete(id, reply);
            };
            Enter(" -0.5");
            DeliverGround();
            Assert.Contains("packet limit", Assert.Single(_lines));
            Assert.Null(Draft.View);
            Assert.Empty(_copies);
            Assert.Equal(1, Assert.Single(_world.Watches).Stops);
            Assert.Equal(0, _serviceGround.Waiting);
        }

        [Fact]
        public void SharedGuestPickWindowKeepsMeasureAndGroundSeparate()
        {
            Start();
            Enter();
            _host.Receive(9, false, 7, _sent.Single());
            Type("measure parent");
            _server.Receive(9, false, 7, _sent.Last());
            Assert.Equal(0, _server.Waiting);
            Assert.Single(_answers);
            Tick(16);
            _ground.Receive(_answers.Last(), true);
            Assert.True(Draft.Visible);
            Type("measure parent");
            _server.Receive(9, false, 7, _sent.Last());
            Assert.Equal(1, _server.Waiting);
            Enter();
            _host.Receive(9, false, 7, _sent.Last());
            Assert.Equal(GroundStatus.Busy, GroundWire.ReadReply(_answers.Last(), GroundWire.Read(_sent.Last(), Connection)).Status);
        }
    }
}
