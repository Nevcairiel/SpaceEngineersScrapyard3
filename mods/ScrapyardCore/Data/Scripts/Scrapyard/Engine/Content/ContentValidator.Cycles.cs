using System;
using System.Collections.Generic;
using Scrapyard.Engine.Content.Definitions;

namespace Scrapyard.Engine.Content
{
    // Pools and structures that lead back to themselves.
    public static partial class ContentValidator
    {
        private sealed partial class Validation
        {
            // A pool that leads back to itself, or a structure whose slots do, would nest
            // without end. Everything on the cycle is taken out. An extension can only cost
            // itself: a cycle that is there only with what an extension added costs the
            // extension's entry on it.
            public void CheckCycles()
            {
                // First the cycles that are there without any extension: those are the
                // definitions' own, and no extension is to blame for them.
                RemoveCycles();

                // Every cycle left has an extension's entry on it, and is gone without it.
                DropExtensionEntriesOnCycles();
            }

            private void RemoveCycles()
            {
                foreach (List<string> cycle in FindCycles(false))
                {
                    foreach (string id in cycle)
                    {
                        PoolDef pool;
                        StructureDef structure;
                        if (_registry.Pools.TryGetValue(id, out pool))
                        {
                            if (!pool.Generated)
                                _log.Error(pool.At, CycleText(cycle, pool.Mod));
                            RemovePool(pool);
                        }
                        else if (_registry.Structures.TryGetValue(id, out structure))
                        {
                            _log.Error(structure.At, CycleText(cycle, structure.Mod));
                            RemoveStructure(structure);
                        }
                    }
                }
            }

            private string CycleText(List<string> cycle, string mod)
            {
                return "is part of a reference cycle (" + string.Join(", ", Named(cycle, mod)) + "): a piece would lead back to itself without end. None of them is used";
            }

            // Found first and dropped after: each entry is told the cycle it closes as the
            // content stands, with what the others added still in it.
            private void DropExtensionEntriesOnCycles()
            {
                var drops = new List<KeyValuePair<PoolDef, PoolEntry>>();
                var texts = new List<string>();
                foreach (List<string> cycle in FindCycles(true))
                {
                    var members = new HashSet<string>(cycle);
                    foreach (string id in cycle)
                    {
                        PoolDef pool;
                        if (!_registry.Pools.TryGetValue(id, out pool))
                            continue;

                        foreach (PoolEntry entry in pool.Entries)
                        {
                            if (!entry.Extension || entry.Weight <= 0 || !members.Contains(entry.Ref))
                                continue;

                            drops.Add(new KeyValuePair<PoolDef, PoolEntry>(pool, entry));
                            texts.Add("the entry '" + ContentIds.Shown(entry.Ref, entry.Mod) + "' this extension adds is left out: it closes a reference cycle ("
                                + WayBack(pool, entry, members) + ", so a piece would lead back to itself without end");
                        }
                    }
                }

                for (int i = 0; i < drops.Count; i++)
                {
                    PoolDef pool = drops[i].Key;
                    PoolEntry entry = drops[i].Value;
                    _log.Error(entry.Mod, entry.File, Kinds.Pool, ContentIds.Shown(pool.Key, entry.Mod), texts[i]);
                    pool.Entries.Remove(entry);
                }
            }

            // The cycle an entry closes, in the order a piece would follow it, as the entry's
            // author writes the ids: "'P' -> 'Q' -> 'P')", and after it what another mod's
            // extension has to do with it.
            private string WayBack(PoolDef pool, PoolEntry entry, HashSet<string> members)
            {
                // The shortest way from what the entry names back to its pool.
                var cameBy = new Dictionary<string, KeyValuePair<string, PoolEntry>>();
                var open = new Queue<string>();
                open.Enqueue(entry.Ref);
                while (open.Count > 0 && entry.Ref != pool.Key && !cameBy.ContainsKey(pool.Key))
                {
                    string at = open.Dequeue();
                    foreach (var edge in Edges(at, true))
                    {
                        if (!members.Contains(edge.Key) || cameBy.ContainsKey(edge.Key))
                            continue;
                        cameBy[edge.Key] = new KeyValuePair<string, PoolEntry>(at, edge.Value);
                        open.Enqueue(edge.Key);
                    }
                }

                var way = new List<string> { pool.Key };
                var others = new List<string>();
                string key = pool.Key;
                while (key != entry.Ref)
                {
                    KeyValuePair<string, PoolEntry> step = cameBy[key];
                    if (step.Value != null && step.Value.Extension && step.Value.Mod != entry.Mod)
                    {
                        string other = "mod '" + step.Value.Mod + "' adds to '" + ContentIds.Shown(step.Key, entry.Mod) + "'";
                        if (!others.Contains(other))
                            others.Insert(0, other);
                    }
                    key = step.Key;
                    way.Insert(0, key);
                }
                way.Insert(0, pool.Key);

                var named = new List<string>();
                foreach (string member in way)
                {
                    if (!ContentIds.IsGenerated(member))
                        named.Add("'" + ContentIds.Shown(member, entry.Mod) + "'");
                }

                return string.Join(" -> ", named) + (others.Count > 0 ? "; it is there only together with what " + string.Join(" and ", others) : "") + ")";
            }

