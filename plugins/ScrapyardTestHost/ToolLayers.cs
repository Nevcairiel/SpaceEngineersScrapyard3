using System.Collections.Generic;
using System.Linq;
using Sandbox.Definitions;
using VRage.Game;
using VRage.Game.Definitions.Animation;
using VRage.Utils;

namespace ScrapyardTestHost
{
    /// <summary>
    /// Whether the game added the authoring tool's animation layers to its own controllers.
    /// Asked from here, as a mod may not read a controller.
    /// </summary>
    internal static class ToolLayers
    {
        private const string Tool = "SYAuthoringTool";
        private static readonly string[] Controllers = { "Default_Astronaut", "Default_Astronaut_Female" };
        private static readonly string[] Ours = { "SYAuthoringTool_Arm", "SYAuthoringTool_Fingers" };

        // The game's layers and machines that ours lie on.
        private static readonly string[] Layers = { "Body", "WobblyFingersFix", "RightHand", "RightFingers" };
        private static readonly string[] Machines = { "SMBody", "SMWobblyFingersFix", "SMRightHand", "SMRightFingers" };

        /// <summary>One line that says what is wrong, or null; also in a world without the tool.</summary>
        public static string Problem()
        {
            var tool = new MyDefinitionId(typeof(MyObjectBuilder_PhysicalGunObject), Tool);
            MyPhysicalItemDefinition item;
            if (!MyDefinitionManager.Static.TryGetPhysicalItemDefinition(tool, out item))
                return null;

            foreach (string name in Controllers)
            {
                var controller = MyDefinitionManager.Static.GetDefinition<MyAnimationControllerDefinition>(MyStringHash.GetOrCompute(name));
                if (controller == null)
                    return "the game has no animation controller " + name;
                List<string> layers = controller.Layers.ConvertAll(layer => layer.Name);
                List<string> machines = controller.StateMachines.ConvertAll(machine => machine.Name);
                if (!Layers.All(layers.Contains) || !Machines.All(machines.Contains))
                    return name + " lost layers of the game: " + string.Join(", ", layers);
                if (!Ours.All(machines.Contains) || !layers.Skip(layers.Count - Ours.Length).SequenceEqual(Ours))
                    return name + " doesn't end with the tool's layers: " + string.Join(", ", layers);
            }

            return null;
        }
    }
}
