using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using Scrapyard.Engine.Authoring;
using Scrapyard.Game.Authoring;
using VRage.Game;
using VRage.Game.ModAPI;

namespace Scrapyard.Game
{
    public sealed partial class ScrapyardSession
    {
        private SelectionAccess _selectionAccess;
        private SelectionService _selection;
        private readonly Guard _selectionGuard = new Guard("authoring selection");

        // The local path has no caller-supplied identity and never consults the signal peer.
        internal SelectionOwner LocalAuthor() => _selectionAccess?.Local();
        internal SelectionOwner GuestAuthor(ulong sender, Guid key) => _selectionAccess?.Guest(sender, key);
        internal SelectionService Selection => _selection;

        private static ulong HostPlayer()
        {
            if (!MyAPIGateway.Session.IsServer || MyAPIGateway.Utilities.IsDedicated) return 0;
            var player = MyAPIGateway.Session.LocalHumanPlayer;
            return player == null || player.IsBot ? 0 : player.SteamUserId;
        }

        private static object LivePlayer(ulong id)
        {
            var local = MyAPIGateway.Session.LocalHumanPlayer;
            if (id == HostPlayer()) return local;
            var players = new List<IMyPlayer>();
            MyAPIGateway.Players.GetPlayers(players, p => p.SteamUserId == id && !p.IsBot);
            return players.Count == 1 ? players[0] : null;
        }

        private void StartSelection()
        {
            _selectionAccess = new SelectionAccess(HostPlayer,
                () => MyAPIGateway.Session.IsServer && MyAPIGateway.Session.OnlineMode != MyOnlineModeEnum.OFFLINE,
                LivePlayer, MyAPIGateway.Session.IsUserAdmin, sender => _link?.Server?.ReportsFor(sender));
            _selection = new SelectionService(new SelectionWorld(_selectionAccess, _world), Content, Tracking.Table);
        }

        private void StopSelection()
        {
            try { _selection?.Unload(); }
            catch (Exception e) { _selectionGuard.Caught(e, _updates); }
            _selection = null;
            _selectionAccess = null;
        }
    }
}
