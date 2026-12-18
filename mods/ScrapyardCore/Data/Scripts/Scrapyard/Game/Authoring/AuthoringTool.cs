using Sandbox.Definitions;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Input;
using VRage.Utils;

namespace Scrapyard.Game.Authoring
{
    internal sealed class ToolInventory : IToolInventory
    {
        // The astronaut controller looks up this exact movement parameter on equip.
        // See SYAuthoringTool.sbc. The physical and hand subtypes must match.
        internal const string Subtype = "myobjectbuilder_welder";
        internal static readonly MyDefinitionId Id = new MyDefinitionId(typeof(MyObjectBuilder_PhysicalGunObject), Subtype);
        private readonly IMyPlayer _player;
        private readonly IMyCharacter _body;
        private readonly IMyInventory _inventory;

        internal ToolInventory(IMyPlayer player)
        {
            _player = player;
            _body = player?.Character;
            if (Live) _inventory = _body.GetInventory();
        }

        public bool Live => _body != null && !_body.IsDead && !_body.MarkedForClose && _player.Character == _body;
        public bool Available => _inventory != null;
        public bool Empty => _inventory.GetItemAmount(Id) == 0;
        public bool HasRoom => _inventory.CanItemsBeAdded(1, Id);
        public bool HasOne => _inventory.GetItemAmount(Id) == 1;

        public void AddOne()
        {
            _inventory.AddItems(1, new MyObjectBuilder_PhysicalGunObject
            {
                SubtypeName = Subtype,
                GunEntity = new MyObjectBuilder_HandToolBase { SubtypeName = Subtype }
            });
        }
    }

    // Client only. Public controls discovery in the toolbar, never permission to act.
    internal sealed class AuthoringTool
    {
        private MyToolItemDefinition _definition;
        private IMyCharacter _body;
        private IMyEntity _held;
        private bool _matches;

        private static IMyPlayer Admin()
        {
            var player = MyAPIGateway.Session.LocalHumanPlayer;
            return player != null && !player.IsBot && player.SteamUserId != 0 &&
                MyAPIGateway.Session.IsUserAdmin(player.SteamUserId) ? player : null;
        }

        public void Update()
        {
            if (_definition == null)
                _definition = MyDefinitionManager.Static.TryGetPhysicalItemDefinition(ToolInventory.Id) as MyToolItemDefinition;
            if (_definition == null) return;
            bool show = Admin() != null;
            if (_definition.Public != show) _definition.Public = show;
        }

        public static bool HudVisible()
        {
            var gui = MyAPIGateway.Gui;
            var session = MyAPIGateway.Session;
            return gui != null && session?.Camera != null &&
                MeasurePanel.Visible(session.Config.HudState, gui.ChatEntryVisible, gui.IsCursorVisible, gui.ActiveGamePlayScreen);
        }

        public ToolFocus Focus()
        {
            var body = Admin()?.Character;
            var held = body == null || body.IsDead || body.MarkedForClose ? null : body.EquippedTool;
            if (held != null && held.MarkedForClose) held = null;
            if (body != _body || held != _held)
            {
                _matches = false;
                var builder = held?.GetObjectBuilder() as MyObjectBuilder_HandToolBase;
                _matches = builder != null && builder.SubtypeName == ToolInventory.Subtype;
                _body = body;
                _held = held;
            }
            var session = MyAPIGateway.Session;
            var gui = MyAPIGateway.Gui;
            return new ToolFocus
            {
                Body = body != null && !body.IsDead && !body.MarkedForClose ? body : null,
                Item = _matches ? held : null,
                Typing = gui != null && gui.ChatEntryVisible,
                Visible = _matches && HudVisible() &&
                    (object)session.ControlledObject == body && session.IsCameraControlledObject
            };
        }

        private static readonly MyStringId Reload = MyStringId.GetOrCompute("RELOAD");

        // Reload is blocked on inert tools. Read both physical assignments afresh
        // when there is another tool to switch to. Leave game controls untouched.
        public static ToolButtons Buttons(bool switching)
        {
            var input = MyAPIGateway.Input;
            var b = new ToolButtons
            {
                Left = input.IsLeftMousePressed(), Right = input.IsRightMousePressed(),
                NewLeft = input.IsNewLeftMousePressed(), NewRight = input.IsNewRightMousePressed(),
                Shift = input.IsAnyShiftKeyPressed(),
                Conflict = input.IsAnyCtrlKeyPressed() || input.IsAnyAltKeyPressed()
            };
            if (!switching) return b;
            var control = input.GetGameControl(Reload);
            if (control == null) return b;
            var held = MyKeyboardModifiers.None;
            if (b.Shift) held |= MyKeyboardModifiers.Shift;
            if (input.IsAnyCtrlKeyPressed()) held |= MyKeyboardModifiers.Control;
            if (input.IsAnyAltKeyPressed()) held |= MyKeyboardModifiers.Alt;
            if (input.IsKeyPress(MyKeys.LeftControl)) held |= MyKeyboardModifiers.LeftControl;
            if (input.IsKeyPress(MyKeys.RightControl)) held |= MyKeyboardModifiers.RightControl;
            if (input.IsKeyPress(MyKeys.LeftShift)) held |= MyKeyboardModifiers.LeftShift;
            if (input.IsKeyPress(MyKeys.RightShift)) held |= MyKeyboardModifiers.RightShift;
            if (input.IsKeyPress(MyKeys.LeftAlt)) held |= MyKeyboardModifiers.LeftAlt;
            if (input.IsKeyPress(MyKeys.RightAlt)) held |= MyKeyboardModifiers.RightAlt;
            Bind(ref b, control.GetKeyboardControl(), control.GetKeyboardModifier(), held);
            Bind(ref b, control.GetSecondKeyboardControl(), control.GetSecondKeyboardModifier(), held);
            var mouse = control.GetMouseControl();
            if (mouse != MyMouseButtonsEnum.None)
                b.Binding(input.IsMousePressed(mouse), input.IsNewMousePressed(mouse), 0, 0);
            return b;
        }

        private static void Bind(ref ToolButtons b, MyKeys key, MyKeyboardModifiers required, MyKeyboardModifiers held)
        {
            if (key == MyKeys.None) return;
            var input = MyAPIGateway.Input;
            b.Binding(input.IsKeyPress(key), input.IsNewKeyPressed(key), (int)required, (int)held);
        }

        public void Unload()
        {
            if (_definition != null) _definition.Public = true;
            _definition = null;
            _body = null;
            _held = null;
            _matches = false;
        }
    }
}
