using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Steamworks;

namespace Scrapyard.Workshop
{
    /// <summary>
    /// Uploads a staged package to an Unlisted item on the Workshop. It knows no item: the id and
    /// the title are arguments. Every mode first compares the package with its manifest, so only
    /// what was looked at can go up. The modes are described in README.md.
    /// </summary>
    internal static class Program
    {
        private const string Usage = "WorkshopUpload <mode> --package <folder> --manifest <SHA-256> [--title <title>] [--id <item>] [--description <text>] [--preview <image>] [--change-note <text file>]";
        private const ERemoteStoragePublishedFileVisibility Unlisted =
            ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityUnlisted;
        private const string AgreementNeeded = "Workshop agreement needed";

        /// <summary>Space Engineers.</summary>
        private static readonly AppId_t Game = new AppId_t(244850);

        /// <summary>The package's folder. The manifest is beside it.</summary>
        private static string _package;
        private static string _manifestHash;
        private static string _title;
        /// <summary>Null leaves the item's description as it is.</summary>
        private static string _description;
        /// <summary>Null leaves the item's preview image as it is.</summary>
        private static string _preview;
        /// <summary>What players read under Change Notes. Null leaves the note of this update empty.</summary>
        private static string _changeNote;

        private static int Main(string[] args)
        {
            try
            {
                Run(args);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.Message);
                return 1;
            }
        }

