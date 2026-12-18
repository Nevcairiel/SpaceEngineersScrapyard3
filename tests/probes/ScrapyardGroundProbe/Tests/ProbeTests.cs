using GroundProbe;
using Xunit;

namespace Scrapyard.UnitTests
{
    public class ProbeTests
    {
        [Fact] public void Witness() => RevisionProof.Witness();
        [Fact] public void Support() => RevisionProof.Support();
        [Fact] public void Copy() => RevisionProof.Copy();
        [Fact] public void Expiry() => RevisionProof.Expiry();
        [Fact] public void Reapply() => ProbeProof.Transitions();
        [Fact] public void Codec() => ProbeProof.Packets();
        [Fact] public void Ordering() => ProbeProof.Delivery();
        [Fact] public void Backlog() => ProbeProof.Queue();
        [Fact] public void Session() => ProbeProof.Endpoints();
        [Fact] public void Spheres() => ProbeProof.MissingMap();
    }
}
