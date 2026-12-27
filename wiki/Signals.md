# Signals

A signal is a marker on the HUD that leads players to a cluster nobody has visited yet. Signals are off by default. Turn
them on with:

```text
/sy settings Signals.Enabled true
```

A marker shows its distance, and its name when you look near it. It isn't a GPS entry.

| What | Default | Setting |
| --- | --- | --- |
| Players see markers up to this distance | 8 km | `Signals.VisibleRange` |
| A cluster counts as visited when a player gets this close | 2 km | `Signals.DiscoveryRange` |
| A marker shows once in this time | 15 seconds | `Signals.IntervalSeconds` |
| It shows for this long | 3 seconds | `Signals.VisibleSeconds` |

When a player gets close enough, the marker is gone for everybody and for good. This also happens while signals are off.
So be careful with [a larger range](Settings.md#change-settings-in-chat).

Some clusters never have a marker: those whose author turned it off, and structures that an admin placed alone.

A cluster that you place near yourself counts as visited at once. To see its marker, place it 3 to 8 km away, such as at
a [GPS entry](Commands.md#place-a-cluster) you made before. No other player may be near it.

If a signal stays after the visit, it is a beacon that belongs to the cluster. Switch it off or grind it down.

If the markers are beside their place, the game's option "UI scale" is below 100 %. A mod can't correct this.

If you see no markers at all, look at `/sy clusters`. There may be no unvisited cluster near you. The log can also have
one of these messages:

| Message | What it means and what to do |
| --- | --- |
| `incompatible signal protocol from server`, in the log of the player's own game | The player's game has another version of Scrapyard than the server. [Update the mod](Install-and-set-up.md#install-it) on both and join again |
| `incompatible signal protocol from client`, in the log of the server | The same |
| `signal set exceeds 64 messages`, in the log of the server | There are thousands of clusters around the player that nobody has visited. Lower `Signals.VisibleRange`, or remove some of them |
