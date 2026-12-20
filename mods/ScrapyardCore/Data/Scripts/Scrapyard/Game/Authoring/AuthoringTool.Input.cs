using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using VRage.Input;
using VRage.ModAPI;
using VRage.Utils;

namespace Scrapyard.Game.Authoring
{
    internal sealed partial class AuthoringTool
    {
        private static readonly MyStringId Reload = MyStringId.GetOrCompute("RELOAD");
        private static readonly MyStringId Look = MyStringId.GetOrCompute("LOOKAROUND");
        private readonly WheelInput _wheel = new WheelInput();
        private MyKeys _primary, _secondary;
        private MyKeyboardModifiers _firstMod, _secondMod;
        private MyMouseButtonsEnum _mouse;
        private bool _collision;
        private int _revision;
        private string _hint;

        public ToolButtons LastInput { get; private set; }

        // Reload is suppressed on the inert tool. Read physical assignments
        // every input update. Keep the displayed chord and its revision together.
        public ToolButtons Buttons(bool switching, bool dismissing)
        {
            var input = MyAPIGateway.Input;
            var b = new ToolButtons
            {
                Left = input.IsLeftMousePressed(), Right = input.IsRightMousePressed(),
                NewLeft = input.IsNewLeftMousePressed(), NewRight = input.IsNewRightMousePressed(),
                Shift = input.IsAnyShiftKeyPressed(),
                Conflict = input.IsAnyCtrlKeyPressed() || input.IsAnyAltKeyPressed(),
                Dismissing = dismissing
            };
            bool looking = input.IsGameControlPressed(Look);
            b.WheelBlocked = b.Conflict || looking || input.IsJoystickLastUsed;
            _wheel.Read(ref b, input.PreviousMouseScrollWheelValue(), input.MouseScrollWheelValue(),
                input.DeltaMouseScrollWheelValue());
            if (switching) ReadReload(ref b, input, looking);
            LastInput = b;
            return b;
        }

        private void ReadReload(ref ToolButtons b, VRage.ModAPI.IMyInput input, bool looking)
        {
            var control = input.GetGameControl(Reload);
            var first = control?.GetKeyboardControl() ?? MyKeys.None;
            var second = control?.GetSecondKeyboardControl() ?? MyKeys.None;
            var firstMod = control?.GetKeyboardModifier() ?? MyKeyboardModifiers.None;
            var secondMod = control?.GetSecondKeyboardModifier() ?? MyKeyboardModifiers.None;
            var mouse = control?.GetMouseControl() ?? MyMouseButtonsEnum.None;
            var look = input.GetGameControl(Look);
            bool collision = mouse == MyMouseButtonsEnum.Left || mouse == MyMouseButtonsEnum.Right ||
                mouse != MyMouseButtonsEnum.None && mouse == look?.GetMouseControl() ||
                Reserved(first, firstMod, look) || Reserved(second, secondMod, look);
            if (_revision == 0 || first != _primary || second != _secondary || mouse != _mouse ||
                firstMod != _firstMod || secondMod != _secondMod || collision != _collision)
            {
                _revision++;
                _primary = first;
                _secondary = second;
                _firstMod = firstMod;
                _secondMod = secondMod;
                _mouse = mouse;
                _collision = collision;
                _hint = null;
                if (control != null && !collision)
                {
                    if (first != MyKeys.None) Hint(control.GetControlButtonName(MyGuiInputDeviceEnum.Keyboard));
                    if (second != MyKeys.None) Hint(control.GetControlButtonName(MyGuiInputDeviceEnum.KeyboardSecond));
                    if (mouse != MyMouseButtonsEnum.None) Hint(control.GetControlButtonName(MyGuiInputDeviceEnum.Mouse));
                }
            }
            b.BindingRevision = _revision;
            b.ReloadHint = _hint;
            b.Rebind = collision;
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
            Bind(ref b, first, firstMod, held);
            Bind(ref b, second, secondMod, held);
            if (mouse != MyMouseButtonsEnum.None)
                b.Binding(input.IsMousePressed(mouse), input.IsNewMousePressed(mouse), 0, (int)held);
            if (collision || looking || string.IsNullOrEmpty(_hint)) b.NewReload = false;
        }

        private void Hint(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            _hint = _hint == null ? name : _hint + " / " + name;
        }

        private static bool Uses(MyKeys key, MyKeyboardModifiers modifiers)
        {
            const MyKeyboardModifiers ctrl = MyKeyboardModifiers.Control;
            const MyKeyboardModifiers shift = MyKeyboardModifiers.Shift;
            const MyKeyboardModifiers alt = MyKeyboardModifiers.Alt;
            switch (key)
            {
                case MyKeys.Control: return (modifiers & (ctrl | MyKeyboardModifiers.LeftControl | MyKeyboardModifiers.RightControl)) != 0;
                case MyKeys.Shift: return (modifiers & (shift | MyKeyboardModifiers.LeftShift | MyKeyboardModifiers.RightShift)) != 0;
                case MyKeys.Alt: return (modifiers & (alt | MyKeyboardModifiers.LeftAlt | MyKeyboardModifiers.RightAlt)) != 0;
                case MyKeys.LeftControl: return (modifiers & (ctrl | MyKeyboardModifiers.LeftControl)) != 0;
                case MyKeys.RightControl: return (modifiers & (ctrl | MyKeyboardModifiers.RightControl)) != 0;
                case MyKeys.LeftShift: return (modifiers & (shift | MyKeyboardModifiers.LeftShift)) != 0;
                case MyKeys.RightShift: return (modifiers & (shift | MyKeyboardModifiers.RightShift)) != 0;
                case MyKeys.LeftAlt: return (modifiers & (alt | MyKeyboardModifiers.LeftAlt)) != 0;
                case MyKeys.RightAlt: return (modifiers & (alt | MyKeyboardModifiers.RightAlt)) != 0;
                default: return false;
            }
        }

        private static bool Reserved(MyKeys key, MyKeyboardModifiers modifiers, VRage.ModAPI.IMyControl look)
        {
            if (key == MyKeys.None) return false;
            return key == MyKeys.Escape || key == MyKeys.Control || key == MyKeys.Shift || key == MyKeys.Alt ||
                key == MyKeys.LeftShift || key == MyKeys.RightShift || key == MyKeys.LeftAlt || key == MyKeys.RightAlt ||
                key == MyKeys.LeftControl || key == MyKeys.RightControl ||
                key == look?.GetKeyboardControl() || key == look?.GetSecondKeyboardControl() ||
                look != null && (Uses(look.GetKeyboardControl(), modifiers) ||
                    Uses(look.GetSecondKeyboardControl(), modifiers));
        }

        private static void Bind(ref ToolButtons b, MyKeys key, MyKeyboardModifiers required, MyKeyboardModifiers held)
        {
            if (key == MyKeys.None) return;
            var input = MyAPIGateway.Input;
            b.Binding(input.IsKeyPress(key), input.IsNewKeyPressed(key), (int)required, (int)held);
        }
    }
}
