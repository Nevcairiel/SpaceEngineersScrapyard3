using System;
using System.IO;
using System.Threading.Tasks;
using NLog;
using Sandbox.Game.World;
using Torch;
using Torch.API;

namespace ScrapyardTestHost
{
    /// <summary>
    /// Makes the dev server usable for Scrapyard test runs: local mods are let through
    /// (<see cref="LocalModsPatch"/>), and the server is stopped on request, so that the
    /// session's unload runs too.
    /// </summary>
    /// <remarks>
    /// The request is a file in the instance folder that Run-Tests.ps1 writes. What the stop
    /// left is written to Torch's log in one line that starts with "stopped: ", or what is
    /// wrong with the tool's animation layers (<see cref="ToolLayers"/>). Torch stays
    /// up without a session; the script ends the process. A second file asks for the logs to
    /// be written out, for a session that is ended without a stop; it is deleted once they are.
    /// </remarks>
    public class Plugin : TorchPluginBase
    {
        private const string RequestFileName = "ScrapyardStop.request";
        private const string FlushFileName = "ScrapyardFlush.request";
        private const int UpdatesBetweenLooks = 30;

        private static readonly Logger Log = LogManager.GetCurrentClassLogger();

        private string _request;
        private string _flush;
        private int _updates;
        private bool _stopping;

        public override void Init(ITorchBase torch)
        {
            base.Init(torch);
            _request = Path.Combine(torch.Config.InstancePath, RequestFileName);
            _flush = Path.Combine(torch.Config.InstancePath, FlushFileName);
            Log.Info("ScrapyardTestHost: active, local mods are allowed on this server");
        }

        // On the game thread.
        public override void Update()
        {
            if (_stopping || ++_updates % UpdatesBetweenLooks != 0)
                return;

            if (File.Exists(_flush))
            {
                // Torch and the game log through targets that write later.
                LogManager.Flush();
                File.Delete(_flush);
            }

            if (!File.Exists(_request))
                return;

            // First: the script may still have the file open, and then the next look tries again.
            File.Delete(_request);
            _stopping = true;
            Log.Info("ScrapyardTestHost: stop requested");

            // Stop waits for the game thread to end, so it can't be called on it.
            Task.Run(() => Stop());
        }

        private void Stop()
        {
            string left;
            string layers = null;
            bool unloaded = false;
            MySession.OnUnloaded += () => unloaded = true;
            try
            {
                layers = ToolLayers.Problem();
                Torch.Stop();
                left = AfterUnload.WhatIsLeft(unloaded);
            }
            catch (Exception e)
            {
                left = "the stop failed: " + e;
            }

            // The game's own lines first: whoever reads the next line may end the process.
            LogManager.Flush();
            Log.Info("ScrapyardTestHost: stopped: " + (left ?? layers ?? "clean"));
            LogManager.Flush();
        }
    }
}
