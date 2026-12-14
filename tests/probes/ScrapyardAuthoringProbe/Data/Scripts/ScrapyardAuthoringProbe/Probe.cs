using System;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.ModAPI;
using VRage.Input;
using VRage.ModAPI;
using VRage.Utils;

namespace Scrapyard.AuthoringProbe
{
    // Standalone test world only. Never loaded by ScrapyardCore.
    [MySessionComponentDescriptor(MyUpdateOrder.BeforeSimulation)]
    public sealed partial class Probe : MySessionComponentBase
    {
        private const string Item = "SYAuthoringProbe";
        private bool _ready, _chat, _equipped, _armed;
        private MyToolItemDefinition _definition;
        private bool _simulateVisitor;
        private bool? _shown;
        private long _lastId;
        private int _tool, _ticks;
        private readonly int[] _modes = new int[4];
        private readonly string[] _tools = { "Measure", "Loot", "Ground", "Processing" };
        private readonly string[][] _choices =
        {
            new[] { "From", "Measure", "Add", "Export" },
            new[] { "Inspect", "Preview", "Overlaps" },
            new[] { "Inspect", "Lower", "Raise", "Copy" },
            new[] { "All", "Removals", "Clears" }
        };

        private static void Log(string message)
        {
            MyLog.Default.WriteLineAndConsole("SY11Probe " + message);
        }

        private static void Show(string message)
        {
            Log(message);
            MyAPIGateway.Utilities.ShowMessage("SY", message);
        }

        public override void LoadData()
        {
            try
            {
                if (MyAPIGateway.Session.IsServer)
                    CheckStorage();
            }
            catch (Exception e) { Log("storage failed " + e); }
        }

        public override void BeforeStart()
        {
            try
            {
                var defs = MyDefinitionManager.Static;
                var id = new MyDefinitionId(typeof(MyObjectBuilder_PhysicalGunObject), Item);
                var hand = defs.TryGetHandItemForPhysicalItem(id);
                var physical = defs.TryGetPhysicalItemDefinition(id) as MyToolItemDefinition;
                var recipe = defs.TryGetBlueprintDefinitionByResultId(id);
                bool inMenu = false;
                foreach (var candidate in defs.GetWeaponDefinitions())
                    if (candidate.Id == id && candidate == physical)
                        inMenu = true;
                Log("shared toolbar definition=" + inMenu + " public at load=" + (physical != null && physical.Public));
                _ready = hand != null && hand.Id == new MyDefinitionId(typeof(MyObjectBuilder_HandToolBase), Item)
                    && physical != null && physical.PrimaryActions.Count == 0 && physical.SecondaryActions.Count == 0
                    && defs.GetPhysicalItemForHandItem(hand.Id) == physical && recipe == null && !physical.Public && inMenu;
                Log("ready=" + _ready + " hand=" + (hand != null) + " inertTool=" + (physical != null)
                    + " recipe=" + (recipe != null) + " dedicated=" + MyAPIGateway.Utilities.IsDedicated);
                foreach (string key in new[] { "Section0_Position2_CharacterTools", "Section0_Position1_CharacterItems" })
                {
                    MyGuiBlockCategoryDefinition category;
                    bool found = defs.GetCategories().TryGetValue(key, out category);
                    Log(key + " probe=" + (found && category.ItemIds.Contains("PhysicalGunObject/" + Item))
                        + " welder=" + (found && category.ItemIds.Contains("PhysicalGunObject/WelderItem")));
                }
                if (!MyAPIGateway.Utilities.IsDedicated)
                {
                    if (_ready)
                        _definition = physical;
                    MyAPIGateway.Utilities.MessageEntered += Entered;
                    _chat = true;
                }
            }
            catch (Exception e) { Log("startup failed " + e); }
        }

