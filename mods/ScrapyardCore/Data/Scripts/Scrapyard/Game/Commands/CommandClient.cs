using System;
using System.Text;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Engine.Commands;
using Scrapyard.Engine.Reports;
using Scrapyard.Engine.Hud;
using VRage.Utils;
using VRageMath;

namespace Scrapyard.Game.Commands
{
    /// <summary>
    /// Where a player types: takes the engine's commands out of the chat and sends them to
    /// the server, and shows the server's replies. Not on a dedicated server, which has no
    /// chat to type in. Game thread only.
    /// </summary>
    public sealed class CommandClient
    {
        public const string NoTicket = CommandChat.NoTicket;

        private readonly CommandChat _chat;
        private readonly Func<long> _tick;
        private readonly CommandAlert _alert = new CommandAlert();

        private readonly StringBuilder _caption = new StringBuilder(32);
        private string _lastCaption;
        private Vector2 _viewport, _extent;
        public RectangleF AlertBounds { get; private set; }

        internal void BindAuthoring(GroundClient ground, MeasureClient measure, ReportClient reports, LootClient loot)
        {
            _chat.BindAuthoring(ground, measure, reports, loot);
        }

        public CommandClient(Func<long> tick)
        {
            _tick = tick;
            _chat = new CommandChat(
                data => MyAPIGateway.Multiplayer.SendMessageToServer(CommandServer.Channel, data),
                Display,
                e => MyLog.Default.WriteLineAndConsole("Scrapyard: error: sending command failed" + (e == null ? "" : ": " + e)));
            MyAPIGateway.Utilities.MessageEntered += Entered;
        }

        public void Unload()
        {
            _alert.Clear();
            MyAPIGateway.Utilities.MessageEntered -= Entered;
        }

        // Every line anyone types here. Whether the one who typed may give commands is the
        // server's to say. The game calls it for every line of the chat, so it throws
        // nothing: what fails is logged, and a line not yet taken out is left to the chat.
        private void Entered(string text, ref bool sendToOthers)
        {
            try
            {
                _chat.Entered(text, ref sendToOthers);
            }
            catch (Exception e)
            {
                MyLog.Default.WriteLineAndConsole("Scrapyard: error: taking a line of the chat failed: " + e);
            }
        }

        // Direct reply to the local player on a host.
        public void Accept(string ticket, string body) => _chat.Accept(ticket, body);

        public void Display(string body) => Display("SY", body);

        private void Display(string author, string body)
        {
            _alert.Observe(body, _tick());
            MyAPIGateway.Utilities.ShowMessage(author, body);
        }

        // Separate from the built-in paste reminder, whose font cannot be tinted amber.
        public void DrawAlert(long tick)
        {
            AlertBounds = default(RectangleF);
            if (!_alert.Active(tick)) return;
            var session = MyAPIGateway.Session;
            var camera = session?.Camera;
            if (camera == null || !MyScreenSpaceText.IsFontAvailable("White")) return;
            var severity = _alert.Visible(tick, session.Config.HudState);
            if (severity == ReplySeverity.Normal) return;

            bool error = severity == ReplySeverity.Error;
            string text = error ? "SY error \u00b7 See chat" : "SY warning \u00b7 See chat";
            Color color = error ? OverlayColours.Red : OverlayColours.Amber;
            Vector2 size = camera.ViewportSize;
            if (size.X < 320 || size.Y < 200) return;
            const float scale = 0.8f;
            if (_lastCaption != text || _viewport != size)
            {
                _extent = MyScreenSpaceText.MeasurePixels("White", _caption.Clear().Append(text), scale);
                _viewport = size;
                _lastCaption = text;
            }
            Vector2 centrePoint = new Vector2(size.X * 0.5f, size.Y * 0.75f);
            Vector2 position = camera.ViewportOffset + centrePoint;
            const MyGuiDrawAlignEnum centre = MyGuiDrawAlignEnum.HORISONTAL_CENTER_AND_VERTICAL_CENTER;
            MyScreenSpaceText.DrawPixels("White", text, position + Vector2.One, scale, Color.Black, centre);
            MyScreenSpaceText.DrawPixels("White", text, position, scale, color, centre);
            // Preview layout uses viewport-relative pixels. Leave space for the shadow.
            AlertBounds = new RectangleF(centrePoint - _extent * 0.5f - Vector2.One * 4, _extent + Vector2.One * 8);
        }

        public void Received(byte[] data)
        {
            _chat.Received(data);
        }
    }
}
