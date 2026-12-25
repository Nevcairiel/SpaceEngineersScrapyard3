using System;
using System.Linq;
using Scrapyard.Engine.Content.Definitions;
using Scrapyard.Tests;
using Scrapyard.UnitTests.Planning;
using Xunit;

namespace Scrapyard.UnitTests.ContentChecks
{
    public class PrefabMeasuresTextTests
    {
        [Fact]
        public void EachTurnedPoseFollowsItsStructure()
        {
            var content = new PlanContent();
            content.Structure("Barn");
            content.Posed("Car", new PoseDef { Roll = 90, Weight = 1 }, new PoseDef { Weight = 1 }, new PoseDef { Roll = 270, Weight = 1 });
            content.Structure("Silo");

            string[] lines = PrefabMeasuresText.Describe(content.Registry, PlanContent.Mod).Split('\n');

            Assert.Equal(new[] { "Structure T/Barn", "Structure T/Car", "Structure T/Car, pose 1", "Structure T/Car, pose 3", "Structure T/Silo" },
                lines.Where(line => line.StartsWith("Structure ", StringComparison.Ordinal)));

            // A pose has the measures of its own definition: here it is 4 m high as built, and 14 m and 34 m in the poses.
            Assert.Equal(new[] { 4.0, 4, 14, 34, 4 }, lines.Where(line => line.StartsWith("  measured: ", StringComparison.Ordinal)).Select(Height));
        }

        private static double Height(string line)
        {
            string[] corners = line.Substring("  measured: ".Length).Split(new[] { " to " }, StringSplitOptions.None);
            Func<string, double> y = corner => double.Parse(corner.Trim('(', ')').Split(',')[1], System.Globalization.CultureInfo.InvariantCulture);
            return y(corners[1]) - y(corners[0]);
        }
    }
}
