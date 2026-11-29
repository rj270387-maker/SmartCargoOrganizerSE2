using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Library.Mathematics;


namespace SmartCargoOrganizerSE2
{
    public enum CargoCategory { None, Ore, Ingot, Component, ToolAmmo, Overflow }

    public static class CargoSorterEngine
    {
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);
        private const int VK_F7 = 0x76;
        private const int VK_F8 = 0x77;

        private static DispatcherTimer _timer;
        private static bool _f7WasDown, _f8WasDown;
        private static long _lastAutoSortMs;
        private static TextBlock _statusLabel; public static int LastBoxCount, LastTargetCount;
        public static long LastStatusTickMs;
        public static string LastStatusText = string.Empty;

        public static void Start()
        {
            if (_timer != null) return;
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            _timer.Tick += (_, _) => Tick();
            _timer.Start();
        }

        public static void AttachStatusLabel(TextBlock label) => _statusLabel = label;
        private static void SetStatus(string msg) { LastStatusText = msg; LastStatusTickMs = Environment.TickCount64; if (_statusLabel != null) _statusLabel.Text = msg; }

        public static void Tick()
        {
            try
            {
                bool f7Down = (GetAsyncKeyState(VK_F7) & 0x8000) != 0;
                if (f7Down && !_f7WasDown)
                {
                    int moved = RunSortCycle();
                    SetStatus(CargoSearchOverlay.IsRu
                        ? (moved > 0 ? $"Отсортировано: {moved}" : "Склад уже отсортирован")
                        : (moved > 0 ? $"Sorted stacks: {moved}" : "Cargo already sorted"));
                }
                _f7WasDown = f7Down;

                bool f8Down = (GetAsyncKeyState(VK_F8) & 0x8000) != 0;
                if (f8Down && !_f8WasDown) CargoSearchOverlay.Toggle();
                _f8WasDown = f8Down;

                long now = Environment.TickCount64;
                if (false && now - _lastAutoSortMs >= 3000)
                {
                    _lastAutoSortMs = now;
                    int moved = RunSortCycle();
                    if (moved > 0)
                        SetStatus(CargoSearchOverlay.IsRu ? $"Автосортировка: +{moved}" : $"Auto-sorted: +{moved}");
                }
            }
            catch { }
        }
        public static CargoCategory DetectContainerTag(string customName)
        {
            if (string.IsNullOrWhiteSpace(customName)) return CargoCategory.None;
            string n = customName.Trim();
            if (n.Contains("[Ignore]", StringComparison.OrdinalIgnoreCase) || n.Contains("[Locked]", StringComparison.OrdinalIgnoreCase)) return CargoCategory.None;
            if (n.Contains("[Ore]", StringComparison.OrdinalIgnoreCase) || n.Contains("[Руда]", StringComparison.OrdinalIgnoreCase) || n.Equals("Ore", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Руда", StringComparison.OrdinalIgnoreCase)) return CargoCategory.Ore;
            if (n.Contains("[Ingot]", StringComparison.OrdinalIgnoreCase) || n.Contains("[Слитки]", StringComparison.OrdinalIgnoreCase) || n.Equals("Ingot", StringComparison.OrdinalIgnoreCase) || n.Equals("Ingots", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Слитки", StringComparison.OrdinalIgnoreCase)) return CargoCategory.Ingot;
            if (n.Contains("[Component]", StringComparison.OrdinalIgnoreCase) || n.Contains("[Детали]", StringComparison.OrdinalIgnoreCase) || n.Equals("Component", StringComparison.OrdinalIgnoreCase) || n.Equals("Components", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Детали", StringComparison.OrdinalIgnoreCase)) return CargoCategory.Component;
            if (n.Contains("[Tool]", StringComparison.OrdinalIgnoreCase) || n.Contains("[Ammo]", StringComparison.OrdinalIgnoreCase) || n.Contains("[Инструменты]", StringComparison.OrdinalIgnoreCase) || n.Equals("Tool", StringComparison.OrdinalIgnoreCase) || n.Equals("Tools", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Инструменты", StringComparison.OrdinalIgnoreCase)) return CargoCategory.ToolAmmo;
            if (n.Contains("[Overflow]", StringComparison.OrdinalIgnoreCase) || n.Contains("[Склад]", StringComparison.OrdinalIgnoreCase) || n.Equals("Overflow", StringComparison.OrdinalIgnoreCase) || n.Equals("Склад", StringComparison.OrdinalIgnoreCase) || n.Equals("Разное", StringComparison.OrdinalIgnoreCase)) return CargoCategory.Overflow;
            return CargoCategory.None;
        }

        public static CargoCategory ClassifyItem(object def)
        {
            if (def == null) return CargoCategory.None;
            try
            {
                var tStr = def.GetType().GetProperty("Type")?.GetValue(def)?.ToString() ?? string.Empty;
                if (tStr.Equals("Ore", StringComparison.OrdinalIgnoreCase)) return CargoCategory.Ore;
                if (tStr.Equals("Ingot", StringComparison.OrdinalIgnoreCase)) return CargoCategory.Ingot;
                if (tStr.Equals("Component", StringComparison.OrdinalIgnoreCase)) return CargoCategory.Component;
                if (tStr.Equals("Tool", StringComparison.OrdinalIgnoreCase) || tStr.Equals("Weapon", StringComparison.OrdinalIgnoreCase) || tStr.Equals("Ammo", StringComparison.OrdinalIgnoreCase)) return CargoCategory.ToolAmmo;
            }
            catch { }

            string s = def.ToString()?.ToLowerInvariant() ?? string.Empty;
            if (s.Contains("ore") || s.Contains("stone") || s.Contains("ice") || s.Contains("scrap")) return CargoCategory.Ore;
            if (s.Contains("ingot") || s.Contains("wafer") || s.Contains("powder") || s.Contains("bar")) return CargoCategory.Ingot;
            if (s.Contains("component") || s.Contains("plate") || s.Contains("grid") || s.Contains("tube") || s.Contains("motor") || s.Contains("computer") || s.Contains("display") || s.Contains("glass") || s.Contains("girder") || s.Contains("parts") || s.Contains("compressor") || s.Contains("turbine") || s.Contains("coating") || s.Contains("module")) return CargoCategory.Component;
            if (s.Contains("welder") || s.Contains("grinder") || s.Contains("drill") || s.Contains("rifle") || s.Contains("ammo") || s.Contains("bottle") || s.Contains("tool") || s.Contains("pistol")) return CargoCategory.ToolAmmo;
            return CargoCategory.Overflow;
        }

        private static bool MatchesSpecificBox(string boxName, string itemStr)
        {
            if (string.IsNullOrWhiteSpace(boxName)) return false;
            string b = boxName.Trim().ToLowerInvariant();
            string it = itemStr.ToLowerInvariant();
            if ((b == "железо" || b == "iron") && it.Contains("iron")) return true;
            if ((b == "лёд" || b == "лед" || b == "ice") && it.Contains("ice")) return true;
            if ((b == "кобальт" || b == "cobalt") && it.Contains("cobalt")) return true;
            if ((b == "медь" || b == "copper") && it.Contains("copper")) return true;
            if ((b == "кремний" || b == "silicon") && it.Contains("silicon")) return true;
            if ((b == "никель" || b == "nickel") && it.Contains("nickel")) return true;
            if ((b == "магний" || b == "magnesium") && it.Contains("magnesium")) return true;
            if ((b == "серебро" || b == "silver") && it.Contains("silver")) return true;
            if ((b == "золото" || b == "gold") && it.Contains("gold")) return true;
            if ((b == "платина" || b == "platinum") && it.Contains("platinum")) return true;
            if ((b == "уран" || b == "uranium") && it.Contains("uranium")) return true;
            if ((b == "камень" || b == "stone") && it.Contains("stone")) return true;
            return false;
        }
        private static int CompactContainerStacks(InventoryComponent inv)
        {
            int merged = 0;
            try
            {
                var items = inv.Items;
                for (int i = items.Length - 1; i > 0; i--)
                {
                    if (i >= items.Length) continue; var amt = items[i].Amount;
                    if (amt <= FixedPoint.Zero) continue;
                    var def = inv.GetItemDefinition(i);
                    if (def == null) continue;
                    for (int j = 0; j < i; j++)
                    {
                        if (items[j].Amount <= FixedPoint.Zero) continue;
                        if (inv.GetItemDefinition(j) != def) continue;
                        inv.TransferByDef(inv, def, j, amt, true);
                        if (inv.Items[i].Amount < amt) { merged++; break; }
                    }
                }
            }
            catch { }
            return merged;
        }

        public static int RunSortCycle()
        {
            Se2CargoHelper.TryGetLocalPlayer(out var localId, out var playerEnt);
            var snapshot = new HashSet<InventoryComponent>(CargoSearchOverlay.LastVisibleContainers);
            if (snapshot.Count == 0)
                foreach (var a in CargoSearchOverlay.GetActiveContainers()) snapshot.Add(a);

            int moved = 0;
            var allBoxes = new List<(InventoryComponent Inv, string Name, CargoCategory Cat)>();
            foreach (var inv in snapshot)
            {
                if (inv?.Entity?.Scene == null || inv.Entity == playerEnt || inv.Items.Length == 40 || inv.Items.Length == 40) continue;
                string name = Se2CargoHelper.GetContainerCustomName(inv.Entity);
                if (!(inv.Entity.DebugName?.Contains("CargoContainer", StringComparison.OrdinalIgnoreCase) ?? false)) continue;
                // compact disabled
                allBoxes.Add((inv, name, DetectContainerTag(name)));
            }

            LastBoxCount = allBoxes.Count; LastTargetCount = allBoxes.Count(b => b.Cat != CargoCategory.None || b.Name.Length < 15); foreach (var src in allBoxes)
            {
                var totals = new Dictionary<ItemDefinition, FixedPoint>();
                int len = src.Inv.Items.Length;
                for (int i = 0; i < len; i++)
                {
                    var amt = src.Inv.Items[i].Amount;
                    if (amt <= FixedPoint.Zero) continue;
                    var def = src.Inv.GetItemDefinition(i);
                    if (def == null) continue;
                    totals[def] = totals.TryGetValue(def, out var prev) ? prev + amt : amt;
                }

                foreach (var kv in totals)
                {
                    var def = kv.Key;
                    var totalAmt = kv.Value;
                    string defStr = def.ToString() ?? string.Empty;
                    if (MatchesSpecificBox(src.Name, defStr)) continue;

                    var targets = allBoxes.Where(b => b.Inv != src.Inv && MatchesSpecificBox(b.Name, defStr)).Select(b => b.Inv).ToList();
                    if (targets.Count == 0)
                    {
                        var cat = ClassifyItem(def);
                        if (cat == CargoCategory.None || src.Cat == cat) continue;
                        targets = allBoxes.Where(b => b.Inv != src.Inv && b.Cat == cat).Select(b => b.Inv).ToList();
                        if (targets.Count == 0 && src.Cat == CargoCategory.None)
                            targets = allBoxes.Where(b => b.Inv != src.Inv && b.Cat == CargoCategory.Overflow).Select(b => b.Inv).ToList();
                    }

                    foreach (var target in targets)
                    {
                        var res = src.Inv.TransferByDef(target, def, null, totalAmt, true);
                        if (res > FixedPoint.Zero)
                        {
                            moved++;
                            if (moved >= 25) return moved;
                            break;
                        }
                    }
                }
            }
            return moved;
        }
    }
}

























