using VRage.Game.Components;
using VRage.Utils;

namespace Scrapyard.Game
{
    /// <summary>The core mod's entry point in a game session.</summary>
    [MySessionComponentDescriptor(MyUpdateOrder.NoUpdate)]
    public class ScrapyardSession : MySessionComponentBase
    {
        public override void LoadData()
        {
            MyLog.Default.WriteLineAndConsole("Scrapyard: core loaded");
        }
    }
}
