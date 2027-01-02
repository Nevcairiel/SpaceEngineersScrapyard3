# Commands, settings, logs and reports

What was learned about the chat commands and their way over the network, the world settings and their file, the logs and
the reports. What an admin types, sees and has to do is in the [wiki](../../wiki/Home.md). Why it is so is in [the
design](../Design.md#10-configuration-and-admin).

What is said of the game was read in version 01_211_019 for the chat sender and its time, the HUD notification, coloured
chat, `IsUserAdmin` and the files in world storage. For the rest the version wasn't noted.

- [The way of a command](#the-way-of-a-command)
  - [Ticket and packet](#ticket-and-packet)
  - [Who may](#who-may)
  - [When the engine is not running](#when-the-engine-is-not-running)
- [Replies](#replies)
  - [Size and grouping](#size-and-grouping)
  - [How a reply is written](#how-a-reply-is-written)
  - [Errors and warnings](#errors-and-warnings)
  - [What the game's chat offers](#what-the-games-chat-offers)
  - [The alert on the screen](#the-alert-on-the-screen)
- [The command catalogue](#the-command-catalogue)
- [Places, ids and bearings](#places-ids-and-bearings)
  - [Where a cluster goes](#where-a-cluster-goes)
  - [GPS entries](#gps-entries)
  - [Ids and names](#ids-and-names)
  - [Bearings](#bearings)
  - [Lists and repeats](#lists-and-repeats)
  - [Director status](#director-status)
- [World settings](#world-settings)
  - [Adding a setting](#adding-a-setting)
  - [Why the limits are what they are](#why-the-limits-are-what-they-are)
  - [Reading the file](#reading-the-file)
  - [Changing a setting in chat](#changing-a-setting-in-chat)
  - [Editing the XML](#editing-the-xml)
  - [Saving safely](#saving-safely)
  - [Recovery at the start](#recovery-at-the-start)
  - [Where a content value comes from](#where-a-content-value-comes-from)
- [Logs](#logs)
  - [Which line goes where](#which-line-goes-where)
  - [The world log](#the-world-log)
  - [When something throws](#when-something-throws)
- [Reports](#reports)
  - [The way of a report](#the-way-of-a-report)
  - [What a report leaves out](#what-a-report-leaves-out)
  - [Three rules that look odd](#three-rules-that-look-odd)
  - [The notice on joining](#the-notice-on-joining)
- [Left on purpose](#left-on-purpose)

## The way of a command

- **The client.** `CommandClient` exists wherever a player can type, so not on a dedicated server. It hears every typed
  line through `MyAPIGateway.Utilities.MessageEntered`. It takes a line that starts with `/sy` as a word of its own out
  of the chat (`sendToOthers = false`), which works as `MyAPIUtilities` passes that flag by reference. The game handles
  its built-in chat commands before it raises `MessageEntered`.
- **The client reads the line, then sends the original text.** `CommandChat.Entered` parses it with the same
  `AdminCommands.TryParse` as the server. It needs that to choose the way, not to refuse anything. The text goes to the
  server with `SendMessageToServer` on channel 21337 (`CommandServer.Channel`), and the server reads it again.
- **Not every command goes that way.** Reports, Measure, Ground and Loot go over channel 21341, as they need a request
  number, the camera or the clipboard. `CommandChat.BindAuthoring` wires them. If one of them still comes in as text on
  21337, the server only answers that it needs a current client.
- **All that write to the clipboard have to agree on which request is the latest.** So a new copy command and a wrong
  command cancel the copies of the others (`Invalid`, `Copy`, `Measure` and `Ground` in `BindAuthoring`).
- **The reply.** `CommandServer.Receive` gets the sender's id. The session sends each message back with `SendMessageTo`
  to that one player.
- **On a host the reply is shown directly, not sent.** The game would hand a message to its own machine to the same
  handler, and that takes it for a command.
- **The handler is registered in the first update,** not in `LoadData`. The game takes message handlers only on its
  update thread.
- **A command never meets the director in the middle of a run.** The game processes network messages and chat before the
  session's update (read).
- **The chat field takes 4096 characters** with Steam's networking. It asks the networking service. EOS gives 128 and
  the null service 512 (read).
- **A failed send** puts the flag for a pending request back as it was, and shows one local error. On a host the answer
  can arrive inside the send, and the send can then still report a failure. In that case no error is shown.
- **The session makes the director before the command server,** each in a guard of its own. A director that can't start
  leaves the commands running. If the command server can't be made, the whole engine is taken down again, the director
  too.

### Ticket and packet

A message is a ticket, a line break and the text, as UTF-8 (`CommandWire`).

- **The ticket** is a random number that the client makes up for its session. The server sends it back with each message
  of an answer, except the fixed refusal.
- **`fromServer` is not enough.** By the game's code a client's `SendMessageToOthers` is passed on by the server, and
  the other clients' handlers get it with `fromServer` true. Without the ticket a changed client could make every other
  client show any text as the engine's.
- **The ticket is two draws of one `Random`,** so 32 bits at most, not the 64 that its 16 characters suggest.
- **The ticket ends at the first line break.** `TryUnpack` keeps the later ones, so an answer of several lines needs no
  other format.
- **A packet has at most 2000 bytes** (`MostBytes`). 16 are the ticket and one is the line break, which leaves 1983 for
  the body (`MostLineBytes`). A client drops a longer packet without a word.
- **A command the server can't unpack,** as it has over 2000 bytes or no line break, is logged and gets no reply.

### Who may

- **`IMySession.IsUserAdmin(sender)` is asked on the server before anything of the message is read.** The game asks for
  the level Admin or above. In an offline world each player with an id other than zero is Owner, and so is the host of
  an online one (read in `MySession.GetUserPromoteLevel`).
- **The local sender of a dedicated server is zero.** It has no promotion, so its real request is refused (tested in the
  case `signal-session`).
- **A refusal comes once per sender and server session,** as one line in chat and one in the log. Later requests stay
  silent, also after a reconnect (`_refused`, `FirstRefusal`). The reports use the same list, so a player is refused
  once, whichever way they ask.
- **A promotion counts from the next request on.** Nothing is remembered but that the player was refused.
- **The refusal has no ticket,** as nothing of the message was read. The client shows it only while a command of its own
  waits for an answer, and only if it is exactly that text.
- **A refusal also ends what the player has open in Loot, Ground and Measure.** Both ways of asking go through
  `AuthoringRevocation`, as each can be the first to notice a demotion. It tries all three, also when one of them or its
  error handler throws.

### When the engine is not running

If the engine failed to start in `BeforeStart`, the server still has its message handler. An admin gets one line,
`the Scrapyard engine is not running in this session; the server's log says why` (`ScrapyardSession.NotRunning`), with
the message's ticket. Anyone else gets nothing. No test covers this, as the cases run on a server whose engine started.

## Replies

### Size and grouping

- **`CommandWire.SendLines` packs whole rows into messages.** A row moves to the next message if it doesn't fit. A
  continuation gets a short heading only if it has several rows and the heading pushes none out. Host and remote player
  get the same messages.
- **Every message is fitted to the packet**, also one that comes ticks later. `SendLines` and `FirstRow` do it for
  answers and `CommandWire.Error` for errors. A row that is too long alone is cut at a character, never inside a
  surrogate pair, and ends in `…`. It loses its end, for a lookup the tail of the listed keys.
- **The parser cuts a wrong word to 40 UTF-16 units** (`AdminCommands.Echo`) when it repeats it. A pasted word of 1900
  characters would otherwise make the error longer than a packet.
- **An id of content is repeated whole,** typed or from a record. A cut at 200 units was built and taken out again. Two
  records whose keys differ only after it got the same error. And the `…` is up to two bytes longer than the character
  it replaces, so it could cost a complete answer the end of a listed key.
- **A smaller limit than 1983 bytes is no good either.** With 1900, answers of 1901 to 1983 bytes were cut that had
  arrived whole before.
- **A ticket that isn't 16 ASCII characters can still pass the limit.** The engine's client makes no such ticket.

### How a reply is written

The maintainer's rules, for each new command too:

- Say the outcome once. If one short line is enough, that is the whole reply, without a heading.
- With several lines, a short heading or summary stands beside `SY`. Each detail starts on a new line at the left. No
  empty lines, dividers, filler or repeated labels.
- An error names the problem and the shortest useful remedy. No general "done", and no repeated hint at the help.
- Always keep ids, units, seeds, exact coordinates and warnings. A player needs them to repeat or repair something.
- A part success starts with the real and the planned number. The first failure follows.
- What the HUD already shows is not said in chat again. The handheld tool never writes to chat.
- A long report goes to the clipboard, and only when asked for. Never on joining.
- Full details go to the log. What an exception says stays there. The reply is a fixed sentence such as
  `Command failed. Check the server log.`

### Errors and warnings

The maintainer approved this rule. It decides whether an answer starts with `ERROR` or `WARNING`.

| Kind | When |
| --- | --- |
| Error | A command that is wrong, not allowed or not available. A failed save or edit conflict, a failed lookup, busy, a timeout, an invalid reply, a failed clipboard. Any failed measurement: no parent, a missed pick, unclear support. A failed spawn, or one that added no piece. A setting that was saved but could not be switched live. The one notice on joining when the load had errors |
| Warning | An edit that was accepted, but with a validation warning, a discovery that can't be undone, a pending file or a log problem. A query that shows a fallback, blocked writes or a service that is not available. A spawn with pieces missing or left out, but not one of `/sy spawn`, which says nothing then. A prefab group that can only be measured, a result without a pin, a lost parent, a measurement without data for its drawing |
| Neither | Help, progress, status, an empty list, clear, a normal pending change, a successful selection or copy. Also a report that was copied and has errors in it, as its content does not decide the kind. A load with warnings only stays silent |

- **The kind comes from the code that knows the outcome,** never from searching the text of the answer.
- **One outcome gives one label and at most one alert.** An error goes before a warning.
- **Only the first message of an answer has the label.** Its bytes count towards the 1983.
- **A first row from content or a name that looks like a label gets `Info` in front** (`CommandWire.FirstRow`). The
  client reads the kind from the beginning of the message, so such a name could set off the alert.
- **An error keeps its remedy and says what is still kept.** It never claims that a pin was copied.
- **What is silent on purpose stays silent:** ignored packets and repeated refusals.
- **A drawing that is hidden for a while,** because the client lacks the grids, changes only its label. An alert would
  come in each frame.
- **A drawing that fails** must not repeat a command, clear a selection, stop a copy or hide the chat row.

### What the game's chat offers

- **`ShowMessage` is the only way that is private and local.** `MyAPIUtilities.ShowMessage` passes the sender and the
  text to `MyHud.Chat.ShowMessage`.
- **The time in front of a message can't be left out for one message.** `MyHudControlChat` reads `ShowChatTimestamp`
  once for the whole list, draws the time when it is on, and adds the separator after the sender itself.
  `/timestamp off` and `/timestamp on` (`MyChatCommands`) save it for all chat of that player. No scripted way skips the
  time.
- **One call with `\n` in it gives one sender and one time.** The chat control draws both once per item, then
  `MyRichLabel.Append` splits the body into lines. The label breaks a line at LF and CRLF, not at U+2028 or U+2029.
- **Coloured and scripted chat is not private.** `MyVisualScriptLogicProvider.SendChatMessage` and
  `SendChatMessageColored` go through `MyMultiplayerBase.OnScriptedChatMessageReceived`, which is marked
  `[ServerInvoked][Broadcast]`. It is sent to every client, and each one drops it if it is not the target. A private
  answer would so reach every machine. The `playerId` there is an identity id.
- **`IMyUtilities.SendMessage` sends to global chat** in multiplayer and would show private replies to all.
- **`MyVisualScriptLogicProvider.ShowNotification` goes to one player only.**
- **From a Steam id to a player:** `IMyPlayerCollection.TryGetIdentityId`, or `GetPlayers` with a filter.
  `TryGetIdentityId(steamId)` looks the id up with serial 0, in a table that also holds players who are not connected.
  It gives 0 when it finds none, as for the server itself (read).

### The alert on the screen

An error or a warning in a reply also shows a short caption for 180 ticks (`CommandAlert`), and points to the chat.

- **The mod draws the caption itself.** `ShowMessage` takes no colour, and the game has no amber font. `Fonts.sbc` has
  Red, Green, Blue, White, DarkBlue, Debug and a few for links, so a game notification can't be amber either.
  `MyScreenSpaceText.DrawPixels` draws the White font with a tint and a black shadow.
- **It stands at 50 % across and 75 % down,** as the maintainer decided after a test. There it stays clear of the labels
  of a preview and of the game's own reminder to paste.
- **It reserves its rectangle for the frame** (`AlertBounds`), so that the labels of a preview make room.
- **It is hidden with the minimal HUD, and its time runs on.** The row in chat stays.
- **It costs no memory per frame.** 20,000 draws each for idle, error, warning and hidden HUD allocated nothing. That
  was measured with a simulated game API. What the drawing costs on a real client wasn't measured.

`MyAPIGateway.Utilities.ShowNotification` is only for what a player can miss: the white reminder to paste after a copy,
for five seconds, once. The game shows it at (0.5, 0.66) of the screen, in the middle below the crosshair
(`MyNotificationConstants`). With the HUD set to minimal the game doesn't draw it at all, and the mod isn't told
(`MyHudNotifications.IsDrawn`). A notification from the mod API has the level `Normal`, so nothing exempts it. So
errors, refusals, warnings and saved changes go to chat.

## The command catalogue

`CommandCatalogue.Default` describes every command: its forms, arguments, types, defaults and examples. The client, the
server and the help use the same catalogue. [The reference of the wiki](content.md#the-reference-of-the-wiki) is made
from it too, so its descriptions are written for an admin. The game shows only the forms and the short notes.

- **A group of arguments with a default is optional.** The choices within a group exclude each other. Several forms of a
  command are separate `CommandForm`s.
- **Two orders.** `All` gives the order in which an unknown command lists the names. `HelpRank` sorts the help.
- **The names and unquoted options come from the catalogue.** The reading of the values behind them does not. A new form
  needs an entry in the catalogue and its reading in `AdminCommands`. The unit tests parse every declared form and every
  example, and refuse options that aren't declared.
- **No example runs at the start,** and neither client nor server checks the catalogue then. `Problems()` does it in the
  tests, for double names and aliases too.
- **A form with `Copy` goes the way of the reports.** The form that matched decides it, not the command. So
  `/sy settings Director` is a copy and `/sy settings Director.Enabled` isn't.
- **The word `at` is needed before the catalogue is.** After an unquoted `at` the split into words has to know a GPS
  entry already ([GPS entries](#gps-entries)). So its word is the constant `PlaceWord`, and `Problems()` holds the
  catalogue to it.
- **Quoting turns a keyword into a value.** Content that is called `here`, `seed` or `at` needs double quotes.

## Places, ids and bearings

### Where a cluster goes

- **Ahead of the player** (`SpawnPlace.Ahead`) starts at `IMyPlayer.GetPosition()` and goes the way the controlled
  entity faces, along the ground. The distance is what the anchor's box reaches from its pivot plus 10 m, so the anchor
  stays 10 m away whichever way the planner turns it. Other pieces of a theme can still lie around the player.
- **The maintainer decided that.** At first the anchor came exactly where the player stood, where it couldn't be looked
  at.
- **What the player controls counts,** their character or the seat they sit in, not their spectator camera. For a player
  who controls nothing the game gives the position zero.
- **The planet** is what `MyGamePruningStructure.GetClosestPlanet` gives: the nearest centre among the planets whose
  voxel box holds the place. The place must be within 1000 m over that planet's highest ground (`MostOverPlanet`).
- **The director chooses differently, and it stays so,** as the maintainer decided. Of the planets whose gravity reaches
  the player it takes the one with the smallest distance to the centre less the average radius. The two differ only
  where a small body hangs so low that its voxel box reaches the ground of a larger one. For a moon of 19 km diameter
  its centre must be less than 16 km (along an axis of the box) to 28 km (towards a corner) over the ground. On the moon
  itself both agree. Under such a body the command normally answers that the place is on no planet, as it is more than
  1000 m over the highest ground of the small one. So nothing is placed on the wrong planet.
- **The site is used as given.** The reply writes it with 17 digits (`"G17"`). `"R"` does not always give a number back
  as it was on .NET Framework, about one coordinate in 180,000.

### GPS entries

**As the game writes and reads them** (read in `Sandbox.Game.dll`):

- The copy button of the GPS screen calls `MyGps.ToClipboard`, which writes `MyGps.ConvertToString`:
  `GPS:<name>:<x>:<y>:<z>:<colour>:`. Each coordinate is `double.ToString(CultureInfo.InvariantCulture)`. The colour is
  `ColorDefinitionRGBA.Hex`, `#AARRGGBB`, by default `#FF75C9F1`.
- The paste button (`MyTerminalGpsController.OnButtonPressedNewFromClipboard`) and every chat line from another player
  (`MyGpsCollection.ParseChat`) go to `MyGpsCollection.ScanText`. It takes the matches of
  `GPS:([^:]{0,32}):([\d\.-]*):([\d\.-]*):([\d\.-]*):(#[A-Fa-f0-9]{6}(?:[A-Fa-f0-9]{2})?):` in the text. When there is
  none, it takes those of the same pattern without the colour.
- It parses each coordinate with `double.Parse(…, CultureInfo.InvariantCulture)`, rounds it to two decimals and skips a
  match whose numbers don't parse.
- `ParseOneGPSExtended`, which the GPS screen does not use, has `(.*)` after the same pattern and keeps what follows the
  colour as more data.
- So an entry is `GPS:` in capitals, a name of up to 32 characters without a colon, and three coordinates of digits,
  points and minus signs, each ended by a colon. What follows the colon after z isn't needed.
- `MyGps.PositionToPasteAbleGpsFormat` writes `GPS:<name>:<x>:<y>:<z>:` with one decimal, for logs.
- On .NET Framework `ToString` writes 15 significant digits. A coordinate whose size is below 1e-4 (but not 0) or from
  1e15 on gets an exponent, such as `9.9E-05` (run in Windows PowerShell). The game's pattern does not read that back.

**As the engine reads them** (`AdminCommands.Words`, `Gps`): that, and nothing looser.

- **An entry must begin the word after `at`.** The game's pattern finds one anywhere in a text, so `GPS:GPS:a:1:2:3:` is
  an entry for the game and an error here. Elsewhere than after `at`, `GPS:` starts a word like any other.
- **A name with spaces.** The chat line is split at white space, which would tear such a name apart. So after an
  unquoted `at`, a word that starts with `GPS:` and has a colon within 32 characters runs to that colon, spaces and tabs
  included. From there it goes to the next white space, as any word does. An entry in quotes is read too.
- **The coordinates** are digits, points and minus signs, and are parsed as the game parses them
  (`NumberStyles.Float | AllowThousands`, invariant). A number too large for a double is refused, as `TryParse` on .NET
  Framework gives false for it (run in Windows PowerShell). They aren't rounded.
- **What is glued to the end of an entry is part of its word and isn't read,** as with the game. So `…:#FF75C9F1:seed 5`
  takes no seed and `…:3:here` is no `here`.
- **The error for a name that is too long doesn't quote the word.** The word ends at the name's first space then.

Seen by a player: the maintainer used `here` and pasted a GPS entry into the game's chat, and both worked. Typing
coordinates for a repeat had been a nuisance before, which is where both come from.

### Ids and names

- **An id nothing has gets the content log's error for it,** if a definition with that id was written and isn't used,
  such as a theme whose faction is missing (`ContentLookup.WhyUnused`). Else it gets the list of what there is, at most
  ten keys. A pool that was made from a slot's entries has no id that can be typed, so it isn't listed.
- **A structure alone** (`ClusterRoll.RollStructure`) is the anchor of a cluster without a theme. Its grids belong to
  the faction that the `Defaults` of its mod name as `Owner`. Without one the command is refused, as the grids would
  have no faction.

### Bearings

`/sy clusters` gives one of eight points of the compass (`ClusterList.Bearing`): the direction to the cluster's centre
along the ground at the player's place, clockwise from north. `up` is away from the centre of the nearest planet.

- **Every planet's axis is the world's Y.** The game does not turn planets. From the world to a planet's own frame is
  the shift `MyVoxelCoordSystems.WorldPositionToLocalPosition(PositionLeftBottomCorner, …)` alone. The game shows no
  compass and names neither pole north.
- **North is the pole at world -Y, by choice.** There the mod HUD Compass (Steam Workshop 1469072169) puts its N, and
  players read their bearings off it. With north at +Y the list said SE for a cluster that the compass showed to the NW.
  The maintainer saw both: first the wrong bearing, and later that the corrected one agrees with the compass.
- **How HUD Compass works** (read in its `Data/Scripts/Zkillerproxy/Compass/Client.cs`, `Client.Draw`):
  - A comment there calls `PlanetCenter + (0, AverageRadius, 0)`, the +Y pole, north. But the direction it shows as N is
    `PlayerRelativeNorth = (a × d) × d`, with `a` the player to that pole and `d` the player to the centre. That is
    `d (a·d) - a |d|²`: along the ground, away from the +Y pole.
  - It turns the player's forward and that direction by `CreateRotationFromTwoVectors(up, (0, 1, 0))` and takes
    `Vector3.GetAzimuthAndElevation` of both. The azimuth counts from -Z and grows towards -X.
  - It draws the letters at `Compass = (forward - north)/π - 1` plus each letter's offset, N at -1 and E at -0.5. So N
    is in the middle when the player faces that direction, and E a quarter turn to the right of it. Its E is the right
    of one who faces its N (`Forward × Up`), as the list's east is.
  - A unit test does the mod's arithmetic for four places on two planets and compares it with the list
    (`TheBearingIsThePointHudCompassShowsAheadOfOneWhoLooksThatWay`).
- **The game's own latitude counts the other way.** For material rules it is the Y of the direction from the centre
  (`MyPlanetMaterialProvider`: `ps.Latitude = ps.Gravity.Y`, with `Gravity` the local position over its length). So it
  counts towards +Y, the list's south.
- **The game's longitude** is 0 at +X, 1 at -Z, 2 at -X and 3 at +Z, where it jumps back to -1. The same
  `ComputeSurfaceProperties` takes `(-Gravity.X, -Gravity.Z)` normalised and gives its second part, or 2 minus it where
  `Gravity.X` is below 0. At +X the list's east is +Z, so the longitude falls towards the list's east. Latitude and
  longitude were read, not run. The game shows neither to a player.
- **The engine's own map frame** (`MapFrame`) has no north. Its forward is `CalculatePerpendicularVector(up)`, which is
  of no use to a player.
- **No bearing is given** at a pole, where the sine of the angle between up and the axis is below 1e-6 (about 6 cm from
  the pole of a planet of 60 km). Nor with no planet, for a centre less than 1 m away along the ground, or for a place
  or an up that isn't a number. The row then has the distance alone.

### Lists and repeats

- **The list is made in the engine** (`ClusterList`) over a copy of `ClusterTable.Live`, as the table's own list changes
  when a cluster ends.
- **A distance is written in the shortest form that reads back as the same number** (format `R`): as typed, `10000` or
  `2.25`, and with an exponent only below 0.0001 or from 1e15 on (run on .NET Framework).
- **`[loot due]` stands before the name,** as a row that is too long is cut at its end, and a name has no bound.
- **A repeat takes the keys of the record.** They are full keys (`Mod/Id`), which the lookup takes as they are.
- **A damaged record is refused, with `here` or `at` too.** Only a damaged or edited save gives one without a theme and
  a structure, or with a site or centre that isn't a finite number, as `TableText` reads both. The planner is never
  given such a site. The admin learns that the record is damaged, and can still give the theme or structure and the
  seed.
- **A repeat at the site of a cluster that still stands goes into the old one.** That is what was asked for.

### Director status

- **`/sy director` and `/sy diagnostics` share their calculation** (`DirectorStatus`). `Summary` gives the switch, the
  number of jobs and one line for the player who asked. `Lines` gives all jobs, players and themes, without a limit. Its
  1900 bytes (`MostLineBytes`) only say where the list of themes goes on in a new line.
- **The status only reads.** It makes no record, draws no number and reads the players once. The switch doesn't read
  them at all. The reads for a report don't change the director's own lists either (`ReadPlayers`, `ReadPlanet` with
  `false`).
- **Metres are rounded down, but never below a trigger that is reached** (`Progress`). A trigger with a fraction keeps
  it. Seconds are rounded up.
- **`spawned, finishing` and `failed, finishing`** show in the tick in which the runner has ended the spawn and the
  director has not yet taken the job out.
- **A theme counts as attempted while a running job has picked it.** The director adds the landing when the anchor is in
  the world, and the attempt only when it takes the job out. Without this the list could read `1 of 0`
  (`LandingPending`).
- **Of a player who is dead no distance is given,** as their position means nothing.

## World settings

`SettingsCatalogue` describes each setting once: key, purpose, unit, limits, default, when a change takes effect, and
how the typed field is read and written. The template, the check at load, the chat edit and the reports come from it.

- **The default is what the engine's own field or constant has.** It isn't written a second time.
- **A number is written with `R`,** and with `G17` (`G9` for a float) if `R` doesn't read back as the same number. That
  happens on .NET Framework. 20,000 generated values of `Director.TravelSeen` came back without a mismatch.
- **One object for the running values.** `SettingsService.Active` is a copy of its own. No running service shares an
  object with what was read from the file.
- **Only the server opens the file,** which is also the game of a host and of a player alone. A remote client has no
  settings of its own.

### Adding a setting

Add a typed field with its default (`WorldSettings`, `DirectorSettings`, `SignalSettings` or `LootSettings`) and one
entry in `SettingsCatalogue.Build`. The rest follows from that entry. Then look at these:

- Take the default from the field or constant that the engine uses anyway.
- Leave the time of a change at the next world load, unless every user of the value can take a change while running. See
  [the design](../Design.md#10-configuration-and-admin).
- The description may not contain `--`, as it stands in an XML comment. A test checks it.
- `CatalogueCoversEveryTypedFieldAndConstantOnce` and `EveryPlainFieldIsChangedByOneSetting` fail for a field without an
  entry.
- [Make the reference of the wiki anew](content.md#changing-the-format). A unit test fails until then.
- Files that exist already don't get the new entry, nor a changed default text. The first chat edit adds the block.

### Why the limits are what they are

- **All distances end at 1,000,000,000 m.** That covers any planet and leaves room to double the value, add a cluster
  radius and square it.
- **`Spawn.PieceTimeoutTicks` ends one below the largest `int`.** `SpawnJob` counts up before it compares, so with the
  largest value the counter would overflow.
- **`Spawn.StaticBurial` must be above 0,** so that a static piece always goes into the terrain. Above 2.5 m, one large
  block, there is a warning, as buildings may vanish in the ground.
- **`Tracking.OwnSplitFrames` is 1 to 60.** The loot of a cluster waits until the window is over, and a split inside it
  counts as our own. 60, one second, bounds both. 0 was allowed at first. It left no frame in which a split counts as
  our own, as our own parts come one frame after the piece.
- **`Director.MaxSpawnsInFlight` takes only 1.** Two reservations may overlap in their clearance, see [the
  design](../Design.md#52-choosing-a-site).
- **A zero that means something.** `EvaluationIntervalTicks` evaluates in each run. `RetryDelayTicks` and
  `SpawnCooldownTicks` switch the wait off. `MaxPlayerAltitude` is no limit. `HeadingLifeTicks` keeps a heading for one
  evaluation only. `MaxClustersPerArea` stops all attempts, with a warning. `ContainersPerTick` stops the loot.
- **`GroundSamples.MostForOnePiece` (100,000) is no setting,** on purpose. It protects against a footprint that is far
  too large. Make it one only if a measurement asks for it.

### Reading the file

`WorldSettingsReader.Read` takes the text and a deserializer for `SettingsRoot`, which has nothing but the root.

- **Null text means that the file is not there.** Only then (`Missing`) may a template be written. An empty file can be
  a write that was cut off.
- **Three steps, on purpose.** First a plain search refuses `<!DOCTYPE`, before any XML reader sees the text. Then the
  game's serializer checks that the XML is well-formed. Then an own scan gives the values and checks the whole document,
  as a serializer may stop at the root's closing tag.
- **The scan starts each match at the next `<`** and never searches further from there. An opener that is never closed
  would otherwise be searched for again and again through the rest of the file. Four files of 64 KiB with repeated
  openers of comments or processing instructions took 1 to 12 ms each in a unit run, the setup of the test included.
- **`SettingsResolution` keeps three things apart:** the text that was given, the value that was selected, and where it
  comes from. A default that is written in the file counts as set by the admin.
- **The spawn distances and the signal durations fall back as a pair,** each to the built-in defaults of both. Other
  valid settings survive. In chat an edit or a reset that would force this is refused instead, so that it doesn't
  silently change the partner.
- **`CanWrite` is false** for a file that can't be read as a whole, for a setting or group that is there twice, and for
  markup inside a value. `Editable` also needs a file without errors and without a pair that fell back.

### Changing a setting in chat

- **`SettingsService` makes one edit after another on the game thread.** A question needs no file access. It answers
  from the file as it was last accepted.
- **Three states are kept:** what was read at the start, what runs, and the file as last checked. A row in chat or in a
  report compares them (`Row`), for the value and for its source. So an override that equals the default gives
  `(default, pending source world)`, and a reset before the reload clears that.
- **When a change counts.** 27 of the 34 settings wait for the next world load. The four signal ranges and durations are
  taken over together after the file was checked, and read in the next scan. `Director.Enabled`, `Signals.Enabled` and
  `Logging.Debug` apply at once.
- **After a switch the getter decides, not the call.** The switch may throw. The reply gives the state that was read
  afterwards. If it isn't the saved one, the choice stays saved, and the same command tries the switch again.
- **Saving or resetting `Director.Enabled` ends a temporary switch,** also if the file already had that value.
- **The partner of a pair is shown with its saved value and the word `saved`.** Without it a pending maximum looked like
  the running one beside the minimum. The lists only name the related key.
- **An edit that changes nothing still compares the file** with the accepted bytes. It leaves the bytes and the way the
  number was written alone.

### Editing the XML

`SettingsEditor` replaces one piece of text and then reads the result with the reader of the start. It refuses the edit
if any other setting got another text or source by it.

- **An active setting** gets a new value between the spaces around the old one.
- **A commented example is found by its exact text,** as today's template would write it, and only in its own group. An
  example that somebody changed, or that shows an older default, is an ordinary comment to it. The edit then adds a new
  block with its own description at the end of the group.
- **The same example twice** makes the edit fail, for the first write as for a reset, as it can't tell which one to use.
- **A reset puts the example back** in the place of the setting. If the example is still there beside it, only the
  setting is removed, and all spaces around it stay, on purpose.
- **The limit of 64 KiB counts the byte order mark.**

### Saving safely

The API truncates a file when it opens it for writing, and has no atomic replace. So a chat edit uses three files:
`ScrapyardSettings.xml`, `.bak` with the previous XML and `.pending` with the proposal.

`SettingsStore.Save` compares the main file with the accepted bytes, writes and checks `.bak`, then `.pending`, compares
the main file once more, and writes it. It reads the file back after every write, also when opening, writing or closing
threw. A failed read of the main file is tried once more. What the file holds decides, not the exception:

| The main file now holds | What happens |
| --- | --- |
| Exactly the new bytes | The edit counts and is applied, even after an exception. A checked new file is never rolled back |
| Exactly the old bytes | The edit failed. File and running values are as before |
| A cut-off part of the new file, and the writer had opened | `.bak`, `.pending` and main are compared once more, then the old bytes are written back once and checked. The edit failed |
| Anything else, or can't be read, or the restore failed | No further write. Both side files stay, running values stay, all edits are blocked until the next start |

- **If only the removal of `.pending` fails,** the reply gives the real outcome, and further edits are blocked until the
  next start. An edit that was committed stays so.
- **A write of the backup that fails leaves the main file untouched,** but `.bak` can be incomplete. Never take a backup
  for usable without checking it.
- **A file that can't be read or is missing gets another reply than one with other bytes.**
- **A file counts as missing only if three signs agree:** the check says no, the open fails with
  `FileNotFoundException`, and a second check says no.

These paths are tested with faults that the unit tests inject. No physical write was interrupted on a server.

### Save As

`SettingsStore.Carry` writes the accepted file into the world storage of the new world. That is the file as the session
knows it, with the changes in chat, not one that was changed by hand while the world ran.

- If the same bytes are there already, nothing is touched. After a new world was created, it can be the same folder.
- Else `.pending` and `.bak` of the world that is replaced go first. If one of them stays, nothing is written: a write
  that is cut off could pass for the start of the other world's backup at the next load.
- It is tried once. A failure is an `ERROR` line in the logs, and changes in chat are then refused, as the file is
  missing or another one.
- A store that was blocked stays so until the next load.

### Recovery at the start

What an admin has to do is in the wiki under [Repair the settings](../../wiki/Settings.md#repair-the-settings). The
maintainer decided that only a partial write that is certain is restored. What the server does with the three files,
where the first row that fits counts:

| `ScrapyardSettings.xml` | `.pending` | What happens |
| --- | --- | --- |
| Any | Not there | A normal load. If there is no settings file, a new one is written. `.bak` alone is never restored |
| Any | Can't be read, or it isn't clear whether it is there | Nothing is written or repaired. The settings file is used if it can be read, else the defaults. Changes in chat are blocked |
| Complete, also one that the admin put there | Can be read | The settings file counts. `.pending` is removed, `.bak` stays. The log says `settings: cleared stale pending file` |
| Missing or can't be read | There | Nothing is written or repaired. The defaults count, changes in chat are blocked |
| Cut off, and exactly the beginning of `.pending` or `.bak`, both of which are whole and without mistakes | There | The settings from `.bak` are written back. The log says `settings: restored verified backup`. `.pending` is removed, and changes in chat work again |
| Damaged in another way | There | Nothing is touched. The defaults count, changes in chat are blocked |

If the server can't remove `.pending`, changes in chat stay blocked in the third and the fifth row too.

Recovery and the check after a write use the same test for a complete file. A file is complete if it is within 64 KiB,
is strict UTF-8, is well-formed and is one whole `ScrapyardSettings` document up to its last character. That comes
before the check of the version and the values. So a file with a wrong `Version`, an unknown key or a bad pair is
complete, though chat can't edit it, and it is never replaced by the backup.

- A cut-off file is a real beginning of the other file, byte for byte, that fails this test. Zero bytes, half a UTF-8
  character and a cut inside a comment after the root can all be that.
- A file that lost only its last line break is still complete.
- A missing file is never a cut-off one.
- A wrong root, a DOCTYPE, another encoding or a file over the limit fails the test, but is not cut off by us. It is
  kept for the admin. Nothing is restored over it, and `.pending` is not removed because of it.

### Where a content value comes from

- **`ValueResolver` notes the origin of each inheritable field** on structures, themes and slots, also from a profile or
  an extension (`ValueOrigins`). `/sy show` prints it.
- **An empty choice is a choice.** An empty list, an empty text, zero and false count as written. Only a missing value
  falls through to the profile, the mod's defaults and the built-in value.
- **For loot use `LootOriginFor`** with the same piece, anchor and theme as `LootFor`. An explicitly empty loot still
  stops the fallback.
- **The report shows whether a value was written or is the default,** also when both are the same.
- **A manifest with a `<Settings>` block gets an error,** as world settings belong to the admin. The loader skips that
  part and keeps the valid definitions beside it.

## Logs

### Which line goes where

The game's log is `MyLog.Default.WriteLineAndConsole(…)` (namespace `VRage.Utils`). Mods can use it, and it also reaches
the console of a dedicated server. The world log is a file of our own (`SessionLog`).

- **`Important` writes to both logs, always.** The session uses it for the start, the settings, the content, the
  commands, the tracker and the guards.
- **`Service` sorts by how a line begins.** The runner, the pieces, the director, the loot and the signals use it.
  `Scrapyard: error:` and `Scrapyard: warning:` go to both logs. **Every other line goes to the world log alone, and
  only with `Logging.Debug` on.** A new warning with another beginning disappears without a trace on a normal server.
- **`Important` also takes `Scrapyard: ERROR ` and `Scrapyard: settings: ERROR ` as errors,** the form of the messages
  about content and settings. Only errors may use the last 512 KiB of the world log, and only they are flushed at once.
- **`/sy diagnostics` keeps the last 32 lines with `Scrapyard: warning:`** of the session, 512 bytes of each. Warnings
  about content and settings are not among them. They are in `/sy errors`.
- **Before its first update the piece factory writes to the game's log only,** as it gets the runner's log with that
  update.
- **A thread of the game never writes to the log.** A prefab that can't be built on a worker keeps its exception, and it
  is logged on the game thread (`PieceHandle.Built`).

### The world log

- **A file in world storage can't be appended to across sessions.** `WriteFileInWorldStorage` and
  `WriteBinaryFileInWorldStorage` open it with `FileMode.Create`, so **what was in it is gone**, every time. That is why
  there are two files that take turns.
- **The writer stays open for the session.** It buffers. While it is open the file can't be opened a second time for
  writing.
- **Each file starts with a counter and the time of the start.** The mod reads both headers first. It takes a file that
  is missing, else one with a damaged header, else the older one. So the newest readable log is never the one that is
  overwritten.
- **It writes no world log and touches neither file** if it can't put the two in order: a file can't be read, both have
  the same counter, both headers are damaged, or a file turns up after the game said it isn't there. A counter at the
  largest `long` counts as that too.
- **A file has 4 MiB, a line at most 8 KiB.** Normal lines leave the last 512 KiB for errors. The header and errors are
  flushed at once, other lines within 300 updates.
- **A line starts with the session's tick,** and its line breaks are written as `\n`.
- **A log that fails changes nothing else.** The debug switch stays as saved.

### When something throws

Each part catches for itself, so that one plan, job or piece can't stop the others. All of these lines start with
`Scrapyard: error:`, end in `failed: <exception>` and go to both logs. The reply in chat, or the reason a job ends with,
is the fixed sentence.

| Log line | What happened, and what follows | Reason given |
| --- | --- | --- |
| `planning <plan>` | The plan job threw. Its plan ends as not planned, and the plans after it go on | `planning failed. Check the server log.` |
| `ending the plan of <plan>` | Making the job of a finished plan threw. Its callback is called once, with neither plan nor job | `starting the job of the plan failed. Check the server log.` |
| `a step of <job>` | A step threw, such as the start of a piece. The job is cancelled and leaves like any ended job, with a `not spawned` line for each failure. What a step had seen in the world stays tracked | `a step failed. Check the server log.` |
| `cancelling <job>` | That cancel threw too. The job leaves the runner all the same. A piece whose discard throws still fails, and the pieces after it are still discarded or skipped | `; discarding it failed. Check the server log.` after the piece's reason |
| `ending <job>` | Telling the tracker of the end threw. The job's loot and failure lines still follow | |
| `cancelling <job> at the unload`, `ending <job> at the unload` | The runner's unload goes on with the next job | |
| `the callback of <job>`, `the callback of <plan>` | A callback threw. The others are still called | |
| `updating a grid of <structure>` | A piece's update threw. The piece fails, gives back a placeholder it took, has its grids closed and is let go. The other pieces are updated in the same tick | `grid creation failed. Check the server log.` |
| `letting go of a grid of <structure>` | That threw too | |
| `the completion of the building of a grid of <structure>`, `the arrival of a grid of <structure>` | The game's callback for a piece's grids threw in the piece. It fails the same way, and its grids are closed | `grid creation failed. Check the server log.` |
| `closing a grid of <structure>` | One grid's close threw. The others are still closed | |
| `asking a grid for its owners` (`the tracker`) | The tracker goes on with the next grid, and forgets the set of grids to ask either way | |

- **How they are named.** A job is `cluster <id>, the theme '<key>' with seed <n>`. Without a theme it is
  `the structure '<key>'`, and `without grids,` for a plan without pieces. A plan is
  `the theme '<key>' with seed <n> at <x> <y> <z>`.
- **The arrival gives the placeholder back first,** before anything that can throw, so it is given back once.
  `PlaceholderPool.Return` frees a placeholder before it empties it, so one whose emptying threw would not stay taken
  for the session. The emptying, `MyPrefabDefinition.Unload`, only clears fields (read).
- **The session catches the update of each part for itself** (`Guard`). It logs the same exception again only when it
  changes or after 3600 updates, then as `failed <n> times since: <exception>`.
- **The client's chat handler catches what its handling of a line throws,** and logs `taking a line of the chat` in the
  game's log of that machine. The game calls it for every line of the chat.
- **`ClusterTable` calls its handlers (`GridDropped`, `ClusterEnded`) from inside a change.** If one throws, the table
  finishes the change and calls every other handler that is due. Then the first exception leaves the table's method
  (`Calls.Each`).
- **The runner, the factory and a piece write a line after the state it reports has changed,** and through a guard
  (`Calls.Log`). A log that throws loses its line and changes nothing else (tested in `clusters-tracked`, with a log
  that throws for every line).

## Reports

### The way of a report

- **Reports use the secure channel 21341.** A request has the connection's key, a fresh id, a rising number and the
  operation. Every reply repeats them, and an incoming part must match the request that waits. There is no operation
  that writes, so no report can change a setting.
- **The connection is that of the signals.** The first confirmed signal registration makes the report peer, also with
  signals off. A reconnect starts a new one. See [signals](signals.md).
- **The server checks the names, ids and numbers of a request again,** and asks for admin rights before it renders and
  before each part. It draws at most one report and sends at most eight parts in an update, and queues up to eight. Of
  one player only the newest request counts, and one in a tick.
- **A report has at most 64 parts of 3840 bytes,** so 240 KiB. The client joins them before it decodes the text as
  strict UTF-8. A request expires after 600 updates on both sides.
- **The largest report took 4.91 ms to build and hand over,** in eight updates that ran one after the other in one test
  call on the dev server, on an earlier state. That includes the test's loop and the joining, but no network and no
  clipboard. It took 36.46 ms with repeated regular expressions. `ReportText.Safe` goes over the text once instead.
- **The clipboard call says nothing about the result.** So the client asks the player to paste and check.
- **`/sy content` is made once per content load,** after the owner checks. A count beside a definition is what survived
  extensions and checks, each member once, on the definition that owns it. So the entries of an add-on count with the
  definition they were added to.
- **`/sy errors` without anything to show** answers with a packet of its own (`ReportPacket.Empty`), and leaves the
  clipboard alone.

### What a report leaves out

Admins paste reports in public places. So a report has no account ids, no connection keys, no raw log and no text of an
exception.

- **An exception is replaced by a fixed sentence** such as `Spawn failed. Check the server log.` The full text is only
  in the server's log. The jobs and the travel records carry the safe text separately (`ReportFailure`,
  `ReportOutcome`).
- **A value with a path becomes `[path withheld]`,** the whole value and not only the path. That is any drive, network,
  rooted or `..` path, a URL or a backslash. `Mod/Id`, a file inside the mod and `/sy` are let through. The test is
  coarse: a slash passes only right after an ASCII letter, a digit, `_` or `-` (`UnsafeSlash`). So a label such as
  `Fuel / Water` or `Café/Bar` is withheld too.
- **Control characters and most invisible ones become spaces.**
- **File names go through `ReportText.File` or `FileLine`, all other text through `Safe`.** Don't check a finished row
  as a whole. A legitimate file or folder name would then hide the row.
- **A folder name in a mod can still have a character that looks blank,** such as U+2800. It is a legal path inside the
  mod. In other text the same character in front of a rooted path hides the value.
- **An author can see `[path withheld]` for a label or name of their own** that has such a path in it. That is no fault
  of the content.
- **The game's log and the world log keep the original message.** Only the report rewrites it into problem and remedy
  (`Detail`, `Remedy`, `Input` of `ContentMessage`).

### Three rules that look odd

- **The refusal of a non-admin has no request number,** as the server doesn't read the request of a non-admin at all. So
  the client shows it only if a request is waiting and the player isn't an admin on this side either, once per
  connection.
- **The request is noted before it is sent, and a failed send only counts if the same request still waits**
  (`!Send(data) && _pending == request`). On a host the game runs the receiving handler inside the send. The answer can
  be there, or a callback can have started the next request, before the send returns or throws.
- **Switching signals must not stop a report.** The report peer belongs to the connection, not to the confirmed signal
  state that a switch resets.

### The notice on joining

- **The client asks, the server doesn't just send.** A confirmed signal registration doesn't prove that the client
  listens for reports yet. The client sends `Ready` at once, then after 120, 240 and 480 ticks and from then on every
  1800, until it has an answer.
- **The server doesn't answer before the content is checked.** After that it answers at most once in 60 ticks per
  connection.
- **`Ready` can arrive before the signal registration is confirmed.** The server keeps that as one flag on the
  unconfirmed registration, and answers when it is confirmed.
- **The decision holds for the connection.** Once it is "nothing to say", as the player is no admin or there are no
  errors, it stays. A player who is made an admin later gets no notice until they join again. `/sy errors` works for
  them at once. The other way round, a notice is no longer sent to somebody who lost their admin rights.
- **Warnings alone never cause a notice.**

## Left on purpose

- **A label such as `Fuel / Water` is withheld in a report** (`UnsafeSlash`). The maintainer left it. The content isn't
  touched by it, and the wiki says what `[path withheld]` means.
- **A command over 1983 bytes gets no answer.** The server only logs it. It has happened with a real client: `/sy theme`
  with an unknown id of 2800 characters made a message of 2827 bytes. Ids of 80, 320 and 720 characters got through. The
  maintainer left it, as such a line is an error in any case.
- **No player has seen an answer that was cut to fit.** The maintainer counts it as covered by the automated tests.
- **Ahead of the player is measured from the block they control, not from its grid.** From the cockpit of a large ship
  the anchor can come inside that ship. `at` with a place avoids it.
- **Some ids with a double quote can't be typed:** those that also have a space, or that begin with the quote. Quotes
  group a word, and there is no escape. Inside a word without spaces a quote is a character like any other.
- **A player who was refused once and rejoins the same server hears nothing.** Else asking again would fill the log and
  the network.
- **Another program can still write the settings file between the last comparison and our write.** The API has no lock
  and no atomic replace. So edit by hand only while the world is stopped.
- **A missing file can't be told from one that the game keeps saying is missing.** The storage API hides an access error
  behind the same answer.
- **No case shows a cut `spawned … : <failure>` line or a cut line from a caught error.** Both go through the same
  fitting. To make them long, something would have to be broken on purpose.
- **Two damaged world logs switch the world log off.** The mod can't tell which is the older one, and overwrites
  neither.
