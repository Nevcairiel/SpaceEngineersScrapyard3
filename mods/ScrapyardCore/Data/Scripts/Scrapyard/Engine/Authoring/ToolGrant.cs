using System;
using Scrapyard.Engine.Commands;

namespace Scrapyard.Engine.Authoring
{
    public interface IToolInventory
    {
        bool Live { get; }
        bool Available { get; }
        bool Empty { get; }
        bool HasRoom { get; }
        void AddOne();
        bool HasOne { get; }
    }

    public static class ToolGrant
    {
        public const string Granted = "Added SY Authoring Tool. Open G and choose Character Tools.";
        public const string Uncertain = "Could not verify the tool grant. Check your inventory.";

        // Recheck even for direct calls to CommandServer.Run. Resolve the body only now.
        public static string Try(ulong caller, Func<ulong, bool> admin, Func<ulong, IToolInventory> resolve)
        {
            if (caller == 0 || !admin(caller)) return CommandChat.AdminsOnly;
            var target = resolve(caller);
            if (target == null || !target.Live) return "Spawn a live character first.";
            if (!target.Available) return "Your character has no inventory.";
            if (!target.Empty) return "You already have the SY Authoring Tool. Open G and choose Character Tools.";
            if (!target.HasRoom) return "Make room in your inventory for the SY Authoring Tool.";
            if (!admin(caller)) return CommandChat.AdminsOnly;
            if (!target.Live) return "Your character changed. Try again.";
            target.AddOne();
            return target.HasOne ? null : Uncertain;
        }
    }
}
