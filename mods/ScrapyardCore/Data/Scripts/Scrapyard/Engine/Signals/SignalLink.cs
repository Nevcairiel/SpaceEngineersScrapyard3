using System;
using Scrapyard.Engine.Content;

namespace Scrapyard.Engine.Signals
{
    /// <summary>Operations supplied by the session. A local host request may call back before it returns.</summary>
    public interface ISignalTransport
    {
        ulong LocalPlayerId { get; }
        void Listen(Action<ushort, byte[], ulong, bool> handler);
        void StopListening(Action<ushort, byte[], ulong, bool> handler);
        bool Request(byte[] bytes);
        bool Reply(ulong recipient, byte[] bytes);
    }

    /// <summary>Routes a single session. Only the server knows content. Only a human client owns a view.</summary>
    public sealed class SignalLink
    {
        private readonly ISignalTransport _transport;
        private readonly Action<string> _log;
        private Action<Exception> _caught;
        private ulong _hostId;
        private bool _closed, _firstRequest, _firstSet, _firstReply, _firstBatch;
        private long _tick;

        public SignalServer Server { get; private set; }
        public SignalClient Client { get; private set; }
        public bool Listening { get; private set; }
        public long Replies { get; private set; }

        /// <summary>Pass server settings only on the server. A dedicated server has no local human.</summary>
        public SignalLink(SignalSettings settings, ContentRegistry content, bool dedicated,
            ISignalTransport transport, Action<string> log, Action<Exception> caught)
        {
            _transport = transport;
            _log = log;
            _caught = caught;
            if (settings != null)
                Server = new SignalServer(settings, content, Reply, log);
            if (!dedicated)
                Client = new SignalClient(Request, log);
        }

        public void Update()
        {
            if (_closed)
                return;
            _tick++;
            if (!Listening)
            {
                _transport.Listen(Receive);
                Listening = true;
                Log("listening on " + SignalWire.Channel + ", server=" + (Server != null) + ", client=" + (Client != null));
            }
            if (Client == null)
                return;
            if (Server != null && _hostId == 0)
            {
                _hostId = _transport.LocalPlayerId;
                if (_hostId == 0)
                    return;
            }
            Client.Update();
        }

        private bool Request(byte[] bytes)
        {
            if (!_firstRequest)
            {
                _firstRequest = true;
                Log("registering");
            }
            try
            {
                return _transport.Request(bytes);
            }
            catch (Exception e)
            {
                _caught(e);
                return false;
            }
        }

        private void Receive(ushort channel, byte[] bytes, ulong sender, bool fromServer)
        {
            if (_closed || !Listening)
                return;
            try
            {
                if (Server != null)
                {
                    // Host replies bypass the game. The handler on any server accepts requests only.
                    Server.Receive(channel, bytes, sender, fromServer, _hostId);
                }
                else
                    Accept(channel, bytes, fromServer);
            }
            catch (Exception e)
            {
                _caught(e);
            }
        }

        private bool Reply(ulong recipient, byte[] bytes)
        {
            if (_closed || !Listening)
                return false;
            Replies++;
            if (!_firstReply)
            {
                _firstReply = true;
                Log("first registration reply, local=" + (recipient == _hostId));
            }
            if (!_firstBatch && bytes[5] == (byte)SignalKind.Part)
            {
                _firstBatch = true;
                Log("first live set, first packet bytes=" + bytes.Length);
            }
            try
            {
                if (recipient != _hostId)
                    return _transport.Reply(recipient, bytes);
                Accept(SignalWire.Channel, bytes, true);
                return true;
            }
            catch (Exception e)
            {
                _caught(e);
                return false;
            }
        }

        private void Accept(ushort channel, byte[] bytes, bool fromServer)
        {
            bool waiting = !Client.Enabled.HasValue;
            Client.Receive(channel, bytes, fromServer);
            if (waiting && Client.Enabled.HasValue)
                Log("registered, enabled=" + Client.Enabled.Value);
            if (!_firstSet && Client.Markers != null)
            {
                _firstSet = true;
                Log("first complete set, markers=" + Client.Markers.Length);
            }
        }

        private void Log(string message)
        {
            _log("Scrapyard: signals: tick " + _tick + " " + message);
        }

        public void Unload()
        {
            if (_closed)
                return;
            _closed = true;
            if (Client != null)
                Client.Unload();
            if (Server != null)
                Server.Unload();
            Client = null;
            Server = null;
            _caught = null;
            if (Listening)
            {
                Listening = false;
                _transport.StopListening(Receive);
            }
        }
    }
}