        private static void Run(string[] args)
        {
            Check(args.Length % 2 == 1, Usage);
            string mode = args[0];
            Check(new[] { "inspect", "verify", "update", "preflight", "allocate", "submit-empty" }.Contains(mode), "Unknown mode: " + mode);
            var options = new Dictionary<string, string>();
            for (int i = 1; i < args.Length; i += 2)
            {
                Check(new[] { "--package", "--manifest", "--title", "--id", "--description", "--preview", "--change-note" }.Contains(args[i]) && !options.ContainsKey(args[i]), Usage);
                options[args[i]] = args[i + 1];
            }
            string Option(string name) => options.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;
            string Needed(string name) => Option(name) ?? throw new InvalidOperationException(mode + " needs " + name);

            _package = Path.GetFullPath(Needed("--package")).TrimEnd('\\');
            _manifestHash = Needed("--manifest");
            InspectPackage();
            if (mode == "inspect") return;

            _title = Needed("--title");
            _description = mode == "submit-empty" ? Needed("--description") : Option("--description");
            _preview = Option("--preview");
            if (_preview != null)
            {
                Check(mode == "update" || mode == "submit-empty", mode + " takes no --preview");
                _preview = Path.GetFullPath(_preview);
                Check(File.Exists(_preview), "No such image: " + _preview);
                Check(new FileInfo(_preview).Length < 1024 * 1024, "The image is not under 1 MB, Steam's limit");
            }
            string noteFile = Option("--change-note");
            if (noteFile != null)
            {
                Check(mode == "update" || mode == "submit-empty", mode + " takes no --change-note");
                // Throws at what isn't UTF-8, as players would see broken characters otherwise.
                _changeNote = File.ReadAllText(Path.GetFullPath(noteFile), new UTF8Encoding(false, true)).Replace("\r\n", "\n").Trim();
                Check(_changeNote.Length > 0, "The change note is empty");
                Check(Encoding.UTF8.GetByteCount(_changeNote) < Constants.k_cchPublishedDocumentChangeDescriptionMax,
                    "The change note is not under " + Constants.k_cchPublishedDocumentChangeDescriptionMax + " bytes, Steam's limit");
            }
            bool creates = mode == "preflight" || mode == "allocate";
            var id = PublishedFileId_t.Invalid;
            if (creates) Check(Option("--id") == null, mode + " is for a new item and takes no --id");
            else
            {
                Check(ulong.TryParse(Needed("--id"), NumberStyles.None, CultureInfo.InvariantCulture, out ulong number) && number > 0, "The id is no number");
                id = new PublishedFileId_t(number);
            }

            Check(SteamAPI.Init(), "Steam not ready");
            try
            {
                Check(SteamUser.BLoggedOn() && SteamUtils.GetAppID() == Game, "Wrong app or offline");
                if (creates)
                {
                    // Beside the package, so that a creation that ended halfway leaves a trace.
                    string idFile = _package + ".id";
                    Check(!File.Exists(idFile), "Already attempted. Do not create another item. See " + idFile);
                    CheckNoneExists();
                    if (mode == "allocate") Allocate(idFile);
                    return;
                }
                if (mode == "submit-empty")
                {
                    var info = ReadItem(id);
                    Check(string.IsNullOrEmpty(info.m_rgchTitle) && info.m_nFileSize == 0, "Not an empty owned item");
                }
                else Verify(id);
                if (mode != "verify") Submit(id);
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
            Check((int)Unlisted == 3, "Unexpected visibility");
            string manifest = _package + ".sha256";
            Check(string.Equals(Digest(manifest), _manifestHash, StringComparison.OrdinalIgnoreCase), "Unexpected manifest");
            var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in File.ReadAllLines(manifest))
            {
                // The hash, two spaces, the path.
                string relative = line.Substring(66);
                string file = Path.GetFullPath(Path.Combine(_package, relative));
                Check(file.StartsWith(_package + @"\", StringComparison.OrdinalIgnoreCase) && listed.Add(file), "Bad path: " + relative);
                Check(!IsLink(file) && Digest(file) == line.Substring(0, 64), "Changed file: " + relative);
            }
            Check(!Directory.GetDirectories(_package, "*", SearchOption.AllDirectories).Any(IsLink), "Folder link");
            Check(listed.SetEquals(Directory.GetFiles(_package, "*", SearchOption.AllDirectories)), "Unlisted file in package");
            Check(listed.Count > 0, "Empty package");
            Console.WriteLine(listed.Count + " checked files in " + _package);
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
            Check(info.m_rgchTitle == _title && info.m_rgchTags.Split(',').Contains("mod"), "Unexpected title or mod tag: " + info.m_rgchTitle + " / " + info.m_rgchTags);
            Check(info.m_eVisibility == Unlisted, "Unexpected visibility: " + info.m_eVisibility);
            // Only the date shows whether an update that timed out arrived.
            Console.WriteLine("Last updated UTC " + new DateTime(1970, 1, 1).AddSeconds(info.m_rtimeUpdated).ToString("s"));
            Console.WriteLine("Verified item " + id + " Unlisted");
        }

        /// <summary>That no item of the owner has the title, or none, as one has whose first submission is missing.</summary>
        private static void CheckNoneExists()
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
                        Check(info.m_rgchTitle != _title, "There is an item with this title: " + info.m_nPublishedFileId);
                        Check(!string.IsNullOrEmpty(info.m_rgchTitle), "There is an item without a title: " + info.m_nPublishedFileId);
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
            Console.WriteLine("No item with this title and none without one");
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
            Check(SteamUGC.SetItemTitle(edit, _title), "Title refused");
            if (_description != null) Check(SteamUGC.SetItemDescription(edit, _description), "Description refused");
            if (_preview != null) Check(SteamUGC.SetItemPreview(edit, _preview), "Preview image refused");
            Console.WriteLine(_changeNote == null ? "No change note" : "Change note:\n" + _changeNote);
            InspectPackage();
            Check(SteamUGC.SetItemContent(edit, _package), "Content refused");
            var sent = Await<SubmitItemUpdateResult_t>(SteamUGC.SubmitItemUpdate(edit, _changeNote));
            Check(sent.m_eResult == EResult.k_EResultOK && sent.m_nPublishedFileId == id, "Submit: " + sent.m_eResult);
            Check(!sent.m_bUserNeedsToAcceptWorkshopLegalAgreement, AgreementNeeded);
            Verify(id);
        }
    }
}
