using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.Input;
using IMyInput = VRage.ModAPI.IMyInput;
using VRage.ModAPI;
using VRage.Utils;

namespace Scrapyard.InputProbe
{
    // Passive observer in a disposable offline world. These modes label the
    // player's trials. No actions, clipboard calls, input blocking or network.
    // MySession.CheckUpdate dispatches UpdatingStopped to the AfterSimulation list.
    // Count ticks only in UpdateBeforeSimulation, as the production session does.
    [MySessionComponentDescriptor(MyUpdateOrder.BeforeSimulation | MyUpdateOrder.AfterSimulation)]
    public sealed class InputSession : MySessionComponentBase
    {
        private const int MaxRows = 300000;
        private const string Help = "/syi select | adjust | b | measure | mark | stop";
        private static readonly MyStringId Reload = MyStringId.GetOrCompute("RELOAD");
        private static readonly MyStringId Look = MyStringId.GetOrCompute("LOOKAROUND");
        private static readonly MyStringId Paste = MyStringId.GetOrCompute("PASTE_OBJECT");
        private static readonly MyStringId Copy = MyStringId.GetOrCompute("COPY_OBJECT");
        private static readonly MyStringId Slot = MyStringId.GetOrCompute("SLOT0");
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly HashSet<IMyEntity> _previews = new HashSet<IMyEntity>();
        private bool _listening, _meter, _ready;
        private TextWriter _log;
        private IMyEntity _held;
        private string _mode;
        private int _seq, _input, _tick, _draw;

        public override void BeforeStart()
        {
            var session = MyAPIGateway.Session;
            if (MyAPIGateway.Utilities.IsDedicated || session.OnlineMode != MyOnlineModeEnum.OFFLINE ||
                !session.CreativeMode || session.Name != "SY11 Input Local") return;
            MyAPIGateway.Utilities.MessageEntered += Command;
            _listening = true;
        }

        private static void Show(string message)
        {
            try { MyAPIGateway.Utilities.ShowMessage("SY Input", message); }
            catch (Exception) { MyLog.Default.WriteLineAndConsole("SYInput " + message); }
        }

        private void Command(string text, ref bool send)
        {
            if (text == null || !(text == "/syi" || text.StartsWith("/syi ", StringComparison.Ordinal))) return;
            send = false;
            try
            {
                string mode = text.Substring(4).Trim();
                if (mode == "stop") { Stop("stop"); Show("Recording off."); return; }
                if (mode == "mark" && _log != null) { Row("mark"); Show("Marked."); return; }
                if (mode != "select" && mode != "adjust" && mode != "b" && mode != "measure")
                {
                    Show(Help);
                    return;
                }
                _mode = mode;
                if (_log == null) Start();
                else Row("mode");
                Show("Recording " + mode + " (passive). /syi stop to finish.");
            }
            catch (Exception) { Stop("fault"); Show("Could not record. Check the game log."); }
        }

        private void Start()
        {
            _seq = _input = _tick = _draw = 0;
            string name = "SYInput-" + Guid.NewGuid().ToString("N") + ".tsv";
            _log = MyAPIGateway.Utilities.WriteFileInLocalStorage(name, typeof(InputSession));
            _clock.Restart();
            _log.WriteLine("seq\tms\tevent\tmode\tinput\ttick\tdraw\tframe\tpreviews\tprevious\tcurrent\tdelta" +
                "\tx\ty\tmeter\tbody\tcamera\tfirst\tzoom\tdistance\thud\tchat\tcursor\tscreen\tshift\tctrl\talt" +
                "\tjoystick\tlook\tleft\tright\tcopy\tpaste\tescape\tslot0\tbuilder\treload\tlookBind\tpasteBind");
            Row("start");
            var entities = MyAPIGateway.Entities;
            entities.OnEntityAdd += Added;
            entities.OnEntityRemove += Removed;
            var initial = new HashSet<IMyEntity>();
            entities.GetEntities(initial, IsPreview);
            foreach (var grid in initial) Track(grid, "existing");
            MyLog.Default.WriteLineAndConsole("SYInput recording " + name);
        }

        // Grid previews can include projectors. These events are candidates
        // for a guard, not proof that the native clipboard is active.
        private static bool IsPreview(IMyEntity entity)
        {
            var grid = entity as MyEntity;
            return entity is IMyCubeGrid && grid != null && grid.IsPreview;
        }

        private void Track(IMyEntity entity, string kind)
        {
            if (!_previews.Add(entity)) return;
            entity.OnMarkForClose += Closing;
            Row(kind);
        }

        private void Added(IMyEntity entity)
        {
            try { if (_log != null && IsPreview(entity)) Track(entity, "add"); }
            catch (Exception) { Stop("fault"); }
        }

        private void Closing(IMyEntity entity)
        {
            try { if (_log != null && _previews.Contains(entity)) Row("closing"); }
            catch (Exception) { Stop("fault"); }
        }

        private void Removed(IMyEntity entity)
        {
            try
            {
                if (_log == null || !_previews.Remove(entity)) return;
                entity.OnMarkForClose -= Closing;
                Row("remove");
            }
            catch (Exception) { Stop("fault"); }
        }

        private void Row(string kind, string sample = null)
        {
            _log.WriteLine(string.Format(Inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8}",
                ++_seq, _clock.ElapsedMilliseconds, kind, _mode, _input, _tick, _draw,
                MyAPIGateway.Session.GameplayFrameCounter, _previews.Count) + (sample ?? ""));
            if (_seq % 360 == 0 || kind == "start" || kind == "mark" || kind == "mode") _log.Flush();
        }

        private static int Bit(bool value) => value ? 1 : 0;
        private static int Button(bool down, bool edge) => edge ? 2 : Bit(down);

