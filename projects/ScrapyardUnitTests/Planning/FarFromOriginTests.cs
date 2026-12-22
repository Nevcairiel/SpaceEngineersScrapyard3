using Scrapyard.Engine.Content;
using Scrapyard.Engine.Planning;
using VRageMath;
using Xunit;

namespace Scrapyard.UnitTests.Planning
{
    /// <summary>A plan is the same far from the world's origin (see <see cref="FarRun"/>).</summary>
    public class FarFromOriginTests
    {
        private static FakeTerrain Ground(string kind)
        {
            switch (kind)
            {
                case "slope": return new SlopeTerrain(1.5, new Vector3D(1, 0, 0.4));
                case "ball": return new SphereTerrain(new Vector3D(-20000, -50000, 26000), 60000);
                default: return new FlatTerrain();
            }
        }

        [Theory]
        [InlineData("ScrapyardExample/Farm", "level")]
        [InlineData("ScrapyardExample/Farm", "slope")]
        [InlineData("ScrapyardExample/Farm", "ball")]
        [InlineData("ScrapyardExample/Works", "level")]
        [InlineData("ScrapyardExample/Works", "slope")]
        [InlineData("ScrapyardExample/Works", "ball")]
        [InlineData("ScrapyardExampleAddOn/Paddock", "level")]
        [InlineData("ScrapyardExampleAddOn/Paddock", "slope")]
        [InlineData("ScrapyardExampleAddOn/Paddock", "ball")]
        public void APlanOfAnExampleTheme(string key, string ground)
        {
            ContentRegistry registry = ExampleContent.Load(true);
            RolledCluster rolled = ClusterRoll.Roll(registry, registry.Themes[key], PlanContent.EarthLike, 3);

            FarRun.Check(run =>
            {
                var terrain = new MovedTerrain(Ground(ground), run.By) { Given = point => run.At("ground", point) };
                PlanJob job = PlanRun.ToEnd(rolled, terrain, run.At("site", new Vector3D(0, 300, 0)));

                run.Exact("state", job.State);
                run.Exact("samples", job.Samples);
                if (job.State != PlanState.Planned)
                    return;

                run.Place("site", job.Plan.Site);
                run.Place("centre", job.Plan.Centre);
                run.Direction("up", job.Plan.Up);
                run.Distance("radius", job.Plan.Radius);
                foreach (PlannedPiece piece in job.Plan.Pieces)
                {
                    run.Exact("piece", piece.Structure.Key + " of " + piece.Parent + ", " + piece.Kind);
                    run.Placed(piece.Structure.Key, piece.World);
                }

                foreach (DroppedPiece dropped in job.Plan.Dropped)
                    run.Exact("dropped", dropped.Structure.Key + " of " + dropped.Parent);
            });
        }
    }
}
