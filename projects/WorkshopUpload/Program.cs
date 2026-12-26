using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;
using Steamworks;

namespace Scrapyard.Workshop
{
    /// <summary>
    /// Uploads a staged package to its test item on the Workshop. Every mode first compares the
    /// package with its manifest, so only what was looked at can go up. The modes are described
    /// in docs/notes/testing.md.
    /// </summary>
    internal static class Program
    {
        private const ERemoteStoragePublishedFileVisibility Unlisted =
            ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityUnlisted;
        private const string AppId = "244850";
        private const string TestSuffix = " (development test)";
        private const string ProbeId = "3855806580";
        private const string ProbeTitle = "Scrapyard Signal Probe" + TestSuffix;
        private const string Description = "Scrapyard development testing only. Use with the matching core and example test items in a disposable creative world.";
        private const string AgreementNeeded = "Workshop agreement needed";

        private static readonly AppId_t Game = new AppId_t(uint.Parse(AppId));

        private static string _title;
        /// <summary>The package's folder.</summary>
        private static string _package;
        private static string _manifest;
        private static string _manifestHash;

        private static int Main(string[] args)
        {
            try
            {
                Check(args.Length == 5, "mode, registry, item name, staging root, manifest SHA256 required");
                Run(args[0], Path.GetFullPath(args[1]), args[2], args[3], args[4]);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.Message);
                return 1;
            }
        }

        private static void Run(string mode, string registry, string name, string stagingRoot, string manifestHash)
        {
            Check(name == "ScrapyardCore" || name == "ScrapyardExample", "Wrong item");
            _package = Path.GetFullPath(Path.Combine(stagingRoot, name));
            _manifest = _package + ".sha256";
            _manifestHash = manifestHash;

            var json = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(registry));
            var entry = (Dictionary<string, object>)((Dictionary<string, object>)json["items"])[name];
            _title = (string)entry["title"];
            string recorded = (string)entry["publishedFileId"];
            Check((string)json["appId"] == AppId && (string)json["visibility"] == "Unlisted" &&
                _title == (name == "ScrapyardCore" ? "Scrapyard Core" : "Scrapyard Example") + TestSuffix, "Unexpected registry");

            InspectPackage();
            if (mode == "inspect") return;

