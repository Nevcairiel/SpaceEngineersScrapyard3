using Sandbox.ModAPI;
using Scrapyard.Engine.Settings;

namespace Scrapyard.Game.Settings
{
    public static class GameSettingsFile
    {
        public static SettingsFile Load()
        {
            var api = MyAPIGateway.Utilities;
            const string name = SettingsResolution.FileName;
            var type = typeof(ScrapyardSession);
            return SettingsFile.Load(
                () => api.FileExistsInWorldStorage(name, type),
                () => api.ReadBinaryFileInWorldStorage(name, type),
                () => api.WriteBinaryFileInWorldStorage(name, type),
                api.SerializeFromXML<SettingsRoot>);
        }
    }
}