        private void Entered(string message, ref bool send)
        {
            if (message != "/sy11" && !message.StartsWith("/sy11 ", StringComparison.Ordinal))
                return;
            send = false;
            try
            {
                var session = MyAPIGateway.Session;
                var player = session.Player;
                if (player == null || !session.IsUserAdmin(player.SteamUserId))
                    return;
                if (message == "/sy11 hide" || message == "/sy11 restore")
                {
                    _simulateVisitor = message == "/sy11 hide";
                    RefreshMenu(player);
                    Show(_simulateVisitor ? "Visitor preview. Reopen G." : "Normal permissions. Reopen G.");
                }
                else if (message == "/sy11 tool" && _ready)
                    Ask(Request.Tool);
                else if (message == "/sy11 scan")
                    Scan();
                else if (message == "/sy11 far")
                    Scan(true);
                else if (message == "/sy11 report")
                    Ask(Request.Report);
                else if (message == "/sy11 toggle")
                    Ask(Request.Toggle);
                else if (message == "/sy11 copy")
                {
                    MyClipboardHelper.SetClipboard("SY11\nBergung ÄÖÜ – Épave\nEND");
                    Show("Sent test text to clipboard. Paste to verify.");
                }
                else
                    Show("Authoring probe ready=" + _ready + "\n/sy11 tool, scan, far, copy, report, toggle");
            }
            catch (Exception e) { Log("command failed " + e); }
        }

        // The toolbar reads Public when rebuilding its list. Only touch this
        // mod's own item on the local client. This is not authorization.
        private void RefreshMenu(IMyPlayer player)
        {
            if (_definition == null)
                return;
            bool admin = player != null && player.SteamUserId != 0
                && MyAPIGateway.Session.IsUserAdmin(player.SteamUserId);
            bool show = admin && !_simulateVisitor;
            if (_shown == show)
                return;
            _definition.Public = show;
            _shown = show;
            _lastId = 0;
            _equipped = false;
            _armed = false;
            _selected = null;
            Log("local admin=" + admin + " visitor preview=" + _simulateVisitor + " toolbar public=" + show);
        }

        private static string Grant(IMyCharacter character)
        {
            if (character == null || character.IsDead)
                return "Need a live character.";
            var inventory = character.GetInventory();
            var id = new MyDefinitionId(typeof(MyObjectBuilder_PhysicalGunObject), Item);
            if (inventory == null || inventory.GetItemAmount(id) > 0)
                return "Missing inventory or already present.";
            if (!inventory.CanItemsBeAdded(1, id))
                return "No room for the tool.";
            inventory.AddItems(1, new MyObjectBuilder_PhysicalGunObject
            {
                SubtypeName = Item,
                GunEntity = new MyObjectBuilder_HandToolBase { SubtypeName = Item }
            });
            return inventory.GetItemAmount(id) == 1 ? "Granted SY Authoring Tool." : "Grant failed.";
        }

        public override void UpdateBeforeSimulation()
        {
            if (++_ticks == 1)
                Log("first update");
            if (!_ready)
                return;
            try
            {
                var player = MyAPIGateway.Session.Player;
                if (_chat) RefreshMenu(player);
                Pump();
                if (!_chat || _shown != true)
                    return;
                var body = player == null ? null : player.Character;
                var held = body == null || body.IsDead ? null : body.EquippedTool;
                long id = held == null ? 0 : held.EntityId;
                if (id == _lastId)
                    return;
                _lastId = id;
                _armed = false;
                _equipped = false;
                if (held != null && MyAPIGateway.Session.IsUserAdmin(player.SteamUserId))
                {
                    var item = held.GetObjectBuilder() as MyObjectBuilder_HandToolBase;
                    _equipped = item != null && item.SubtypeName == Item;
                }
                if (_equipped)
                {
                    var binding = MyAPIGateway.Input.GetGameControl(MyStringId.GetOrCompute("RELOAD"));
                    string hint = binding == null || !binding.IsControlAssigned()
                        ? "Assign Reload in Controls."
                        : "Reload: " + binding.GetKeyboardControl() + " / " + binding.GetSecondKeyboardControl()
                            + " / " + binding.GetMouseControl();
                    Show("Equipped " + Choice() + "\n" + hint);
                }
                else
                    Log("not equipped");
            }
            catch (Exception e) { Log("equip failed " + e); }
        }

