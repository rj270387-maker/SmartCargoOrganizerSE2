using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Keen.Game2.Simulation.WorldObjects.Items;

namespace SmartCargoOrganizerSE2
{
    [HarmonyPatch(typeof(InventoryComponent), nameof(InventoryComponent.Items), MethodType.Getter)]
    public static class InventoryCachePatch
    {
        private static readonly HashSet<InventoryComponent> Cache = new();
        [ThreadStatic] private static bool _inPostfix;

        public static void Postfix(InventoryComponent __instance)
        {
            if (_inPostfix || __instance?.Entity?.Scene == null) return;
            _inPostfix = true;
            try
            {
                lock (Cache)
                {
                    if (Cache.Count >= 250) Cache.RemoveWhere(x => x?.Entity?.Scene == null);
                    if (Cache.Count < 400) Cache.Add(__instance);
                }
            }
            finally { _inPostfix = false; }
        }

        public static List<InventoryComponent> GetSnapshot()
        {
            lock (Cache)
            {
                Cache.RemoveWhere(x => x?.Entity?.Scene == null);
                return Cache.Where(x => { try { return x.Items.Length >= 0; } catch { return false; } }).ToList();
            }
        }
    }
}
