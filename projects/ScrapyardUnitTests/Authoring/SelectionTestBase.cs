using System;
using System.Collections.Generic;
using System.Linq;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Content;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Engine.Hud;
using Scrapyard.Engine.Prefabs;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Tracking;
using Scrapyard.UnitTests.Prefabs;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    /// <summary>
    /// What the selection, measurement and handheld tests share: a selection world the test
    /// sets up, the selection service over it, the measure server, client, report client and
    /// chat wired to each other, the handheld tool, and the structures and groups they measure.
    /// </summary>
    public abstract class SelectionTestBase
    {
        // --- the selection world -----------------------------------------------------------------

        protected class Watch : IParentWatch
        {
            public bool Current { get; set; } = true;
            public SelectionLoss Cause { get; set; } = SelectionLoss.Membership;
            public int Stops;
            public void Stop() { Current = false; Stops++; }
        }

        protected sealed class World : ISelectionWorld
        {
            public ulong Host = 7;
            public bool Online, Denied, NoMap, WatchFails;
            public object Player = new object(), Visitor = new object();
            public int Peers, Casts, Reads, Gravity;
            public ReportPeer Peer;
            public readonly SelectionAccess Access;
            public readonly List<Watch> Watches = new List<Watch>();
            public LiveGroup Target = SupportTests.Grid(1);
            public LiveGroup Parent = SupportTests.Grid(1);
            public Vector3D DownAxis = Vector3D.Down;
            public Vector3D GravityPoint, MapFrom, MapTo;
            public Vector3D? Centre;
            public SurfaceKind SupportType = SurfaceKind.Grid;
            public bool OverlappingDeck, Overhang;
            public double Gap, DeckEdge = double.PositiveInfinity;
            public double? OuterGap;
            public World(SelectionAccess access = null)
            {
                Access = access ?? new SelectionAccess(() => Host, () => Online, id => id == 7 ? Player : Visitor,
                    id => !Denied, id => { Peers++; return Peer; });
            }
            public bool Allowed(SelectionOwner owner) => Access.Current(owner);
            public bool MissingBody;
            public Action OnBodyRead;
            public Func<Vector3D, long> Underside;
            public readonly List<Watch> Bindings = new();
            public readonly Dictionary<long, GroundBody> Floors = new();
            public bool Exists(long id) => Parent?.Contains(id) == true;
            public IParentWatch Bind(LivePiece identity)
            {
                if (Parent == null || Parent.Grids.Count != identity.Count ||
                    Parent.Grids.Where((grid, i) => grid.Id != identity.Member(i)).Any()) return null;
                var watch = new Watch();
                Bindings.Add(watch);
                return watch;
            }
            public bool Read(long id, Vector3I? wheel, out GroundBody body)
            {
                OnBodyRead?.Invoke();
                var member = Parent?.Grids.FirstOrDefault(x => x.Id == id);
                body = member == null ? default : GroundBody.From(member);
                if (member != null && !wheel.HasValue) body.LocalBox = GridBoxes.Of(member.Data, null);
                return !MissingBody && member != null && (!wheel.HasValue || body.Wheel == wheel);
            }
            public bool Support(SurfaceHit hit, out GroundBody body) => Floors.TryGetValue(hit.Id, out body);
            public Action OnDown;
            public Vector3D Down(Vector3D point)
            {
                OnDown?.Invoke();
                Gravity++;
                GravityPoint = point;
                return DownAxis;
            }
            public GroundMap Map(Vector3D parent, Vector3D child, long body)
            {
                MapFrom = parent;
                MapTo = child;
                return NoMap ? null : GroundMap.Current(Vector3D.Zero, Vector3D.Up, Centre);
            }
            public SupportArea Nearby(LiveGroup child, BoundingBoxD bounds, Vector3D down, SurfaceHit floor)
            {
                var area = new SupportArea();
                if (SupportType == SurfaceKind.Grid) area.Grids.Add(999);
                else area.Terrain.Add(999);
                if (Overhang) area.Terrain.Add(998);
                return area;
            }

            public void Cast(Vector3D start, Vector3D end, List<SurfaceHit> hits)
            {
                Casts++;
                bool own = start.Y < end.Y;
                if (!own && OverlappingDeck)
                {
                    double deck = (0.1501 - 0.114) / (start.Y - end.Y);
                    hits.Add(new SurfaceHit { Fraction = deck, Point = start + (end - start) * deck,
                        Id = 998, Kind = SurfaceKind.Grid, Normal = Vector3D.Up });
                }
                double gap = OverlappingDeck ? 0.085 : SupportType == SurfaceKind.Terrain ? 0.05 : 0;
                bool outer = start.X > DeckEdge;
                double f = own ? 0.6 : (0.1501 + gap + (outer ? OuterGap ?? Gap : Gap)) / (start.Y - end.Y);
                hits.Add(new SurfaceHit { Fraction = f, Point = start + (end - start) * f,
                    Id = own ? Underside?.Invoke(start) ?? Target.Hit : outer ? 998 : 999, Kind = own ? SurfaceKind.Grid : SupportType,
                    Normal = own ? Vector3D.Down : Vector3D.Up });
            }
            public MeasureError Pick(SelectionOwner owner, Vector3D start, Vector3D end, out LiveGroup group)
            {
                Reads++;
                group = Target;
                return group == null ? MeasureError.NoTarget : null;
            }
            public IParentWatch Watch(LiveGroup group)
            {
                var watch = new Watch { Current = !WatchFails };
                Watches.Add(watch);
                return watch;
            }
            public MeasureError Refresh(IParentWatch watch, long hit, out LiveGroup group)
            {
                Reads++;
                group = Parent;
                return group == null ? MeasureError.GridGone : null;
            }
        }

        protected readonly World _world = new World();
        protected readonly ContentRegistry _content = new ContentRegistry(new ContentLog());
        protected readonly SelectionService _service;
        protected readonly SelectionOwner _local;
        protected readonly SelectionRay _ray = new SelectionRay(new Vector3D(15, 2, 0), Vector3D.Forward);

        protected SelectionTestBase()
        {
            _service = new SelectionService(_world, _content, new ClusterTable());
            _local = _world.Access.Local();
        }

        protected SelectionResult Select()
        {
            var result = _service.From(_local, _ray);
            Assert.Null(result.Failure);
            _world.Target = SupportTests.Grid(2);
            return result;
        }

        // --- the chat, the server and the client of a measurement --------------------------------

        protected MeasureServer _server;
        protected MeasureClient _client;
        protected ReportClient _reports;
        private CommandChat _chat;
        protected readonly List<byte[]> _sent = new List<byte[]>(), _answers = new List<byte[]>(), _reportData = new List<byte[]>();
        protected readonly List<string> _lines = new List<string>(), _copies = new List<string>(), _notifications = new List<string>();
        protected bool _missing, _clipboardError, _sendFails;
        private bool _refused;
        protected int _pictures;
        protected Action<MeasureResult> _changing;
        protected Action _beforeCopy, _duringAim;
        protected Guid Connection => _world.Peer.Key;

        protected void StartDelivery(bool local = false, SelectionService service = null, Action<Exception> fault = null,
            Action cancelGround = null)
        {
            _world.Online = true;
            _world.Peer = new ReportPeer(Guid.NewGuid());
            _server = new MeasureServer(service ?? _service, id => _world.Peer, id => !_world.Denied,
                id => !_refused && (_refused = true), _world.Access.Guest,
                (id, bytes) => { Assert.Equal(9UL, id); _answers.Add(bytes); return true; }, fault ?? (ex => throw ex));
            _reports = new ReportClient(data => { _reportData.Add(data); return true; }, () => !_world.Denied,
                _lines.Add, _copies.Add, _notifications.Add);
            _reports.Update(Connection);
            _client = new MeasureClient(local ? q =>
                {
                    var r = _server.Local(_world.Access.Local(), q);
                    _changing?.Invoke(r);
                    return r;
                } : null,
                () => local ? throw new Exception("host consulted registration") : Connection,
                () => local ? _world.Player : _world.Visitor, () => !_world.Denied,
                () => { _pictures++; _duringAim?.Invoke(); return _missing ? (SelectionRay?)null : _ray; },
                bytes => { _sent.Add(bytes); return !_sendFails; }, _lines.Add,
                xml => { _beforeCopy?.Invoke(); if (_clipboardError) throw new Exception(); _copies.Add(xml); },
                _notifications.Add, () => { cancelGround?.Invoke(); _reports.Cancel(); });
            if (local)
            {
                _server.LocalLoss = _client.Lost;
                _client.AfterLocal = _server.FlushLoss;
            }
            _chat = new CommandChat(_ => throw new Exception("text channel"), (_, line) => _lines.Add(line), ex => throw ex)
            {
                Measure = _client.Request, Copy = q => { _client.CancelCopy(); _reports.Request(q); }
            };
        }

        protected void Type(string text)
        {
            bool publicChat = true;
            _chat.Entered("/sy " + text, ref publicChat);
            Assert.False(publicChat);
        }

        protected byte[] ReplyTo(string text)
        {
            int before = _sent.Count;
            Type(text);
            Assert.Equal(before + 1, _sent.Count);
            int replies = _answers.Count;
            _server.Receive(9, false, 7, _sent.Last());
            for (int i = 0; i < 15; i++) _server.Update();
            Assert.Equal(replies + 1, _answers.Count);
            return _answers.Last();
        }

        protected void Deliver(string text) => _client.Receive(ReplyTo(text), true);

        // --- the handheld tool -------------------------------------------------------------------

        protected ToolControls _tool;
        protected ToolFocus _focus;
        private bool _direct;
        protected static readonly ToolButtons Left = new ToolButtons { Left = true, NewLeft = true };
        protected static readonly ToolButtons Right = new ToolButtons { Right = true, NewRight = true };

        protected void Equip(bool direct = true, int tools = 1, SelectionService service = null)
        {
            _direct = direct;
            StartDelivery(direct, service);
            _focus = new ToolFocus { Visible = true, Body = new object(), Item = new object() };
            _tool = new ToolControls(_client, () => _focus, tools > 1);
            _client.Update();
            _tool.Presented(true);
            _tool.Sample(default);
        }

        protected void Advance(int ticks)
        {
            while (ticks-- > 0) { _client.Update(); _server.Update(); }
        }

        protected void Press(ToolButtons buttons)
        {
            _tool.Sample(default);
            _tool.Sample(buttons);
            _client.Update();
        }

        protected byte[] Answer()
        {
            int before = _answers.Count;
            _server.Receive(9, false, 7, _sent.Last());
            _server.Update();
            Assert.True(_answers.Count > before);
            return _answers[before];
        }

        protected void Click() => Click(Left);

        protected void Click(ToolButtons buttons)
        {
            Press(buttons);
            if (!_direct) _client.Receive(Answer(), true);
            Advance(ToolControls.PickSpacing - 1);
        }

        protected void Parent()
        {
            Click();
            Assert.True(_tool.Child);
            Assert.NotNull(_client.From);
            _world.Target = SupportTests.Grid(2);
        }

        // --- structures, prefab groups and vehicles ----------------------------------------------

        protected StructureDef Register(string id, string prefab, string mod = "A", PrefabData data = null)
        {
            var def = new StructureDef { Id = id, Mod = mod, Prefab = prefab };
            data = data ?? new PrefabBuilder(prefab).Grid(false).Armor(0, 0, 0).Build();
            def.Piece = PieceMeasurer.Measure(data, def, null, null, new List<PieceProblem>());
            _content.Structures.Add(def.Key, def);
            return def;
        }

        protected readonly ClusterRecord _record = new ClusterRecord { Id = 1 };
        protected PieceMeasure _shed;
        protected ClusterTable _table;

        protected SelectionService Warehouse(bool twoVehicles = false, bool dynamic = false)
        {
            var builder = new PrefabBuilder("Shed").Grid(isStatic: !dynamic).Armor(0, 0, 0)
                .Grid().Armor(0, 0, 0).Armor(1, 0, 0);
            if (twoVehicles) builder.Grid().Armor(0, 0, 0).Armor(1, 0, 0);
            var def = new StructureDef { Mod = "T", Id = "Shed", Pivot = new Vector3(1, 0, -1) };
            _shed = def.Piece = PieceMeasurer.Measure(builder.Build(), def, null, null, new List<PieceProblem>());
            _content.Structures.Add(def.Key, def);
            for (int j = 0; j < _shed.Grids.Count; j++)
                _record.Grids.Add(new TrackedGrid { EntityId = 10 + j, Grid = j, Structure = def.Key, Ownable = j > 0 });
            _record.Grids.Add(new TrackedGrid { EntityId = 20, Piece = 1, Structure = "T/Truck", Ownable = true });
            var truck = new StructureDef { Mod = "T", Id = "Truck" };
            truck.Piece = PieceMeasurer.Measure(new PrefabBuilder("Truck").Grid().Armor(0, 0, 0).Armor(1, 0, 0).Build(),
                truck, null, null, new List<PieceProblem>());
            _content.Structures.Add(truck.Key, truck);
            _table = new ClusterTable(0, 2, new[] { _record }, new EndedCluster[0]);
            return new SelectionService(_world, _content, _table);
        }

        // Lets a structure of the warehouse lie in another pose. That one has no measure here: pieces are read as built.
        protected void Tips(string id, bool turned = true)
        {
            var def = _content.Structures["T/" + id];
            def.Poses.Add(new PoseDef { Number = 1, Weight = 1, Structure = def });
            if (turned) def.Poses.Add(new PoseDef { Number = 2, Weight = 1, Roll = 90 });
        }

        protected LiveGroup Member(long id)
        {
            var group = SupportTests.Grid(id);
            var grid = group.Grids[0];
            grid.Data.Large = true;
            grid.Data.Static = id == 10;
            grid.Name = id == 10 ? "Shed" : "Truck";
            grid.World = MatrixD.CreateTranslation((id - 10) * 5, 0, 0);
            return group;
        }

        protected static LiveGroup Vehicle(long id, PrefabData data, MatrixD chassis)
        {
            var group = new LiveGroup { Hit = id };
            var world = MatrixD.Invert(data.Grids[0].Saved) * chassis;
            foreach (var grid in data.Grids)
            {
                var member = new LiveGrid { Id = id++, Name = data.Name, World = grid.Saved * world };
                member.Data.Large = grid.Large;
                member.Data.Blocks.AddRange(grid.Blocks);
                foreach (var block in grid.Blocks)
                    if (block.Type == "Wheel") member.Wheels.Add(block.Min);
                group.Grids.Add(member);
            }
            return group;
        }

        // A client that does not have every grid of the world.
        protected sealed class Guest : IGroundReader
        {
            private readonly World _world;
            public readonly HashSet<long> Away = new();
            public Guest(World world) { _world = world; }
            public bool Exists(long id) => !Away.Contains(id) && _world.Exists(id);
            public IParentWatch Bind(LivePiece identity) =>
                Enumerable.Range(0, identity.Count).Any(i => Away.Contains(identity.Member(i))) ? null : _world.Bind(identity);
            public bool Read(long id, Vector3I? wheel, out GroundBody body)
            {
                body = default;
                return !Away.Contains(id) && _world.Read(id, wheel, out body);
            }
            public bool Support(SurfaceHit hit, out GroundBody body) => _world.Support(hit, out body);
        }

        // --- the measure view and panel ----------------------------------------------------------

        protected sealed class Binding : IPreviewBinding
        {
            public bool Live = true;
            public bool Changed { get; set; }
            public int Stops;
            public MatrixD World = MatrixD.Identity;
            public bool TryWorld(out MatrixD reference) { reference = World; return Live; }
            public bool Verify() => Live;
            public void Stop() { Live = false; Stops++; }
        }

        protected sealed class Canvas : IPreviewCanvas
        {
            public readonly List<(bool Child, PreviewLine Style, Vector3D A, Vector3D B)> Lines = new();
            public readonly List<(bool Child, string Text, Vector2 At)> Labels = new();
            public readonly List<Vector3D> Projected = new();
            public int Measures;
            public bool MissingFont, Fault;
            public Vector3D Point = Vector3D.Zero;
            public Vector3D Project(Vector3D world) { Projected.Add(world); return Point; }
            public Vector2 Measure(string text)
            {
                Measures++;
                return MissingFont ? Vector2.Zero : new Vector2(text.Length * 9, 17);
            }
            public void Text(bool child, string text, Vector2 position) => Labels.Add((child, text, position));
            public void Line(bool child, PreviewLine style, Vector3D start, Vector3D end)
            {
                if (Fault) throw new InvalidOperationException();
                Lines.Add((child, style, start, end));
            }
            public void Paint(MeasureView view, int hud = 1, int width = 1280)
            {
                Lines.Clear();
                Labels.Clear();
                Projected.Clear();
                view.Draw(this, hud, new Vector2(width, 720), new Vector2(33, 75),
                    new Vector3D(0, 0, 100), Vector3D.Forward);
            }
        }

        protected readonly Dictionary<long, Binding> _bound = new();
        protected int _attempts;
        protected long _missingId, _extra;
        protected IPreviewBinding Bind(MeasureRole role, out bool changed)
        {
            _attempts++;
            changed = role.Reference == _extra;
            if (changed || role.Reference == _missingId) return null;
            return _bound[role.Reference] = new Binding();
        }

        protected MeasureView Pair(string mode = "fixed")
        {
            StartDelivery();
            Deliver("measure parent");
            _world.Target = SupportTests.Grid(2);
            Deliver("measure " + mode);
            var view = new MeasureView(_client, Bind);
            view.Update(1);
            return view;
        }

        protected PanelLayout FitMeasurement(int width, int height, bool? child = null, Outlines outlines = default)
        {
            // Conservative 15 px average advance. The old full Rail Bridge sentence
            // exceeds the 472 px text budget even with the smaller game advances.
            float scale = height / 1080f;
            var panel = new PanelLayout(MeasurePanel.Rows, 0,
                (text, font) => new Vector2(text.Length * 15, 37) * (font * scale));
            MeasurePanel.Populate(panel, _client.From, _client.Last, child: child, outlines: outlines);
            Assert.True(panel.Prepare(new Vector2(width, height), 104, (float)System.Math.Ceiling(500 * scale), default));
            return panel;
        }

        // --- requests ----------------------------------------------------------------------------

        protected MeasureRequest Ticket(MeasureAction action, long generation = 0)
        {
            return new MeasureRequest { Connection = Guid.NewGuid(), Id = Guid.NewGuid(), Number = 1,
                Generation = generation, Ray = _ray, Action = action };
        }
    }
}
