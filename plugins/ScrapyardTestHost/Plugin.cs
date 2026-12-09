using NLog;
using Torch;
using Torch.API;

namespace ScrapyardTestHost
{
    /// <summary>
    /// Makes the dev server usable for Scrapyard test runs. Its one job is in
    /// <see cref="LocalModsPatch"/>.
    /// </summary>
    public class Plugin : TorchPluginBase
    {
        private static readonly Logger Log = LogManager.GetCurrentClassLogger();

        public override void Init(ITorchBase torch)
        {
            base.Init(torch);
            Log.Info("ScrapyardTestHost: active, local mods are allowed on this server");
        }
    }
}
