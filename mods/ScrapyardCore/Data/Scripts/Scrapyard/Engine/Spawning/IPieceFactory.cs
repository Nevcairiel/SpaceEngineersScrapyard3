using Scrapyard.Engine.Planning;

namespace Scrapyard.Engine.Spawning
{
    public enum PieceProgress
    {
        Working,
        InWorld,
        Failed,
    }

    /// <summary>One piece on its way into the world.</summary>
    public interface IPieceHandle
    {
        PieceProgress Progress { get; }

        /// <summary>Why, when it is Failed; in words that follow the structure's key and a colon. Never null then.</summary>
        string Failure { get; }

        /// <summary>Closes the piece's grids, now or when they arrive. Safe in any state.</summary>
        void Discard();

        /// <summary>While true, a piece in the world that is not static is kept where it came, at rest. Safe in any state.</summary>
        bool KeepHeld { get; set; }
    }

    /// <summary>Which piece of which cluster a started piece is, so that its grids can be told when they arrive.</summary>
    public struct PieceTag
    {
        public long Cluster;

        /// <summary>The piece's index in its plan.</summary>
        public int Piece;
    }

    /// <summary>Creates a planned piece's grids. The engine sees the game's spawning through it.</summary>
    public interface IPieceFactory
    {
        /// <summary>Starts creating the piece at its planned place, owned by this identity. It never fails here: a failure is the handle's.</summary>
        IPieceHandle Start(PlannedPiece piece, long owner, PieceTag tag);
    }
}