        private string Choice()
        {
            return _tools[_tool] + " / " + _choices[_tool][_modes[_tool]];
        }

        // The character disables the game's Reload action for an inert item.
        // Read its bindings without changing the state of any game controls.
        private static bool BoundKey(MyKeys key, MyKeyboardModifiers mods, bool edge)
        {
            var input = MyAPIGateway.Input;
            if (key == MyKeys.None || !(edge ? input.IsNewKeyPressed(key) : input.IsKeyPress(key)))
                return false;
            if (!edge)
                return true;
            var held = MyKeyboardModifiers.None;
            if (input.IsAnyCtrlKeyPressed()) held |= MyKeyboardModifiers.Control;
            if (input.IsAnyShiftKeyPressed()) held |= MyKeyboardModifiers.Shift;
            if (input.IsAnyAltKeyPressed()) held |= MyKeyboardModifiers.Alt;
            if (input.IsKeyPress(MyKeys.LeftControl)) held |= MyKeyboardModifiers.LeftControl;
            if (input.IsKeyPress(MyKeys.RightControl)) held |= MyKeyboardModifiers.RightControl;
            if (input.IsKeyPress(MyKeys.LeftShift)) held |= MyKeyboardModifiers.LeftShift;
            if (input.IsKeyPress(MyKeys.RightShift)) held |= MyKeyboardModifiers.RightShift;
            if (input.IsKeyPress(MyKeys.LeftAlt)) held |= MyKeyboardModifiers.LeftAlt;
            if (input.IsKeyPress(MyKeys.RightAlt)) held |= MyKeyboardModifiers.RightAlt;
            return (held & mods) == mods && (mods != MyKeyboardModifiers.None || held == MyKeyboardModifiers.None);
        }

        private static bool SwitchToolPressed(bool edge)
        {
            var input = MyAPIGateway.Input;
            var control = input.GetGameControl(MyStringId.GetOrCompute("RELOAD"));
            if (control == null)
                return false;
            var mouse = control.GetMouseControl();
            return BoundKey(control.GetKeyboardControl(), control.GetKeyboardModifier(), edge)
                || BoundKey(control.GetSecondKeyboardControl(), control.GetSecondKeyboardModifier(), edge)
                || (mouse != MyMouseButtonsEnum.None && (edge ? input.IsNewMousePressed(mouse) : input.IsMousePressed(mouse)));
        }

        public override void HandleInput()
        {
            if (!_equipped || !_chat)
                return;
            try
            {
                var gui = MyAPIGateway.Gui;
                var input = MyAPIGateway.Input;
                if (gui.ChatEntryVisible || gui.IsCursorVisible || !string.IsNullOrEmpty(gui.ActiveGamePlayScreen))
                {
                    _armed = false;
                    return;
                }
                if (!_armed)
                {
                    _armed = !SwitchToolPressed(false) && !input.IsLeftMousePressed() && !input.IsRightMousePressed();
                    return;
                }
                bool cycle = SwitchToolPressed(true);
                bool next = input.IsNewRightMousePressed();
                bool select = input.IsNewLeftMousePressed();
                if ((cycle ? 1 : 0) + (next ? 1 : 0) + (select ? 1 : 0) != 1)
                    return;
                if (cycle)
                    _tool = (_tool + 1) % _tools.Length;
                if (next)
                    _modes[_tool] = (_modes[_tool] + 1) % _choices[_tool].Length;
                if (select)
                    Scan();
                else
                    Show((select ? "Click " : "") + Choice());
            }
            catch (Exception e) { _equipped = false; Log("input failed " + e); }
        }

        protected override void UnloadData()
        {
            StopExchange();
            if (_definition != null)
                _definition.Public = false;
            _definition = null;
            if (_chat)
                MyAPIGateway.Utilities.MessageEntered -= Entered;
            _chat = false;
        }
    }
}
