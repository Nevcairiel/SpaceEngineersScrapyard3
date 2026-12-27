# Uploading a mod to the Workshop

Puts a mod on an **Unlisted** item of the Workshop: a new item or an update of one. The tool can't make an item public.
It knows no item. The id and the title are given each time.

`tools/Publish-Mod.ps1` stages the mod, then builds and runs the program in this folder. Use the script, not the program.

- [What it needs](#what-it-needs)
- [Update an item](#update-an-item)
- [Make a new item](#make-a-new-item)
- [Modes](#modes)
- [After a timeout or an error](#after-a-timeout-or-an-error)
- [How it works](#how-it-works)

For Scrapyard read [the rules](../../docs/Testing.md#workshop) first. The ids and titles of its items are there too.

## What it needs

- The game, for Steam's libraries in its `Bin64`. The path is `SpaceEngineersBin` in `Directory.Build.props`.
- The .NET SDK and git. The mod has to be in a git repository, which can be any.
- The Steam client, running and signed in as the owner of the item. `stage` and `inspect` work without it.

## Update an item

Run these from the root of this repository. `<package>` is a folder that doesn't exist yet, outside the repositories, such
as `C:\Temp\Core`.

1. Commit the mod. The package is taken from the last commit, and changes since then are left out.
2. Stage it. This lists the files and prints the SHA-256 of the manifest. Look through the list.

       powershell -File tools\Publish-Mod.ps1 -Mode stage -Mod <folder of the mod> -Package <package>

3. Check the item. This only reads it. The title has to be the one the item has, so that a wrong id is noticed.

       powershell -File tools\Publish-Mod.ps1 -Mode verify -Package <package> -Approved <SHA-256> -Id <id> -Title "<title>"

4. Write what players should know about the update into a text file in UTF-8. Steam shows it under Change Notes, and it
   can have line breaks, quotes and [Steam's
   formatting](https://steamcommunity.com/comment/Recommendation/formattinghelp).
5. Upload the package with the same command, `-Mode update` and `-ChangeNote <text file>`. The last line must be
   `Verified item <id> Unlisted`. Without `-ChangeNote` the note of this update stays empty.

With `-Description "<text>"` an update also replaces the description. Without it the item keeps its own.
`-Preview <image>` does the same for the preview image: a JPG, PNG or GIF
[under 1 MB](https://partner.steamgames.com/doc/api/ISteamUGC#SetItemPreview).

## Make a new item

1. Stage the mod as above.
2. Look whether an item is there already, then make an empty one. It prints the id and writes it into `<package>.id`.

       powershell -File tools\Publish-Mod.ps1 -Mode preflight -Package <package> -Approved <SHA-256> -Title "<title>"
       powershell -File tools\Publish-Mod.ps1 -Mode allocate -Package <package> -Approved <SHA-256> -Title "<title>"

3. **Write the id down where it is kept,** before anything else.
4. Fill the item. This sets its title, description, tag and visibility too, and the preview image with
   `-Preview <image>`.

       powershell -File tools\Publish-Mod.ps1 -Mode submit-empty -Package <package> -Approved <SHA-256> -Id <id> -Title "<title>" -Description "<text>"

## Modes

| Mode | What it does | Needs, besides `-Package` |
| --- | --- | --- |
| `stage` | Makes the package with the `.sbcB5` files of its prefabs, and its manifest, then `inspect` | `-Mod` |
| `inspect` | Compares the package with its manifest. Every mode does this first | `-Approved` |
| `verify` | Reads the item: id, game, owner, title, tag `mod`, Unlisted. Prints when it was last updated. It says nothing about the content | `-Approved -Id -Title` |
| `update` | `verify`, then submits visibility, tag, title, description and preview image if given, and content, with the change note, then `verify` again | `-Approved -Id -Title` |
| `preflight` | For a new item: none of the owner's items has the title, and none is without one | `-Approved -Title` |
| `allocate` | `preflight`, then makes an empty item. Uploads nothing | `-Approved -Title` |
| `submit-empty` | The first submission, only for an own item without title and content | `-Approved -Id -Title -Description` |

- The script ends with 0 when it did what was asked, and with 1 when it refused or failed.
- `update` and `submit-empty` are refused while `Torch.Server` runs.
- A text with a `"` in it or a `\` at its end is refused, as PowerShell 5 passes it on wrongly.

## After a timeout or an error

The tool waits 90 seconds for each answer of Steam, then says
`Steam callback failed or timed out. Inspect the item before retrying.` Steam may have done the work all the same.

- **Never repeat a creation** (`allocate`).
- **An empty `<package>.id` means** that a creation was tried and its result was not recorded. An item may exist.
  `allocate` writes the empty file before it asks Steam for the item, and the id into it afterwards. `preflight` and
  `allocate` then refuse with `Already attempted. Do not create another item.`
- **Don't delete that file or stage elsewhere to get on.** Look through your Workshop items first, also for one without a
  title. If the item is there, take its id and go on with `submit-empty`. Only when it is certain that there is none may
  the file go.
- **After a timeout in `update`,** run `verify` before anything else. It passes with the old content too. Only the date
  it prints and the hashes of a fresh download show whether the new content arrived. If it did not, `update` can be
  repeated for the same package.
- **After a timeout in `submit-empty`,** run `verify`. If it passes, the submission arrived, and `submit-empty` would
  now refuse because the item has a title. Go on with `update`.
- `Workshop agreement needed` means that the owner has to accept Steam's Workshop agreement. In `allocate` the id is
  already recorded then: don't create again.

## How it works

- The package has the files of the mod that git tracks, without `.gitkeep` and `modinfo.sbmi`.
- **Each prefab file gets a fresh `.sbcB5` beside it,** the binary copy that the game reads in its place. Players have
  an old one from the version before, and Steam only replaces what the package has. `projects/PrefabCaches` writes them
  with the game's own code and without starting the game. If one fails, `stage` deletes the package it was making and
  refuses.
- The manifest is `<package>.sha256`, beside the package and not in it. It has one line for each file: the SHA-256, two
  spaces, the path in the package. `-Approved` is the SHA-256 of the manifest itself. The program refuses a changed file,
  a file that is not in the manifest, and a link. It compares again right before the content goes up.
- **Why it sets Unlisted before any content:** Steam gives out the id before it takes visibility and content
  ([sequence](https://partner.steamgames.com/doc/features/workshop/implementation)), and does not say which visibility
  the empty item has. So the tool sets it and checks that this was accepted
  ([`SetItemVisibility`](https://partner.steamgames.com/doc/api/ISteamUGC#SetItemVisibility)).
- The tag of a mod in the Workshop is `mod` (read in the game's code).
- Account ids are masked in what the script prints.
