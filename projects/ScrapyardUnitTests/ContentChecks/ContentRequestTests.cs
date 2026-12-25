using System;
using System.Linq;
using Scrapyard.Tests.Content;
using Xunit;

namespace Scrapyard.UnitTests.ContentChecks
{
    public class ContentRequestTests
    {
        [Fact]
        public void ReadsEveryKey()
        {
            ContentRequest request = ContentRequest.Parse("Mod=Scrapyard\r\nOnly=(NPC-SY) Hangar #01,Truck\nSteps=measure\n");

            Assert.Equal("Scrapyard", request.Mod);
            Assert.Equal(new[] { "(NPC-SY) Hangar #01", "Truck" }, request.Only.OrderBy(id => id, StringComparer.Ordinal));
            Assert.Equal(new[] { "measure" }, request.Steps.OrderBy(step => step, StringComparer.Ordinal));
        }

        [Fact]
        public void WithoutOnlyAndStepsItIsEveryStructureAndStep()
        {
            ContentRequest request = ContentRequest.Parse("Mod=Scrapyard");

            Assert.Empty(request.Only);
            Assert.Equal(new[] { "clusters", "load", "measure", "pieces", "places", "themes" }, request.Steps.OrderBy(step => step, StringComparer.Ordinal));
            Assert.True(request.Wants("Anything"));
        }

        [Theory]
        [InlineData("rows")]
        [InlineData("tour")]
        public void AWorldToLookAtIsMadeOnlyWhenAskedFor(string step)
        {
            Assert.DoesNotContain(step, ContentRequest.Parse("Mod=Scrapyard").Steps);
            Assert.Contains(step, ContentRequest.Parse("Mod=Scrapyard\nSteps=load," + step).Steps);
        }

        [Fact]
        public void AnEmptyOnlyIsEveryStructure()
        {
            // What the script writes when it is given no structures.
            ContentRequest request = ContentRequest.Parse("Mod=Scrapyard\nOnly=\nSteps=load\n");

            Assert.Empty(request.Only);
            Assert.True(request.Wants("Truck"));
        }

        [Fact]
        public void OnlyTheNamedStructuresAreWanted()
        {
            ContentRequest request = ContentRequest.Parse("Mod=Scrapyard\nOnly=Truck");

            Assert.True(request.Wants("Truck"));
            Assert.False(request.Wants("truck"));
            Assert.False(request.Wants("Hangar"));
        }

        [Theory]
        [InlineData("", "no Mod")]
        [InlineData("Mod=", "no Mod")]
        [InlineData("Steps=load", "no Mod")]
        [InlineData("Mod=A\nPlace=3", "'Place'")]
        [InlineData("Mod=A\nmod=B", "'mod'")]
        [InlineData("Mod=A\nMod=B", "twice")]
        [InlineData("Mod=A\nSteps=load,jump", "'jump'")]
        [InlineData("Mod=A\nSteps=", "''")]
        [InlineData("Mod=A\nOnly", "'Only'")]
        [InlineData("Mod=A\nSteps=rows,tour", "both rows and tour")]
        public void RefusesWhatItCannotRead(string text, string why)
        {
            var refused = Assert.Throws<ArgumentException>(() => ContentRequest.Parse(text));
            Assert.Contains(why, refused.Message);
        }
    }
}
