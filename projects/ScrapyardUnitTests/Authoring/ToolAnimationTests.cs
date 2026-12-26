using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Scrapyard.UnitTests.Authoring
{
    /// <summary>
    /// The files that hold the authoring tool in the hand name each other and the game's
    /// clips by text alone, and nothing complains about a wrong name.
    /// </summary>
    public class ToolAnimationTests
    {
        private static string Core => Path.Combine(RepositoryPaths.Root, "mods", "ScrapyardCore", "Data");

        private static readonly XDocument Animation = XDocument.Load(Path.Combine(Core, "Authoring", "SYAuthoringToolAnimation.sbc"));

        private static string Subtype
        {
            get
            {
                string code = File.ReadAllText(Path.Combine(Core, "Scripts", "Scrapyard", "Game", "Authoring", "AuthoringTool.cs"));
                return Regex.Match(code, "const string Subtype = \"([^\"]+)\"").Groups[1].Value;
            }
        }

        [Fact]
        public void The_items_and_categories_have_the_subtype_of_the_code()
        {
            XDocument tool = XDocument.Load(Path.Combine(Core, "Authoring", "SYAuthoringTool.sbc"));
            string[] items = tool.Descendants().Where(e => e.Name == "PhysicalItem" || e.Name == "HandItem").Elements()
                .Where(e => e.Name == "Id" || e.Name == "PhysicalItemId").Select(e => (string)e.Attribute("Subtype")).ToArray();
            Assert.Equal(new[] { Subtype, Subtype, Subtype }, items);
            string[] listed = tool.Descendants("ItemIds").Elements().Select(e => e.Value).ToArray();
            Assert.Equal(new[] { "PhysicalGunObject/" + Subtype, "PhysicalGunObject/" + Subtype }, listed);
        }

        // MyCharacter sets the variable, in lower case.
        [Fact]
        public void Every_machine_waits_for_the_tools_variable()
        {
            foreach (XElement machine in Animation.Descendants("StateMachines").Elements())
            {
                List<XElement> on = Way(machine, "Nothing", "Hold");
                List<XElement> off = Way(machine, "Hold", "Nothing");
                Assert.Equal(new[] { Subtype.ToLowerInvariant() + " Equal 1", "firstperson Equal 1" }, on.Single().Elements().Select(Text));
                Assert.Equal(new[] { Subtype.ToLowerInvariant() + " Equal 0", "firstperson Equal 0" }, off.SelectMany(c => c.Elements()).Select(Text));
                Assert.Equal(2, off.Count); // Either is enough to let go.
            }
        }

        // A layer or a machine with the name of another one replaces it.
        [Fact]
        public void Both_controllers_get_the_same_layers_with_names_of_our_own()
        {
            XElement[] controllers = Animation.Root.Elements("Definition").ToArray();
            Assert.Equal(new[] { "Default_Astronaut", "Default_Astronaut_Female" }, controllers.Select(c => (string)c.Element("Id").Attribute("Subtype")));
            foreach (XElement controller in controllers)
            {
                var expected = new[] { Subtype + "_Arm", Subtype + "_Fingers" };
                Assert.Equal(expected, controller.Element("Layers").Elements().Select(l => l.Element("Name").Value));
                Assert.Equal(expected, controller.Element("Layers").Elements().Select(l => l.Element("StateMachine").Value));
                Assert.Equal(expected, controller.Element("StateMachines").Elements().Select(m => m.Element("Name").Value));
            }

            string[] clips = Clips(controllers[0]);
            Assert.Equal(8, clips.Length);
            Assert.Equal(clips.Select(c => c.Replace(@"Animations\", @"Animations\Female\")), Clips(controllers[1]));
        }

        // The game's camera of a crouching character is a layer below ours.
        [Fact]
        public void No_layer_holds_the_head()
        {
            Assert.Equal(4, Animation.Descendants("BoneMask").Count());
            foreach (XElement mask in Animation.Descendants("BoneMask"))
                Assert.True(mask.Value.Split(' ').All(bone => bone.StartsWith("SE_RigR_") || bone.StartsWith("SE_RigRCollarbone") ||
                    bone.StartsWith("SE_RigRForearm") || bone == "SE_RigRPalm" || bone.StartsWith("SE_RigRUp")), mask.Value);
        }

        private static string[] Clips(XElement controller) => controller.Descendants("PathToModel").Select(e => e.Value).ToArray();

        private static List<XElement> Way(XElement machine, string from, string to) =>
            machine.Element("Transitions").Elements().Single(t => (string)t.Attribute("From") == from && (string)t.Attribute("To") == to)
                .Element("Conditions").Elements().ToList();

        private static string Text(XElement condition) =>
            (string)condition.Attribute("Lhs") + " " + (string)condition.Attribute("Op") + " " + (string)condition.Attribute("Rhs");
    }
}
