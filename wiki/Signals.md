# Signals

A signal is a marker on the HUD that leads players to a cluster nobody has visited yet. Signals are off by default.

- `/sy settings Signals.Enabled true` turns them on, and `false` turns them off. This works at once and is saved, so it
  also counts after a restart. Nobody has to join again.
- A marker shows for only a few seconds at a time. So it can take about 15 seconds until you see the first one.

**What a player sees.** Every such cluster within 8 km (`Signals.VisibleRange`) shows a marker for 3 seconds, once every
15 seconds. The marker is a coloured dot with the distance below it. When the player looks near it, the name shows above
it. If the cluster isn't in view, an arrow with the distance shows at the edge of the screen. The markers aren't GPS
entries.

- They show with the full and the light HUD, but not when the HUD is hidden (Tab). They stay behind the terminal and the
  Esc menu.
- The distance is measured from the camera in use. So with the camera of a ship steered from far away, you can see a
  marker that is more than 8 km from your character.
- A dead player sees no markers until they respawn.
- Some clusters have no marker: those whose author turned the signal off, and structures that an admin placed alone.

**What removes a marker.** When a player gets within 2 km of the edge of the cluster (`Signals.DiscoveryRange`), the
cluster counts as visited. Its marker is then gone for everybody and for good, also after a restart. So be careful with
[a larger range](Settings.md#change-settings-in-chat).

- It also counts if the player stands still, sits in a cockpit or is in a safe zone.
- **It also counts while signals are off.** Such a cluster shows no marker when you turn signals on later.
- A ship steered from far away doesn't count, and neither does the spectator camera of an admin.
- The players are checked every 2 seconds. If somebody flies through the range between two checks, it isn't noticed.
- The marker also disappears when the cluster ends.

**A cluster that you place near yourself shows no marker,** because it counts as visited at once. To see one:

1. Make a GPS entry where you stand.
2. Go at least 3 km away from it. No other player may be near it.
3. Place a theme there [with `at`](Commands.md#place-a-cluster).
4. Look at it from within 8 km.

**If a marker is missing,** the cluster can also be too far away or gone. `/sy clusters` lists the clusters that are
there.

**If a signal stays after the visit,** it can be a beacon that belongs to the cluster. The game shows it with a text of
its own, as long as the beacon works. Switch the beacon off or grind it down.

**If the markers aren't quite in the right place,** look at the option "UI scale" in the game. Below 100 %, the markers
are closer to the middle of the screen than they should be. At 70 %, they are off by 30 % of their distance from the
middle. Straight ahead they are right. A mod can't correct this, so set the option to 100 %.

**If there are no markers at all,** though signals are on, look in the logs:

| Message | What it means and what to do |
| --- | --- |
| `incompatible signal protocol from server`, in the log of the player's own game | The player's game has another version of Scrapyard than the server. [Update the mod](Install-and-set-up.md#install-it) on both and join again |
| `incompatible signal protocol from client`, in the log of the server | The same |
| `signal set exceeds 64 messages`, in the log of the server | There are thousands of clusters around the player that nobody has visited. Lower `Signals.VisibleRange`, or remove some of them |