        private static int Key(IMyInput input, MyKeys key) => key == MyKeys.None ? 0 :
            Button(input.IsKeyPress(key), input.IsNewKeyPressed(key));

        // Raw physical assignments matter because an inert tool can suppress
        // the game's Reload action. Also log the resolved game control.
        private static string Binding(IMyInput input, MyStringId id)
        {
            var c = input.GetGameControl(id);
            if (c == null) return "-";
            var a = c.GetKeyboardControl();
            var b = c.GetSecondKeyboardControl();
            var m = c.GetMouseControl();
            return string.Format(Inv, "{0}:{1}:{2}/{3}:{4}:{5}/{6}:{7}/{8}", a,
                (int)c.GetKeyboardModifier(), Key(input, a), b, (int)c.GetSecondKeyboardModifier(),
                Key(input, b), m, m == MyMouseButtonsEnum.None ? 0 :
                Button(input.IsMousePressed(m), input.IsNewMousePressed(m)),
                Button(input.IsGameControlPressed(id), input.IsNewGameControlPressed(id)));
        }

        private bool Recording()
        {
            if (_log == null) return false;
            if (_seq < MaxRows && _clock.ElapsedMilliseconds < 900000) return true;
            Stop("limit");
            Show("Trace limit reached. Recording off.");
            return false;
        }

        public override void HandleInput()
        {
            if (!Recording()) return;
            try
            {
                _input++;
                var s = MyAPIGateway.Session;
                var gui = MyAPIGateway.Gui;
                var input = MyAPIGateway.Input;
                var body = s.LocalHumanPlayer?.Character;
                var held = body == null || body.IsDead || body.MarkedForClose ? null : body.EquippedTool;
                if (held != null && held.MarkedForClose) held = null;
                if (_held != held)
                {
                    _held = held;
                    var item = held?.GetObjectBuilder() as MyObjectBuilder_HandToolBase;
                    _meter = item != null && item.SubtypeName == "myobjectbuilder_welder";
                }
                var pos = input.GetMousePosition();
                Row("input", string.Join("\t", new[] {
                    "", input.PreviousMouseScrollWheelValue().ToString(Inv), input.MouseScrollWheelValue().ToString(Inv),
                    input.DeltaMouseScrollWheelValue().ToString(Inv), pos.X.ToString("R", Inv), pos.Y.ToString("R", Inv),
                    Bit(_meter).ToString(), Bit(body != null && (object)s.ControlledObject == body).ToString(),
                    s.IsCameraUserControlledSpectator ? "spectator" : s.IsCameraControlledObject ? "body" : "other",
                    Bit(s.CameraController?.IsInFirstPersonView == true).ToString(),
                    (s.Camera?.FovWithZoom ?? 0).ToString("R", Inv), s.CameraTargetDistance.ToString("R", Inv),
                    s.Config.HudState.ToString(Inv), Bit(gui.ChatEntryVisible).ToString(), Bit(gui.IsCursorVisible).ToString(),
                    Bit(!string.IsNullOrEmpty(gui.ActiveGamePlayScreen)).ToString(),
                    Bit(input.IsAnyShiftKeyPressed()).ToString(), Bit(input.IsAnyCtrlKeyPressed()).ToString(),
                    Bit(input.IsAnyAltKeyPressed()).ToString(), Bit(input.IsJoystickLastUsed).ToString(),
                    Bit(input.IsGameControlPressed(Look)).ToString(),
                    Button(input.IsLeftMousePressed(), input.IsNewLeftMousePressed()).ToString(),
                    Button(input.IsRightMousePressed(), input.IsNewRightMousePressed()).ToString(),
                    Bit(input.IsNewGameControlPressed(Copy)).ToString(), Bit(input.IsNewGameControlPressed(Paste)).ToString(),
                    Bit(input.IsNewKeyPressed(MyKeys.Escape)).ToString(), Bit(input.IsNewGameControlPressed(Slot)).ToString(),
                    Bit(MyAPIGateway.CubeBuilder?.IsActivated == true).ToString(),
                    Binding(input, Reload), Binding(input, Look), Binding(input, Paste)
                }));
            }
            catch (Exception) { Stop("fault"); }
        }

        public override void UpdateBeforeSimulation()
        {
            if (_listening && !_ready && MyAPIGateway.Session.LocalHumanPlayer?.Character != null)
            {
                _ready = true;
                Show("Passive probe ready. Equip the meter. " + Help);
            }
            if (Recording()) { _tick++; Event("tick"); }
        }

        public override void Draw()
        {
            if (Recording()) { _draw++; Event("draw"); }
        }

        public override void UpdatingStopped() { if (Recording()) Event("pause"); }

        private void Event(string kind)
        {
            try { Row(kind); }
            catch (Exception) { Stop("fault"); }
        }

        private void Stop(string reason)
        {
            if (_log == null) return;
            try { Row(reason); }
            catch (Exception) { reason = "fault"; }
            var log = _log;
            _log = null;
            MyAPIGateway.Entities.OnEntityAdd -= Added;
            MyAPIGateway.Entities.OnEntityRemove -= Removed;
            foreach (var grid in _previews) grid.OnMarkForClose -= Closing;
            _previews.Clear();
            _held = null;
            _meter = false;
            try { log.Dispose(); }
            catch (Exception) { reason = "fault"; }
            MyLog.Default.WriteLineAndConsole("SYInput " + reason + " after " + _input + " input updates");
        }

        protected override void UnloadData()
        {
            Stop("unload");
            if (_listening) MyAPIGateway.Utilities.MessageEntered -= Command;
            _listening = false;
        }
    }
}