            Check(SteamAPI.Init(), "Steam not ready");
            try
            {
                Check(SteamUser.BLoggedOn() && SteamUtils.GetAppID() == Game, "Wrong app or offline");
                // The probe's item is known to be ours. If it isn't found as it should be, this is
                // the wrong account, or Steam doesn't tell the truth about an item.
                var probe = ReadItem(new PublishedFileId_t(ulong.Parse(ProbeId)));
                Check(probe.m_eVisibility == Unlisted && probe.m_rgchTitle == ProbeTitle, "Probe ownership or visibility mismatch");

                // Beside the registry, so that a creation that ended halfway is never repeated.
                string idFile = Path.Combine(Path.GetDirectoryName(registry), name + "-test-id.txt");
                if (mode == "preflight" || mode == "allocate")
                {
                    Check(recorded == null && !File.Exists(idFile), "Already attempted or recorded. Do not create another item.");
                    CheckTitleIsFree();
                    if (mode == "allocate") Allocate(idFile);
                    return;
                }

                Check(recorded != null && recorded != ProbeId && File.ReadAllText(idFile).Trim() == recorded,
                    "Registry and local item record must agree");
                var id = new PublishedFileId_t(ulong.Parse(recorded));
                switch (mode)
                {
                    case "verify":
                        Verify(id);
                        break;
                    case "update":
                        Verify(id);
                        Submit(id);
                        break;
                    case "submit-empty":
                        var info = ReadItem(id);
                        Check(string.IsNullOrEmpty(info.m_rgchTitle) && info.m_nFileSize == 0, "Not an empty owned item");
                        Submit(id);
                        break;
                    default:
                        throw new InvalidOperationException("Unknown operation");
                }
            }
            finally
            {
                SteamAPI.Shutdown();
            }
        }

        private static void Check(bool ok, string error)
        {
            if (!ok) throw new InvalidOperationException(error);
        }

        // --- The package ---

        private static string Digest(string file)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(file))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        private static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

        private static void InspectPackage()
        {
            Check((int)Unlisted == 3 && Digest(_manifest) == _manifestHash, "Unexpected manifest or visibility");
            var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in File.ReadAllLines(_manifest))
            {
                // The hash, two spaces, the path.
                string relative = line.Substring(66);
                string file = Path.GetFullPath(Path.Combine(_package, relative));
                Check(file.StartsWith(_package + @"\", StringComparison.OrdinalIgnoreCase) && listed.Add(file), "Bad path: " + relative);
                Check(!IsLink(file) && Digest(file) == line.Substring(0, 64), "Changed file: " + relative);
            }
            Check(!Directory.GetDirectories(_package, "*", SearchOption.AllDirectories).Any(IsLink), "Folder link");
            Check(listed.SetEquals(Directory.GetFiles(_package, "*", SearchOption.AllDirectories)), "Unlisted file in package");
            Console.WriteLine(_title + ": " + listed.Count + " checked files; Unlisted, tag mod");
        }

        // --- Steam ---

        private static T Await<T>(SteamAPICall_t call) where T : struct
        {
            Check(call != SteamAPICall_t.Invalid, "Invalid Steam call");
            bool done = false, failed = false;
            T value = default(T);
            using (var result = CallResult<T>.Create((response, io) => { value = response; failed = io; done = true; }))
            {
                result.Set(call);
                var limit = DateTime.UtcNow.AddSeconds(90);
                while (!done && DateTime.UtcNow < limit)
                {
                    SteamAPI.RunCallbacks();
                    Thread.Sleep(20);
                }
                Check(done && !failed, "Steam callback failed or timed out. Inspect the item before retrying.");
            }
            return value;
        }

        private static SteamUGCDetails_t ReadItem(PublishedFileId_t id)
        {
            var info = Await<SteamUGCRequestUGCDetailsResult_t>(SteamUGC.RequestUGCDetails(id, 0)).m_details;
            Check(info.m_eResult == EResult.k_EResultOK, "Item query: " + info.m_eResult);
            Check(info.m_nPublishedFileId == id && info.m_nConsumerAppID == Game &&
                info.m_ulSteamIDOwner == SteamUser.GetSteamID().m_SteamID, "Unexpected item, app or owner");
            return info;
        }

        private static void Verify(PublishedFileId_t id)
        {
            var info = ReadItem(id);
            Check(info.m_rgchTitle == _title && info.m_rgchTags.Split(',').Contains("mod"), "Unexpected title or mod tag");
            Check(info.m_eVisibility == Unlisted, "Unexpected visibility: " + info.m_eVisibility);
            // Only the date shows whether an update that timed out arrived.
            Console.WriteLine("Last updated UTC " + new DateTime(1970, 1, 1).AddSeconds(info.m_rtimeUpdated).ToString("s"));
            Console.WriteLine("Verified item " + id + " Unlisted");
        }

        private static void CheckTitleIsFree()
        {
            uint read = 0;
            for (uint page = 1; ; page++)
            {
                var query = SteamUGC.CreateQueryUserUGCRequest(SteamUser.GetSteamID().GetAccountID(), EUserUGCList.k_EUserUGCList_Published,
                    EUGCMatchingUGCType.k_EUGCMatchingUGCType_Items, EUserUGCListSortOrder.k_EUserUGCListSortOrder_CreationOrderDesc, Game, Game, page);
                try
                {
                    var response = Await<SteamUGCQueryCompleted_t>(SteamUGC.SendQueryUGCRequest(query));
                    Check(response.m_eResult == EResult.k_EResultOK, "Published item query failed: " + response.m_eResult);
                    for (uint i = 0; i < response.m_unNumResultsReturned; i++)
                    {
                        Check(SteamUGC.GetQueryUGCResult(query, i, out var info), "Item list read failed");
                        Check(info.m_rgchTitle != _title, "Item exists, resolve registry first: " + info.m_nPublishedFileId);
                    }
                    read += response.m_unNumResultsReturned;
                    if (read >= response.m_unTotalMatchingResults) break;
                    Check(response.m_unNumResultsReturned > 0, "Incomplete published item list");
                }
                finally
                {
                    SteamUGC.ReleaseQueryUGCRequest(query);
                }
            }
            Console.WriteLine("No existing test item with this title");
        }

        private static void Allocate(string idFile)
        {
            // Empty until Steam has answered: whatever happens in between, the attempt is on record.
            using (File.Open(idFile, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            var created = Await<CreateItemResult_t>(SteamUGC.CreateItem(Game, EWorkshopFileType.k_EWorkshopFileTypeCommunity));
            Check(created.m_eResult == EResult.k_EResultOK, "Creation: " + created.m_eResult);
            File.WriteAllText(idFile, created.m_nPublishedFileId.m_PublishedFileId.ToString());
            Console.WriteLine("Allocated " + created.m_nPublishedFileId);
            Check(!created.m_bUserNeedsToAcceptWorkshopLegalAgreement, AgreementNeeded);
        }

        private static void Submit(PublishedFileId_t id)
        {
            var edit = SteamUGC.StartItemUpdate(Game, id);
            Check(edit != UGCUpdateHandle_t.Invalid, "Invalid update handle");
            // Before the content: an empty item's visibility isn't known.
            Check(SteamUGC.SetItemVisibility(edit, Unlisted), "Unlisted setting refused");
            Check(SteamUGC.SetItemTags(edit, new[] { "mod" }), "Mod tag refused");
            Check(SteamUGC.SetItemTitle(edit, _title) && SteamUGC.SetItemDescription(edit, Description), "Metadata refused");
            InspectPackage();
            Check(SteamUGC.SetItemContent(edit, _package), "Content refused");
            var sent = Await<SubmitItemUpdateResult_t>(SteamUGC.SubmitItemUpdate(edit, "Scrapyard development test build"));
            Check(sent.m_eResult == EResult.k_EResultOK && sent.m_nPublishedFileId == id, "Submit: " + sent.m_eResult);
            Check(!sent.m_bUserNeedsToAcceptWorkshopLegalAgreement, AgreementNeeded);
            Verify(id);
        }
    }
}
