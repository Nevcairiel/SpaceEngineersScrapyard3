using Sandbox.Definitions;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;

namespace Scrapyard.Game.Authoring
{
    internal sealed class ToolInventory : IToolInventory
    {
        // The physical item and the hand item share it, see SYAuthoringTool.sbc. In lower case
        // it is the variable that SYAuthoringToolAnimation.sbc waits for.
        internal const string Subtype = "SYAuthoringTool";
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
    internal sealed partial class AuthoringTool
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