            // The members as the author of the given mod writes them.
            private static List<string> Named(List<string> cycle, string mod)
            {
                var named = new List<string>();
                foreach (string key in cycle)
                {
                    if (!ContentIds.IsGenerated(key))
                        named.Add("'" + ContentIds.Shown(key, mod) + "'");
                }
                named.Sort(StringComparer.Ordinal);
                return named;
            }

            // What a pool or structure leads to, each with the pool entry that leads there
            // (null for a structure's slot).
            private List<KeyValuePair<string, PoolEntry>> Edges(string id, bool withExtensions)
            {
                var edges = new List<KeyValuePair<string, PoolEntry>>();
                PoolDef pool;
                StructureDef structure;
                if (_registry.Pools.TryGetValue(id, out pool))
                {
                    // An entry with a weight of 0 is never picked, so it leads nowhere.
                    foreach (PoolEntry entry in pool.Entries)
                    {
                        if (entry.Weight > 0 && (withExtensions || !entry.Extension))
                            edges.Add(new KeyValuePair<string, PoolEntry>(entry.Ref, entry));
                    }
                }
                else if (_registry.Structures.TryGetValue(id, out structure))
                {
                    foreach (SlotDef slot in structure.Slots)
                        edges.Add(new KeyValuePair<string, PoolEntry>(slot.Ref, null));
                }
                return edges;
            }

            private sealed class Visit
            {
                public string Node;
                public List<KeyValuePair<string, PoolEntry>> Edges;
                public int Next;
            }

            // Tarjan's strongly connected components; a component is a cycle when it has
            // more than one member or refers to itself. The walk keeps its own stack: a long
            // chain of pools must not overflow the program's.
            private List<List<string>> FindCycles(bool withExtensions)
            {
                var index = new Dictionary<string, int>();
                var low = new Dictionary<string, int>();
                var stack = new List<string>();
                var onStack = new HashSet<string>();
                var toItself = new HashSet<string>();
                var cycles = new List<List<string>>();
                var walk = new Stack<Visit>();

                var nodes = new List<string>(_registry.Pools.Keys);
                nodes.AddRange(_registry.Structures.Keys);
                foreach (string start in nodes)
                {
                    if (index.ContainsKey(start))
                        continue;

                    string enter = start;
                    while (enter != null || walk.Count > 0)
                    {
                        if (enter != null)
                        {
                            index[enter] = low[enter] = index.Count;
                            stack.Add(enter);
                            onStack.Add(enter);
                            walk.Push(new Visit { Node = enter, Edges = Edges(enter, withExtensions) });
                            enter = null;
                        }

                        Visit visit = walk.Peek();
                        if (visit.Next < visit.Edges.Count)
                        {
                            string target = visit.Edges[visit.Next++].Key;
                            if (target == visit.Node)
                                toItself.Add(target);
                            if (!Exists(target))
                                continue;

                            if (!index.ContainsKey(target))
                                enter = target;
                            else if (onStack.Contains(target))
                                low[visit.Node] = Math.Min(low[visit.Node], index[target]);
                            continue;
                        }

                        walk.Pop();
                        if (walk.Count > 0)
                            low[walk.Peek().Node] = Math.Min(low[walk.Peek().Node], low[visit.Node]);
                        if (low[visit.Node] != index[visit.Node])
                            continue;

                        var component = new List<string>();
                        string member;
                        do
                        {
                            member = stack[stack.Count - 1];
                            stack.RemoveAt(stack.Count - 1);
                            onStack.Remove(member);
                            component.Add(member);
                        }
                        while (member != visit.Node);

                        if (component.Count > 1 || toItself.Contains(visit.Node))
                            cycles.Add(component);
                    }
                }

                return cycles;
            }
        }
    }
}
