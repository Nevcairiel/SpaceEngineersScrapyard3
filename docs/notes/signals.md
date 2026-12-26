# Signals: HUD markers, messages and discovery

What the game does with things a mod draws on the HUD and with the messages a mod sends, and how the engine shows, sends
and removes the markers of clusters. What a signal is and why it behaves as it does is in the
[design](../Scrapyard-Reimplementation-Design.md#8a-signals-hud-markers).

What is said of the game was read or seen in version 01_211_019. For the general points on drawing, the coordinates and
the UI scale no version was noted, but markers drawn this way were seen on 01_211_019.

- [Drawing on the HUD](#drawing-on-the-hud): [the calls](#the-calls), [layers](#layers), [HUD modes](#hud-modes),
  [menus and screens](#menus-and-screens), [from the world to the screen](#from-the-world-to-the-screen),
  [the UI scale](#the-ui-scale), [how the game draws its GPS markers](#how-the-game-draws-its-gps-markers)
- [Messages between server and client](#messages-between-server-and-client): [who sent a message](#who-sent-a-message),
  [sending and its limits](#sending-and-its-limits), [players and their ids](#players-and-their-ids),
  [the connection's key](#the-connections-key), [text in messages](#text-in-messages), [the channels](#the-channels)
- [The protocol of the signals](#the-protocol-of-the-signals): [layout of the messages](#layout-of-the-messages),
  [how much fits](#how-much-fits), [registration and renewal](#registration-and-renewal),
  [rules that look needless but are not](#rules-that-look-needless-but-are-not),
  [when a set is sent again](#when-a-set-is-sent-again), [what it costs](#what-it-costs)
- [Discovery](#discovery)
- [The markers on the client](#the-markers-on-the-client)
- [Changing the settings while the world runs](#changing-the-settings-while-the-world-runs)
- [The Signal element of a theme](#the-signal-element-of-a-theme)
- [Log lines](#log-lines)
- [What the tests cover](#what-the-tests-cover)
- [Left on purpose](#left-on-purpose)

## Drawing on the HUD

### The calls

`MyScreenSpaceSprite`, `MyScreenSpaceText` and `MyScreenSpace` are in `Sandbox.Game.dll`, the enum `MyScreenSpaceLayer`
in `Sandbox.Common.dll`. All are in the namespace `Sandbox.ModAPI`. Mods may use it, as `MySpaceGameDefaultIlChecker`
allows the namespace of `MyAPIGateway`. The calls came to the ModAPI with the game's update WF3.

- **Each call draws for one frame.** Call from a session component's `Draw()`, on the update thread. Nothing persists: a
  marker that isn't drawn is gone.
- `MySession.RegisterComponentsFromAssemblies` keeps the components of each mod apart by mod context. `DrawSync` calls
  the `Draw` of each.
- **An icon:** `MyScreenSpaceSprite.DrawPixels(material, destination, source, color, rotation, layer)`, or `Draw(...)`
  with normalized coordinates.
  - The id of the material is looked up in this order: a transparent material from `TransparentMaterials.sbc` (so the
    engine mod can ship an icon of its own), an LCD texture, a GUI texture, the icon of a definition
    (`TypeId/SubtypeId`), a generated texture.
  - `IsMaterialAvailable` checks an id. `GetTextureSize` gives the size of the texture.
- **Text:** `MyScreenSpaceText.DrawPixels(font, text, pixelPosition, scale, color, align, maxWidth, layer)`. A font is
  the subtype id of a font definition. There is no markup, so each colour needs a call of its own. `Measure`,
  `MeasurePixels` and `GetLineHeight` help with the layout.
- **A call can decline to draw.** So the engine checks its material and font ids again until all are there, and draws
  nothing before (`SignalHud`). It uses the game's own `WhiteDot`, `SquareSimple` and the font `White`.
- **A call that returned is no proof that something was seen.** Only a player can tell.

### Layers

| `MyScreenSpaceLayer` | Drawn |
| --- | --- |
| `BelowHud` | over the 3D scene, under the game's HUD. The default and the cheapest, as nothing is buffered. The markers use it |
| `AboveHud` | over the HUD, under open screens such as the terminal |
| `AboveEverything` | over everything |

A layer only decides the order of drawing. The engine has to hide its markers itself when the HUD is hidden.

On `BelowHud` the markers stay behind the open terminal and the Esc menu (seen by a player, in single player and on a
dedicated server).

### HUD modes

`MyAPIGateway.Session.Config.HudState` (`IMyConfig`) is the mode of the HUD. The Tab key goes 1, 2, 0 and back to 1
(`MyStatHudMode.Update`, stat `hud_mode`).

| Value | Mode |
| --- | --- |
| 1 | Full, with hints, control help and status icons (the elements with `hud_mode` Equal 1 in `Content/Data/Hud/Default.sbc`) |
| 2 | Light, the same without hints and status icons (`hud_mode` Above 0) |
| 0 | Minimal (`MyHud.IsHudMinimal`). The game then leaves out its markers for GPS, locations and ore (`MyGuiScreenHudSpace`, the checks for `!MyHud.IsHudMinimal` around `DrawGpsMarkers`) |

The engine draws its markers in modes 1 and 2 and not in 0, like the game its GPS markers. That minimal hides the
markers was seen by a player. That light shows them was seen with the signal probe only, a small mod for such tests.

`MyHud.IsVisible` (off without a live character and in the medical screen) and `CutsceneHud` are not in the ModAPI.

### Menus and screens

- `MyGuiScreenHudSpace.Draw` checks for a transition and `MyHud.IsVisible`. Its pass for the markers also checks for the
  minimal HUD and for cutscenes.
- `MyHud.UpdateBeforeSimulation` checks for a live local character outside the medical screen. Someone who controls a
  turret is a separate exception there. Scrapyard makes no such exception and always asks for a live body.
- `IMyGui.GetCurrentScreen` gives the page of the terminal while it is open, and `MyTerminalPageEnum.None` when closed.
- `MyGuiScreenGamePlay` can open the main menu without setting `ActiveGameplayScreen`. So that property alone doesn't
  tell whether the game is paused.

### From the world to the screen

- **Normalized coordinates** from 0 to 1 are relative to the game's safe GUI rectangle in this API. It is centred and
  roughly 4:3, and not the window. Don't multiply them by the size of the viewport. Use
  `MyScreenSpace.NormalizedToPixels` and the methods beside it, or work in pixels throughout with the `DrawPixels`
  calls, as the markers do.
- `IMySession.Camera` is the main camera. `Camera.WorldToScreen(ref Vector3D)` transforms by its view-projection matrix
  and divides by w (`Vector3D.Transform`). Both implementations in `MyCamera` do. The result is in normalized device
  coordinates: from -1 to 1, with Y up.
- To get pixels, use the camera's `ViewportSize` and `ViewportOffset`. The centre of the screen is half the size plus
  the offset.
- **A point behind the camera also gives a result,** mirrored. Detect it first, for example with
  `Vector3D.Dot(signal - camera.Position, camera.WorldMatrix.Forward) <= 0`. The engine then takes the parts of the
  direction along the camera's right and up axes, without a division by perspective, and pins an arrow to the edge
  (`SignalView.Locate`). Exactly behind the camera it points right.
- `Camera.IsInFrustum` is a quick test for visibility. The engine doesn't use it.
- A marker stayed at its place when the resolution changed from 3440 × 1440 to 1920 × 1080 (seen by a player).

### The UI scale

The game's option "UI scale" (70 to 100 %) shifts what a mod draws at a place in the world. This can't be corrected, so
it is a [known limit](#left-on-purpose).

- `MyScreenSpaceDrawQueue` passes `ignoreBounds: false` for each draw of a mod ("Never true for mod content"). For such
  batches `MySpritesManager.Render` sets a viewport that is the window shrunk around its centre. A pixel `p` that the
  mod asks for appears at `c + (p - c) * s`, where `c` is the window's centre and `s` the scale.
- The camera's `ViewportSize` and `ViewportOffset` are those of the 3D view, which isn't scaled. So what is drawn at a
  projected point is off by `(1 - s)` of its distance from the centre: nothing straight ahead, 30 % at a scale of 70 %.
  This concerns the markers with label and distance, and the floating labels of a measurement. Panels, the alert and
  the tool strip are laid out within the scaled space and are right.
- **A mod can't read the scale.** It is in `MyConfig.SpriteMainViewportScale`, `MyGuiManager.UIScale` and the renderer,
  and none of them is whitelisted. `IMyConfig` and `MyScreenSpace` have no member for it. `IMyInput.GetMousePosition`
  gives the position already divided by the scale, and the raw position isn't in the ModAPI. So the mouse doesn't
  give the scale away either.
- **The scaled viewport clips.** Nothing of a mod can appear in the band outside it. Even with a known scale a marker
  there could only turn into an arrow at the edge early. The game draws its own markers with `ignoreBounds: true`, which
  is closed to mods.
- What would help is a value that the player enters on their client, and `p' = c + (p - c) / s` where a projection
  becomes pixels.

All this was read in the game's code. The shift was also seen by a player, at 3440 × 1440 and a scale of 70 %: the
panels were readable, the floating labels stood "a bit oddly". At 100 % they were right again. How far off they were was
not measured.

### How the game draws its GPS markers

- `MyHudMarkerRender.PointOfInterest.Draw` shows an arrow for a GPS outside the screen.
- The name of a normal GPS is fully opaque up to 0.03 HUD units from the centre. Its opacity falls with the square to
  zero at 0.15. `MyGuiManager.CalculateHudSize` gives the HUD a width of 1 and the height of the screen's height divided
  by its width. The names of the markers fade by the same figures.
- The distance stays under the icon and goes from scale 0.7 to 0.5. The markers do the same.
- The game's `AppendDistance` writes kilometres with more digits. For the markers Hendrik chose at most one decimal and
  no trailing zeros, for metres and kilometres.

## Messages between server and client

This holds for every message of a mod, not only for the signals. The commands build on it too, see
[commands](../Scrapyard-Implementation-Notes.md).

`MyAPIGateway.Multiplayer.RegisterSecureMessageHandler` registers a handler on either side. The engine calls it on the
update thread, in the first update and not in `LoadData`, as the game takes handlers only on that thread.

**The game's list of handlers is static and outlives a session.** A handler that couldn't be taken out is called in the
next session of the same process. So a session object ignores all messages once it is unloaded (`SignalLink._closed`).

### Who sent a message

- **On the server the Steam id of the sender tells who sent,** never `fromServer`.
- **On a client `fromServer` doesn't show that the server wrote the message.** What another client sends with
  `SendMessageToOthers` is passed on by the server and arrives with `fromServer` true. A message that a client has to
  trust needs something that only the server and this client know, or content that does no harm when it is forged. The
  signals use the [key of the connection](#the-connections-key), the commands a ticket.
- `MyModAPIHelper.MyMultiplayer` gets the flag on a client by comparing the sender of the event with `Sync.ServerId`.
- **A targeted message** (`SendMessageTo`) goes to the endpoint of the receiver. `HandleMessageClient` compares the
  receiver with `Sync.MyId` before it calls the handler. The event behind it, `ModMessageClientReliable`, has both
  `[Server]` and `[Client]`. Whether a client can pass a targeted message through the server was not tested. So the same
  check of the key is made on every reply that comes over the network.
- **On a machine that is the server,** `SendMessageToServer` calls the handler inside the call. `fromServer` is then
  true, and the sender is the local player's Steam id, or 0 on a dedicated server. The signals refuse a sender of 0 on
  every path.
- **`SendMessageTo` from the server to its own id** also reaches the local handler at once. The engine never does this,
  as its handler would take the line for a request (`ScrapyardSession.Reply`, `SignalLink.Reply`). On a host the answer
  goes straight to the client part.
- A host has to wait until its local human player exists before it sends to itself (`SignalLink.Update`). A dedicated
  server has no such player and no client part.

### Sending and its limits

- Unreliable messages over 1024 bytes are refused. For reliable ones no limit was found. The writer splits them at
  1,000,000 bytes.
- **Both reliable calls return true once the event is raised.** This proves no delivery and can't show a lost message.
- On a remote client the call returns before the answer comes. On a host the answer has already been handled when the
  call returns.
- Reliable messages of 4096 bytes, and a set of two parts of 2048 bytes, came through intact and in order between a
  dedicated server and a stock client on the same machine (seen in the logs of the signal probe). The time between two
  parts can be different at the receiver. No upper limit was looked for, and nothing was measured under load.

### Players and their ids

- `IMyPlayerCollection.GetPlayers` lists `MyPlayerCollection.m_players` without asking for a character. It appends to the
  list it is given. `MyPlayer.IsBot` is the opposite of `IsRealPlayer`, and `MyPlayer.Character` is the character of the
  identity.
- `IMyPlayer.SteamUserId` is the Steam part of the player's id. `MyPlayer.PlayerId.IsValid` requires an id that isn't 0.
- When a client leaves, `Multiplayer_ClientRemoved` on the server removes the players of its Steam id with
  `removeCharacter: false`. **So a character can stay longer than the player's entry.**
- When a player's entry first appears, compared with the first request of its client, was not established by reading. A
  client's first request can come before it has a live character (seen in the logs). So a client registers no matter
  whether it has a body, and the server doesn't wait for the director's look at the player.
- **On EOS** `MyEOSServerDiscovery` writes the numeric service id of the user to `MEMBER_SERVICE_ID`. `MyEOSPeer2Peer`
  turns that id into the EOS `ProductUserId` for sending, and back for reading. The request of a player checks the id
  against the sender. Both `IMyPlayer.SteamUserId` and the sender of a secure message are this numeric service id, so a
  reply can be sent to it directly. This was only read. No client was ever connected over EOS.

### The connection's key

- Each client makes a random `System.Guid` for its connection, and the server puts it into each message to this client.
  `MySpaceGameDefaultIlChecker.AllowDefaultNamespaces` allows `System.Guid` for mod scripts.
- `Guid.NewGuid()` calls `CoCreateGuid` in the .NET Framework that was installed (64 bit). Microsoft documents
  [122 bits of strong entropy on Windows](https://learn.microsoft.com/en-us/dotnet/api/system.guid.newguid?view=netframework-4.8#remarks).
- **It protects nothing if someone else can read it.** So neither side writes it to a log.
- A right key also doesn't protect against a damaged sequence number that still passes the checks.

### Text in messages

`Encoding.UTF8.GetString` replaces a broken byte sequence by U+FFFD and goes on. The signals use
`new UTF8Encoding(false, true)`, which throws a `DecoderFallbackException` on bad bytes and still accepts a U+FFFD that
is encoded correctly. Both were tried outside the game, and the strict reader also ran in the game. The reader of the
commands (`CommandWire`) was left with the first way.

### The channels

| Channel | Used by |
| --- | --- |
| 21337 | Commands and their replies (`CommandServer.Channel`), at most 2000 bytes |
| 21338 | Signals (`SignalWire.Channel`), at most 4096 bytes |
| 21339 | The signal probe |
| 21340 | The authoring probe |
| 21341 | Reports, measuring and the authoring tool (`ReportWire.Channel`) |
| 21342 | The ground probe |

## The protocol of the signals

`SignalLink` connects a session with the network. `SignalServer` holds the registrations and what each client got last.
`SignalClient` holds one connection. The times, the order of a switch and the overflow are described in the
[design](../Scrapyard-Reimplementation-Design.md#8a-signals-hud-markers). Only the server has content, so each marker carries its label.

### Layout of the messages

This is version 2, as in `SignalWire`. All numbers are little-endian, and the GUID is in the order of
`Guid.ToByteArray()`. Each message starts with 22 bytes: `SYSG`, the version, the kind and the GUID of the connection.

| Message (kind) | After the 22 bytes | Whole size |
| --- | --- | ---: |
| Register (1) | nothing | 22 |
| State (2) | Int64 revision, one byte enabled, 0 or 1 | 31 |
| Part of a set (3) | Int64 revision, Int64 sequence, UInt16 index, UInt16 number of parts, UInt32 markers in all, UInt16 markers here | 48 and the markers |
| Unavailable (4) | Int64 revision, Int64 sequence | 38 |
| Confirm (5) | Int64 revision | 30 |

- Part 0 has 16 more bytes before its markers: the visible range as a double, then the interval and the visible time as
  Int32 seconds.
- A marker is an Int64 id, three doubles for the centre, R, G, B, one byte for the length of the label, and the label in
  UTF-8 with 1 to 64 bytes. That makes 37 to 100 bytes.
- An empty set is one part 0 without markers, 64 bytes.
- **The whole message is checked before it can change anything,** the sequence included. A damaged part doesn't cancel
  the set it belongs to: the right part can still come.
- The client keeps copies of the parts of one unfinished set, at most 64, to compare a repeated part byte by byte. The
  game may use its receive buffer again.
- Client and server with different versions of the protocol show no markers. Each side writes one warning. There is no
  older form to fall back to.

### How much fits

A message has at most 4096 bytes and a set at most 64 parts. So the first part has 4032 bytes for markers and each later
one 4048. **The 4096 is our own choice and not a limit of the game.** It was only tried over loopback.

| Labels | Markers in a set |
| --- | ---: |
| 64 bytes, the longest | 2560 |
| 7 bytes, like the built-in `Salvage` | 6015 |
| 1 byte, the shortest | 6975 |

2560 markers with the longest labels take 259,088 bytes in 64 messages. One more makes the server send `Unavailable`
instead, and without it the same set comes back. The client applied the whole set within one tick (tested in memory).

### Registration and renewal

- **A client registers again every 1800 ticks, 30 seconds, also while signals are off.** Hendrik decided this. It takes
  83 bytes for a player with the answer and the confirmation, without the game's own framing, and carries no markers. It
  finds a lost registration without a reconnect, so a switch in chat reaches everybody at once.
- **The registration serves more than signals.** The notice about errors on join waits for it. The reports and the
  authoring tool of a remote client also use its key (`SignalServer.ReportsFor`). A local host doesn't need it for them.
- **The extra State after 3600 silent ticks** looks doubled. But client and server count their own simulation ticks, and
  these can run at different speeds. A slow client answers this State at once, before its own next renewal is due. There
  is one such check for each silence.
- **A record ends after 5400 ticks without a sign of the client.** What the server sends doesn't count as a sign. So the
  record of a player who left stays for up to 90 seconds. A paused game doesn't count.
- A client that hears no State for 5400 of its own ticks clears its markers and starts with a new key.
- With 256 senders the table is full. A newcomer is refused until a record expires. The warning about it comes at most
  once in 3600 ticks.
- With a dedicated server and a stock client on one machine, the first request went out on the client's tick 1 or 2, and
  the State came 45 to 78 ms after it.
- **A set that comes before the view is ready is kept.** After a reconnect in the same process the signal probe had its
  point on tick 2, no camera or live body on tick 3 yet, and drew on tick 10. Only the drawing has to wait for them.

### Rules that look needless but are not

- **Set all state before a send.** On a host the answer comes inside the call. A client sets its next deadline first, and
  the server marks all peers with the new revision before it tells the first one.
- **Never go through a dictionary while sending.** Copy the receivers. Before each part check again that the peer, its
  revision and the switch are still the same. A reconnect or a second switch inside the first packet has to stop the
  rest.
- **A revision is used once,** also when the same client registers again with a new key. A Confirm confirms the switch
  and not the set.
- **The highest sequence is kept** when a set expires, overflows or contradicts itself. Otherwise late parts of an old
  set would be taken.
- **A set sent before the first Confirm is sent again after it.** It can overtake the State, and then the client throws
  it away. A repeated Confirm causes nothing.
- **A Register alone doesn't replace a confirmed connection.** It makes a candidate, and only the matching Confirm puts
  it in place. So a late Register of an old connection does no harm.
- **One Register for each sender and tick.** Others in the same tick are rejected before they use up a revision.
- **A repeated Register must not put off the first retry** or start the sequence of the sets again.
- **A switch doesn't cause a scan of its own.** The markers come with the next one, up to 120 ticks later.

### When a set is sent again

- A lost message can't be noticed, as [the return value doesn't show it](#sending-and-its-limits). The next changed set
  repairs it, or the refresh 1800 ticks after the last send. For an unchanged set that is the 15th sample.
- A send that throws or returns false is tried again at the next sample, with the world as it is then. A sequence is used
  up also when only some parts went out.
- **A player who is missing from one sample keeps the registration** and gets a fresh set when they are back. An earlier
  state dropped the registration here. The client had stopped asking after the first answer, so it kept old markers until
  it reconnected.
- If the table is empty but a client is registered, the scan still reads the players. Otherwise the last marker would
  never be cleared.
- When settings or markers can't be encoded, the client keeps its last set. The server warns and tries again at each
  sample. Warnings of this kind, and of an overflow, come at most once in 3600 ticks each. The client writes an overflow
  once until it is over.

### What it costs

All times are from test programs outside the game (net48). They leave out the game's drawing, its network and its list of
players.

- **With signals off** over 36,000 ticks, after 3600 ticks to warm up, with an empty table: 0, 1, 16 and 256 clients took
  0.630, 1.108, 7.822 and 117.152 ms in all. This covers the server's control, all simulated clients, the delivery in
  memory and the scan. No list of players was read. Each connection renewed 20 times, 1660 bytes in all. With clusters in
  the table the players were read 300 times, no markers were selected and nothing of them was sent. So the renewal can
  stay on while signals are off.
- **With signals on,** 16 players and an unchanged set, the median of a sample was 0.014 ms with 10 markers, 1.21 ms with
  1000 and 7.30 ms with 6000. An overflow that lasts, with 7000 markers, took 13.59 ms for each sample. There is one
  sample in 120 ticks. This was measured on an earlier state, with version 1 of the protocol.
- **Drawing on the client,** over 120 frames in which markers were visible, had a median of 0.008 ms with 100 points,
  0.077 ms with 1000 and 0.465 ms with 6000. Also on an earlier state, which measured the distance from the body. The
  projection was a simulated one, and the draw call only counted.
- **In the game** a dot takes one sprite and two texts for the distance, the text and its shadow. A name near the
  crosshair takes two more texts. An arrow takes two sprites, two texts and one measurement of a text. What this costs
  in the real client was not measured.

## Discovery

`SignalScan` runs with the server's first update and then every 120 ticks, after `UpdateEngine`. Which players count and
how the distance is taken is in the [design](../Scrapyard-Reimplementation-Design.md#8a-signals-hud-markers).

- **The scan first reads all players, then sets the first flag.** A read that fails leaves all records as they are, and
  the next try comes at the normal interval. Discovery is finished for all before a marker is selected for anybody, so
  the order of the players doesn't matter. Each connected player can discover, also one whose client isn't registered.
- With no live cluster, and no client to clear, the players aren't read at all.
- **It doesn't use what the director knows of the players.** The director also asks for a planet and for safe zones, and
  discovery needs neither. Both use `GamePlayers.TryPosition` for the check of a live body and its position. How a seat
  and remote control show there is in the [notes on the director](director.md).
- **The record doesn't keep whether a signal is on.** That depends on the world and the theme as they are now. So turning
  signals on later, or bringing a missing theme back, shows only the clusters that nobody has visited (tested).
- **`ClusterRecord.Discovered` stays** when grids are added, when a part of the cluster is lost, and over a save and a
  restart (tested, and seen by a player for the restart). A cluster made again from the same seed has an id of its own
  and starts undiscovered. How the flag is saved is in the [notes on tracking](tracking.md).
- **A cluster can end without being discovered.** Its marker goes with the last grid that counts (tested, and seen by a
  player who removed the grids from about 3 km away). As long as one is left the marker stays, also when others were
  claimed or removed. What counts is in the [notes on tracking](tracking.md).
- **What discovers and what doesn't,** as seen by a player on a dedicated server:
  - A player who stands still, one in a cockpit and one inside a safe zone all discover.
  - A visit counts with signals off, and one between two pulses. At the next pulse the marker is gone.
  - A ship that is steered into the range by remote control doesn't discover. The body counts.
- **A player can discover a cluster before its marker ever showed.** The discovery range (2000 m) is a setting of its own
  and doesn't follow `MinSpawnDistance` (2500 m). With the defaults 500 m lie between the two. A player who travels
  towards a new cluster can cross them before the first pulse, and a cluster that an admin spawns nearby is discovered at
  once. Then nobody ever sees its marker. Hendrik set the ranges, and this is [accepted](#left-on-purpose).
- **A beacon in a prefab is independent of the marker.** The structure `Outpost` of the example mod is the game's
  `P24_Alien1`. It has a large beacon that is on, with the text `Strange Signal` and a radius of 8000 m. It stays on the
  HUD after the discovery and looks like a marker that wasn't removed.

## The markers on the client

`SignalHud` calls the game, `SignalView` decides what is drawn. It creates no GPS entries.

- **The active camera decides the range and the distance shown,** the body what is sent and what is discovered. On
  Hendrik's wish this was changed during a test, when the display of a ship steered from afar still showed the distance
  from the character. A camera can bring up a marker that was sent already, but can't fetch another one. In play, a
  change to a drone's camera changed the caption from about 3.6 km to 540 m and brought up a marker 7.6 km from the
  camera and 8.5 km from the body. On the way back it went again.
- **Without a live body nothing is drawn,** whatever the client still has. So the markers are hidden also when the empty
  set that the server sends after a death is lost.
- **One clock for the pulses.** It starts with the first marker that is really drawn. A hidden HUD, or a set out of range,
  doesn't use up the first pulse. A refresh, a changed setting or a respawn doesn't start it again. Only a new revision
  does, so turning signals off and on gives a fresh pulse even when no frame was drawn between.
- The clock counts simulation ticks in 64 bits. In single player the pause menu freezes a pulse in the middle, and it goes
  on afterwards. On a dedicated server the menu stops nothing. Both were seen by a player.
- **The figures of the drawing:** the dot is 16 pixels wide. It turns into an arrow when it is less than 8 pixels from an
  edge. The arrow stands 24 pixels inside the edge and is made of two turned bars of `SquareSimple`. Only a dot near the
  crosshair has a name.
- A marker and a GPS on the same place lie on one point, at the origin and 10,000 km out (seen by a player from about 13
  and 20 m). Nothing jumped or shook.
- Labels with letters such as `ÄÖÜ` and `É` are drawn right in the font `White` (seen by a player).
- The markers go when the camera is more than 8 km away and come back on the way back (seen by a player). The frame in
  which it happens and the exact length of a pulse were only tested automatically.

## Changing the settings while the world runs

A command changes and checks the settings file first, see [commands](../Scrapyard-Implementation-Notes.md). Then:

- **`Signals.Enabled` works at once.** A file that couldn't be written changes nothing. A file that was written and
  checked is applied, even if cleaning up afterwards failed.
- **The same command given twice repairs a difference.** If the file already has the value but the running switch hasn't,
  the switch is set. If both have it, registrations, delivery and pulses are left alone.
- The reply tells the state of the server, read back from the switch. When a player's client gets it can't be told there.
- **The two ranges and the two times are applied together** at the next scan. All players then get a new set with them,
  without a new pulse. No scan is started for it.
- Seen by a player, in single player and on a dedicated server: markers appear without a reconnect, they go in the middle
  of a pulse, a visit made while signals are off is kept, and the switch is still on after a restart.

## The Signal element of a theme

What it takes is in the [design](../Scrapyard-Reimplementation-Design.md#42-definition-types). In the code:

- `DefinitionBuilder.ReadSignal` reads each field for itself into `SignalValues`. A field that is missing or bad stays
  null until `ValueResolver` fills it from the mod of the theme and then from the built-in values. So a written `false`
  or `#000000` isn't lost.
- **Mistakes inside a `Signal` never cost the theme,** unlike everywhere else. Only a repeated `Signal` marks its path
  (`Signal[0]` in `UnknownNameScan`), and `ReadSignal` then drops all copies. The scan warns once for each parent, also
  for three copies. An element with an `xmlns` of its own doesn't count as a copy.
- A bad value in the `Defaults` of a mod warns once, where it was written, and not for each theme.
- `Signal` on a theme's extension makes the builder reject the extension. The theme itself stays.
- `SignalLabel` looks for forbidden characters before it trims, so that an escaped line break at the start or the end is
  still found. These are the control characters (C0, DEL, C1), U+2028, U+2029, U+200B, U+202D and U+202E. A label that
  is too long is refused and never cut. The messages use the same check on both sides.

## Log lines

- The lines start with `Scrapyard: signals: tick <n>`. The tick is that of this session on this machine, so ticks of two
  logs can't be compared.
- On the server they are written only while `Logging.Debug` is on, and then to the world log. On a remote client they
  always go to the game's log. Warnings always go there.
- **At most 24 lines about the control of a connection are written in a session.** The server counts each valid
  confirmation, but writes only the first of each peer and revision. Otherwise the renewals use up the 24 lines, and on
  a host the line of a later switch was missing.
- `signals: first discovery scan complete` always goes to the game's log, once in a session, after the players were read.
  With no cluster and no registered client it doesn't come.

## What the tests cover

- The unit tests run the real table, scan and protocol, with two clients too, but with a transport in memory and given
  positions. Loss, a changed order, sends inside sends and different speeds of the clocks are simulated.
- In the game `signal-exchange` runs the protocol in the game's script runtime, with a made-up player and a local
  transport. `signal-session` goes through the real message handlers. As the sender on a dedicated server is 0, it only
  sees a rejection. `settings-first` turns the switch of the real session on and off.
- **Neither has a client.** Only a player shows drawing, a visit and delivery over a network. How to check that by hand is
  in the [test rules](../Testing.md). The mod for drawing and messages alone, the signal probe, is described in the
  [notes on testing](../Scrapyard-Implementation-Notes.md).
- What no player has tried yet, such as a second player, is open work.

## Left on purpose

- **A UI scale below 100 % displaces the markers.** A mod can neither read the scale nor draw outside the shrunk window,
  see [the UI scale](#the-ui-scale). Hendrik decided to leave it.
- **A cluster can be discovered before its marker showed.** The two ranges are separate settings, see
  [discovery](#discovery).
- **Just under 1 km a marker can say `1000 m`.** The unit is chosen before the rounding, so 999.96 m gives `1000 m` and
  1000 m gives `1 km`. This only concerns how it looks.
- **A GPS entry in place of the marker** was considered and dropped. The display is a marker of our own or none.
