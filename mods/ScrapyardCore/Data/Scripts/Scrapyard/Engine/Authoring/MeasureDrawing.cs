using System;
using VRageMath;

namespace Scrapyard.Engine.Authoring
{
    // A snapshot in piece coordinates. Neither world motion nor a later edit changes the pin.
    public sealed class MeasureDrawing
    {
        public readonly MatrixD ToPiece;
        public readonly BoundingBox Box, MeasuredBox;
        private readonly long[] _ids;
        public int Count => _ids.Length;
        public long Member(int index) => _ids[index];
        public bool Contains(long id) => Array.BinarySearch(_ids, id) >= 0;

        public MeasureDrawing(MatrixD local, BoundingBox box, BoundingBox measured, long[] members)
        {
            ToPiece = local;
            Box = box;
            MeasuredBox = measured;
            _ids = (long[])members.Clone();
        }

        internal static MeasureDrawing Capture(LivePiece piece)
        {
            var pose = piece.Pose;
            var ids = new long[piece.Count];
            for (int i = 0; i < ids.Length; i++) ids[i] = piece.Member(i);
            return new MeasureDrawing(pose.Measure.Grids[pose.Reference].ToPiece,
                pose.Measure.Box, pose.Measure.MeasuredBox, ids);
        }

        private static bool Valid(BoundingBox b)
        {
            return b.Min.IsValid() && b.Max.IsValid() &&
                b.Min.X <= b.Max.X && b.Min.Y <= b.Max.Y && b.Min.Z <= b.Max.Z;
        }

        internal bool Valid(MeasureRole role, MeasureDrawing other = null)
        {
            MatrixD rigid;
            if (Count != role.Count || !PiecePose.Rigid(ToPiece, out rigid) || !Valid(Box) || !Valid(MeasuredBox))
                return false;
            for (int i = 0; i < Count; i++)
                if (_ids[i] == 0 || i > 0 && _ids[i] <= _ids[i - 1] || other != null && other.Contains(_ids[i]))
                    return false;
            return Contains(role.Hit) && Contains(role.Reference);
        }

        internal bool SameMembers(MeasureDrawing other)
        {
            if (Count != other.Count) return false;
            for (int i = 0; i < Count; i++) if (_ids[i] != other._ids[i]) return false;
            return true;
        }

        public bool Recover(MatrixD reference, out MatrixD world)
        {
            return PiecePose.Recover(ToPiece, reference, "Preview", out world) == null;
        }
    }
}
