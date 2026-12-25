using System;

namespace Scrapyard.Engine.Content.Definitions
{
    /// <summary>
    /// One way a structure can lie: a turn from how it stands as built. The frame of the
    /// piece stays level, and its blocks turn in it.
    /// </summary>
    public sealed class PoseDef
    {
        /// <summary>Its place among the poses as written, from 1. One left out keeps its number.</summary>
        public int Number;

        /// <summary>
        /// Degrees, applied in this order about the level axes of the piece's frame. Roll 90
        /// lays the piece on its right side, Pitch 90 stands it on its tail, and Yaw 90 turns it
        /// to the right on the map.
        /// </summary>
        public float Roll, Pitch, Yaw;

        /// <summary>How likely it is among the poses of its structure. Above 0.</summary>
        public float Weight;

        /// <summary>
        /// The structure in this pose, once it is measured: a definition of its own under the
        /// same key, or the structure itself where the pose doesn't turn it.
        /// </summary>
        public StructureDef Structure;

        /// <summary>Whether it stands otherwise than as built.</summary>
        public bool Turned
        {
            get { return Turns(Roll) || Turns(Pitch) || Turns(Yaw); }
        }

        private static bool Turns(float angle)
        {
            return Math.Abs(angle % 360) > 0;
        }

        /// <summary>The same pose for another structure that takes it from the same profile.</summary>
        internal PoseDef ForAnother()
        {
            return new PoseDef { Number = Number, Roll = Roll, Pitch = Pitch, Yaw = Yaw, Weight = Weight };
        }
    }
}
