using System;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.SignalProbe
{
    public sealed partial class SignalProbe
    {
        private long _nonce;
        private int _sequence, _applied, _attempts, _parts;
        private long _retry;
        private Test _requested;
        private ProbePacket _firstPart;
        private Vector3D _point;
        private string _label;
        private string _view;
        private int _lastHud = -1;
        private Vector2 _viewport;
        private bool _assetsChecked;
        private MyStringId _icon;

        private void UpdateClient()
        {
            if (!_chat)
            {
                var bytes = new byte[8];
                new Random().NextBytes(bytes);
                _nonce = BitConverter.ToInt64(bytes, 0);
                MyAPIGateway.Utilities.MessageEntered += Entered;
                _chat = true;
            }

            if (_applied != 0 || _tick < _retry || _attempts >= 30)
                return;
            _attempts++;
            _retry = _tick + RetryTicks;
            Request(Test.Join);
            if (_attempts == 30 && _applied == 0)
                Log("last automatic attempt sent, use /syprobe show after spawning");
        }

        private void Entered(string text, ref bool sendToOthers)
        {
            if (_unloaded || text == null)
                return;
            try
            {
                string command = text.Trim().ToLowerInvariant();
                if (command != "/syprobe" && !command.StartsWith("/syprobe ", StringComparison.Ordinal))
                    return;

                sendToOthers = false;
                switch (command.Substring(8).Trim())
                {
                    case "show": Request(Test.Show); break;
                    case "large": Request(Test.Large); break;
                    case "split": Request(Test.Split); break;
                    case "clear": Request(Test.Clear); break;
                    default: MyAPIGateway.Utilities.ShowMessage("SYProbe", "/syprobe show | large | split | clear"); break;
                }
            }
            catch (Exception e)
            {
                Error("chat", e);
            }
        }

        private void Request(Test test)
        {
            if (_server && MyAPIGateway.Session.Player == null)
            {
                Log("waiting for host player");
                return;
            }
            var request = new ProbePacket
            {
                Test = test, Nonce = _nonce, Sequence = ++_sequence,
                Vector = test == Test.Show ? MyAPIGateway.Session.Camera.WorldMatrix.Forward : Vector3D.Zero
            };
            // A host can receive and apply the answer inside SendMessageToServer.
            _requested = test;
            _parts = 0;
            _firstPart = null;
            string description = request.Description(0);
            Log("request " + description);
            MyAPIGateway.Multiplayer.SendMessageToServer(Channel, request.Pack(0), true);
            Log("request returned " + description);
        }

        private void Accept(ProbePacket reply, int part)
        {
            if (reply.Nonce != _nonce || reply.Sequence != _sequence || reply.Test != _requested ||
                reply.Sequence <= _applied || (_parts & (1 << part)) != 0)
            {
                Log("ignored unrelated or duplicate reply");
                return;
            }

            if (reply.Test == Test.Split)
            {
                if (_firstPart != null && (_firstPart.Vector != reply.Vector || _firstPart.Join != reply.Join))
                {
                    Log("split header mismatch");
                    return;
                }
                _parts |= 1 << part;
                if (_parts != 3)
                {
                    _firstPart = reply;
                    Log("holding split part " + (part + 1));
                    return;
                }
            }

            _applied = reply.Sequence;
            _point = reply.Vector;
            _label = reply.Test == Test.Clear ? null : "SY " + reply.Join + " / " + reply.Test + " #" + _applied;
            _view = null;
            Log("applied " + reply.Description(part) + " label=" + (_label ?? "empty") + " point=" + _point);
        }

        public override void Draw()
        {
            if (_unloaded || !_display || _label == null)
                return;
            try
            {
                DrawPoint();
            }
            catch (Exception e)
            {
                Error("drawing", e);
            }
        }

        private void DrawPoint()
        {
            var session = MyAPIGateway.Session;
            var camera = session.Camera;
            IMyPlayer player = session.Player;
            IMyCharacter character = player == null ? null : player.Character;
            if (camera == null || !Alive(character))
            {
                View("no camera or live character");
                return;
            }

            int hud = session.Config.HudState;
            Vector2 size = camera.ViewportSize;
            if (_lastHud != hud || _viewport != size)
            {
                _lastHud = hud;
                _viewport = size;
                Log("hud=" + hud + " viewport=" + size + " offset=" + camera.ViewportOffset);
            }
            if (hud != 1 && hud != 2)
            {
                View("hidden by HUD");
                return;
            }

            if (Vector3D.Dot(_point - camera.Position, camera.WorldMatrix.Forward) <= 0)
            {
                View("behind");
                return;
            }
            Vector3D projected = camera.WorldToScreen(ref _point);
            if (!projected.IsValid() || Math.Abs(projected.X) > 1 || Math.Abs(projected.Y) > 1)
            {
                View("off screen");
                return;
            }

            if (!_assetsChecked)
            {
                _icon = MyStringId.GetOrCompute("WhiteDot");
                Log("WhiteDot=" + MyScreenSpaceSprite.IsMaterialAvailable(_icon) +
                    " White=" + MyScreenSpaceText.IsFontAvailable("White"));
                _assetsChecked = true;
            }

            Vector2 offset = camera.ViewportOffset;
            int x = (int)Math.Round(offset.X + (projected.X + 1) * size.X / 2);
            int y = (int)Math.Round(offset.Y + (1 - projected.Y) * size.Y / 2);
            double distance = Vector3D.Distance(character.WorldMatrix.Translation, _point);
            var amber = new Color(255, 195, 65);
            MyScreenSpaceSprite.DrawPixels(_icon, new Rectangle(x - 9, y - 9, 18, 18), null, amber);
            string text = _label + "   " + Math.Round(distance) + " m";
            MyScreenSpaceText.DrawPixels("White", text, new Vector2(x + 1, y + 15), 0.8f,
                new Color(0, 0, 0), MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_TOP);
            MyScreenSpaceText.DrawPixels("White", text, new Vector2(x, y + 14), 0.8f,
                amber, MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_TOP);
            if (_view != "draw")
                Log("draw submitted x=" + x + " y=" + y + " " + text);
            View("draw");
        }

        private void View(string state)
        {
            if (_view != state)
                Log("view " + state);
            _view = state;
        }
    }
}
