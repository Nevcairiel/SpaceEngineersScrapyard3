using Scrapyard.Engine.Planning;

namespace Scrapyard.Tests.Content
{
    /// <summary>
    /// Which place a spawn is given, from what its planning said at one place after the other:
    /// the first that takes all of it, or the steepest such place; else the first that takes a
    /// part of it. Places that other spawns of the group have are asked too, as one that would
    /// do better there waits for a later group.
    /// </summary>
    public sealed class PlaceChoice
    {
        private readonly bool _steepest;
        private bool _all, _takenDoes, _takenDoesPartly;

        public PlaceChoice(bool steepest)
        {
            _steepest = steepest;
        }

        /// <summary>The plan at the free place that does best. Null: none takes it.</summary>
        public ClusterPlan Plan { get; private set; }

        public int Place { get; private set; }

        /// <summary>Of the ground under the structure itself, in degrees.</summary>
        public double Slope { get; private set; }

        /// <summary>Why the last place that did not take it did not.</summary>
        public string Rejection { get; private set; }

        /// <summary>No further place can change the choice.</summary>
        public bool IsMade
        {
            get { return _all && !_steepest; }
        }

        /// <summary>Only a place that another spawn has would do, or would do better.</summary>
        public bool Waits
        {
            get { return !_all && (_takenDoes || (Plan == null && _takenDoesPartly)); }
        }

        public void Rejected(string reason)
        {
            Rejection = reason;
        }

        public void Planned(int place, ClusterPlan plan, double slope, bool taken)
        {
            bool all = plan.Dropped.Count == 0;
            if (taken)
            {
                _takenDoes |= all;
                _takenDoesPartly = true;
                return;
            }

            if (Plan != null && (!all || (_all && slope <= Slope)))
                return;
            _all = all;
            Plan = plan;
            Place = place;
            Slope = slope;
        }
    }
}
