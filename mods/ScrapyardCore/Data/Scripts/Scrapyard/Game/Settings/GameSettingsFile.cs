using System;
using Sandbox.ModAPI;
using Scrapyard.Engine.Settings;

namespace Scrapyard.Game.Settings
{
    public static class GameSettingsFile
    {
        public static SettingsStore Load(Action<string> log, string name = SettingsResolution.FileName)
        {
            var api = MyAPIGateway.Utilities;
            var type = typeof(ScrapyardSession);
            return new SettingsStore(
                path => api.FileExistsInWorldStorage(path, type),
                path => api.ReadBinaryFileInWorldStorage(path, type),
                path => api.WriteBinaryFileInWorldStorage(path, type),
                path => api.DeleteFileInWorldStorage(path, type),
                api.SerializeFromXML<SettingsRoot>, log, name);
        }
    }
}
