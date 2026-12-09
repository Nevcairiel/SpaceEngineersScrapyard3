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

            private void DropExtensionEntriesOnCycles()
            {
                foreach (List<string> cycle in FindCycles(true))
                {
                    foreach (string id in cycle)
                    {
                        PoolDef pool;
                        if (!_registry.Pools.TryGetValue(id, out pool))
                            continue;

                        for (int i = pool.Entries.Count - 1; i >= 0; i--)
                        {
                            PoolEntry entry = pool.Entries[i];
                            if (!entry.Extension || entry.Weight <= 0 || !cycle.Contains(entry.Ref))
                                continue;

                            _log.Error(entry.Mod, entry.File, DefinitionBuilder.PoolKind, ContentIds.Shown(pool.Key, entry.Mod),
                                "the entry '" + ContentIds.Shown(entry.Ref, entry.Mod) + "' this extension adds is left out: it is part of a reference cycle (" + string.Join(", ", Named(cycle, entry.Mod))
                                + "), so a piece would lead back to itself without end");
                            pool.Entries.RemoveAt(i);
                        }
                    }
                }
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

            private List<List<string>> FindCycles(bool withExtensions)
            {
                var index = new Dictionary<string, int>();
                var low = new Dictionary<string, int>();
                var stack = new List<string>();
                var onStack = new HashSet<string>();
                var cycles = new List<List<string>>();
                int next = 0;

                var nodes = new List<string>(_registry.Pools.Keys);
                nodes.AddRange(_registry.Structures.Keys);
                foreach (string node in nodes)
                {
                    if (!index.ContainsKey(node))
                        Visit(node, withExtensions, index, low, stack, onStack, cycles, ref next);
                }

                return cycles;
            }

            private List<string> Targets(string id, bool withExtensions)
            {
                var targets = new List<string>();
                PoolDef pool;
                StructureDef structure;
                if (_registry.Pools.TryGetValue(id, out pool))
                {
                    // An entry with a weight of 0 is never picked, so it leads nowhere.
                    foreach (PoolEntry entry in pool.Entries)
                    {
                        if (entry.Weight > 0 && (withExtensions || !entry.Extension))
                            targets.Add(entry.Ref);
                    }
                }
                else if (_registry.Structures.TryGetValue(id, out structure))
                {
                    foreach (SlotDef slot in structure.Slots)
                        targets.Add(slot.Ref);
                }
                return targets;
            }

            // Tarjan's strongly connected components; a component is a cycle when it has
            // more than one member or refers to itself.
            private void Visit(string node, bool withExtensions, Dictionary<string, int> index, Dictionary<string, int> low, List<string> stack, HashSet<string> onStack,
                List<List<string>> cycles, ref int next)
            {
                index[node] = next;
                low[node] = next;
                next++;
                stack.Add(node);
                onStack.Add(node);

                bool toItself = false;
                foreach (string target in Targets(node, withExtensions))
                {
                    if (target == node)
                        toItself = true;
                    if (!_registry.Pools.ContainsKey(target) && !_registry.Structures.ContainsKey(target))
                        continue;

                    if (!index.ContainsKey(target))
                    {
                        Visit(target, withExtensions, index, low, stack, onStack, cycles, ref next);
                        low[node] = Math.Min(low[node], low[target]);
                    }
                    else if (onStack.Contains(target))
                    {
                        low[node] = Math.Min(low[node], index[target]);
                    }
                }

                if (low[node] != index[node])
                    return;

                var component = new List<string>();
                string member;
                do
                {
                    member = stack[stack.Count - 1];
                    stack.RemoveAt(stack.Count - 1);
                    onStack.Remove(member);
                    component.Add(member);
                }
                while (member != node);

                if (component.Count > 1 || toItself)
                    cycles.Add(component);
            }
        }
    }
}
