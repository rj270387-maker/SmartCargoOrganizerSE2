using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HarmonyLib;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Library.Mathematics;

namespace SmartCargoOrganizerSE2
{
    [HarmonyPatch]
    public static class UiScreenHookPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var detailType = AccessTools.TypeByName("Keen.Game2.Client.UI.Shared.UGC.Detail.DetailActions.DetailActionsControl");
            var asm = detailType?.Assembly;
            if (asm == null) yield break;

            foreach (var t in asm.GetTypes())
            {
                if (!typeof(Control).IsAssignableFrom(t) || t.IsAbstract) continue;
                if (t.Name == "DetailsScreen" || t.Name == "DetailActionsControl" ||
                    t.Name.Contains("Terminal", StringComparison.Ordinal) ||
                    t.Name.Contains("Inventory", StringComparison.Ordinal))
                {
                    foreach (var ctor in t.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        yield return ctor;
                }
            }
        }

        private static void Postfix(object __instance)
        {
            if (__instance is Control ctrl)
                CargoSearchOverlay.RegisterControl(ctrl);
        }
    }

    public static class CargoSearchOverlay
    {
        private static WeakReference<Control> _lastControl = new(null);
        private static DispatcherTimer _keyTimer;
        private static Border _card;
        private static Button _pillBtn;
        private static TextBox _searchBox;
        private static StackPanel _resultsPanel;
        private static TextBlock _statusLabel;
        private static bool _isOpen;
        private static bool? _manualRu;
        private static bool _refreshing; public static bool IsRu => _manualRu ?? (
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ru", StringComparison.OrdinalIgnoreCase) ||
            CultureInfo.InstalledUICulture.TwoLetterISOLanguageName.Equals("ru", StringComparison.OrdinalIgnoreCase));

        public static void InitGlobalHook() { }

        public static void RegisterControl(Control ctrl)
        {
            if (ctrl == null) return;
            _lastControl.SetTarget(ctrl);
            ctrl.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(EnsurePillAttached);
            if (_keyTimer == null)
            {
                _keyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                _keyTimer.Tick += (_, _) => CargoSorterEngine.Tick();
                _keyTimer.Start();
                Plugin.Log($"UI hooked ({ctrl.GetType().Name}) & DispatcherTimer started.");
            }
        }

        private static Panel FindRootHost()
        {
            if (_lastControl.TryGetTarget(out var ctrl) && ctrl != null)
            {
                var screen = ctrl.GetVisualAncestors().OfType<Control>().FirstOrDefault(v => v.GetType().Name == "DetailsScreen")
                             ?? (ctrl.GetVisualRoot() as Control);
                if (screen != null)
                    return screen.GetVisualDescendants().OfType<Grid>().FirstOrDefault(g => g.Bounds.Width > 800 && g.Bounds.Height > 400)
                           ?? screen.GetVisualDescendants().OfType<Panel>().FirstOrDefault();
            }
            return null;
        }

        private static void EnsurePillAttached()
        {
            var host = FindRootHost();
            if (host == null) return;
            if (_pillBtn == null)
            {
                _pillBtn = new Button
                {
                    Content = IsRu ? "Склад / Поиск (F8)" : "Cargo Search (F8)",
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 18, 28, 0),
                    Background = new SolidColorBrush(Color.Parse("#2563EB")),
                    Foreground = Brushes.White,
                    FontWeight = FontWeight.Bold,
                    Padding = new Thickness(12, 6),
                    ZIndex = 9998
                };
                _pillBtn.Click += (_, _) => Toggle();
            }
            if (_pillBtn.Parent != host)
            {
                try { if (_pillBtn.Parent is Panel oldP) oldP.Children.Remove(_pillBtn); } catch (Exception ex) { _resultsPanel?.Children.Add(new TextBlock { Text = "ERR: " + ex.Message, Foreground = Brushes.Red, TextWrapping = TextWrapping.Wrap }); } finally { _refreshing = false; }
                if (host is Grid g)
                {
                    if (g.RowDefinitions.Count > 0) Grid.SetRowSpan(_pillBtn, g.RowDefinitions.Count);
                    if (g.ColumnDefinitions.Count > 0) Grid.SetColumnSpan(_pillBtn, g.ColumnDefinitions.Count);
                }
                host.Children.Add(_pillBtn);
            }
        }

        public static void Toggle() => Dispatcher.UIThread.Post(() => { if (_isOpen) Hide(); else Show(); });
        private static void Hide() { _isOpen = false; if (_card != null) _card.IsVisible = false; }
        private static void Detach() { try { if (_card?.Parent is Panel p) p.Children.Remove(_card); } catch (Exception ex) { _resultsPanel?.Children.Add(new TextBlock { Text = "ERR: " + ex.Message, Foreground = Brushes.Red, TextWrapping = TextWrapping.Wrap }); } finally { _refreshing = false; } }
        public static void Cleanup() => Dispatcher.UIThread.Post(() => { _keyTimer?.Stop(); Detach(); _card = null; _isOpen = false; });

        private static void Show()
        {
            if (_card == null) BuildCard();
            var host = FindRootHost();
            if (host == null) return;
            if (_card.Parent != host)
            {
                Detach();
                if (host is Grid g)
                {
                    if (g.RowDefinitions.Count > 0) Grid.SetRowSpan(_card, g.RowDefinitions.Count);
                    if (g.ColumnDefinitions.Count > 0) Grid.SetColumnSpan(_card, g.ColumnDefinitions.Count);
                }
                host.Children.Add(_card);
            }
            _card.IsVisible = true; _isOpen = true; _searchBox?.Focus(); RefreshResults();
        }

        public static void UpdateOverlay()
        {
            if (_isOpen && _card != null && Environment.TickCount64 - CargoSorterEngine.LastStatusTickMs < 3500 && !string.IsNullOrEmpty(CargoSorterEngine.LastStatusText))
                if (_statusLabel != null) _statusLabel.Text = CargoSorterEngine.LastStatusText;
        }

        private static void BuildCard()
        {
            _card = new Border { Width = 430, Height = 500, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 28, 0), Background = new SolidColorBrush(Color.Parse("#EB121822")), BorderBrush = new SolidColorBrush(Color.Parse("#3B82F6")), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(10), Padding = new Thickness(14), ZIndex = 9999 };
            var stack = new StackPanel { Spacing = 10 };
            var hdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
            var ttl = new TextBlock { Text = IsRu ? "Smart Cargo • Поиск и сортировка" : "Smart Cargo Organizer • Search & Sort", FontSize = 15, FontWeight = FontWeight.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
            var langBtn = new Button { Content = IsRu ? "EN" : "RU", Background = new SolidColorBrush(Color.Parse("#1E3A8A")), Foreground = Brushes.White, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(8, 2) };
            langBtn.Click += (_, _) => { _manualRu = !IsRu; Detach(); _card = null; Show(); };
            var cls = new Button { Content = "X", Background = new SolidColorBrush(Color.Parse("#263142")), Foreground = Brushes.White, Padding = new Thickness(8, 2) };
            cls.Click += (_, _) => Hide();
            Grid.SetColumn(ttl, 0); Grid.SetColumn(langBtn, 1); Grid.SetColumn(cls, 2);
            hdr.Children.Add(ttl); hdr.Children.Add(langBtn); hdr.Children.Add(cls); stack.Children.Add(hdr);

            _searchBox = new TextBox { Watermark = IsRu ? "Поиск (Plate, Ore, Ingot)..." : "Search (Plate, Iron, Motor)...", Background = new SolidColorBrush(Color.Parse("#1E2634")), Foreground = Brushes.White, BorderBrush = new SolidColorBrush(Color.Parse("#475569")), Padding = new Thickness(8, 6) };
            _searchBox.TextChanged += (_, _) => RefreshResults();
            stack.Children.Add(_searchBox);

            var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            var sortBtn = new Button { Content = IsRu ? "Сортировать (F7)" : "Sort Now (F7)", Background = new SolidColorBrush(Color.Parse("#2563EB")), Foreground = Brushes.White, FontWeight = FontWeight.SemiBold, Padding = new Thickness(10, 5) };
            sortBtn.Click += (_, _) => { int m = CargoSorterEngine.RunSortCycle(); _statusLabel.Text = IsRu ? (m > 0 ? $"Отсортировано: {m}" : $"Нет переносов (ящиков: {CargoSorterEngine.LastBoxCount}, целей: {CargoSorterEngine.LastTargetCount})") : (m > 0 ? $"Sorted: {m}" : "Already sorted"); RefreshResults(); };
            _statusLabel = new TextBlock { Text = IsRu ? "Теги: [Руда] [Слитки] [Детали] [Склад]" : "Tags: [Ore] [Ingot] [Component] [Overflow]", FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#94A3B8")), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(sortBtn, 0); Grid.SetColumn(_statusLabel, 1); bar.Children.Add(sortBtn); bar.Children.Add(_statusLabel); stack.Children.Add(bar);

            _resultsPanel = new StackPanel { Spacing = 6 };
            stack.Children.Add(new ScrollViewer { Height = 345, Content = _resultsPanel });
            _card.Child = stack;
        }
                private static readonly System.Collections.Generic.Dictionary<string, string> RuDict = new(StringComparer.OrdinalIgnoreCase)
        {

        };
        private static string GetCleanItemName(object def)
        {
            string raw = def.ToString() ?? def.GetType().Name;
            int slash = raw.LastIndexOf('\\');
            if (slash > 0)
            {
                string folderPath = raw[..slash];
                int prevSlash = folderPath.LastIndexOf('\\');
                raw = prevSlash >= 0 ? folderPath[(prevSlash + 1)..] : folderPath;
            }
            raw = raw.Trim();

            string locKey = raw;
            try
            {
                var dnVal = def.GetType().GetProperty("DisplayName")?.GetValue(def);
                var eval = dnVal?.GetType().GetMethod("EvaluateText", Type.EmptyTypes)?.Invoke(dnVal, null)?.ToString();
                if (!string.IsNullOrWhiteSpace(eval)) locKey = eval.Trim();
            }
            catch (Exception ex) { _resultsPanel?.Children.Add(new TextBlock { Text = "ERR: " + ex.Message, Foreground = Brushes.Red, TextWrapping = TextWrapping.Wrap }); } finally { _refreshing = false; }

            if (RuDict.TryGetValue(locKey, out var ru) || RuDict.TryGetValue(raw, out ru))
                return IsRu ? $"{ru} ({raw})" : ru;

            return ItemLocalization.Translate(raw, raw, IsRu);
        }

        public static List<InventoryComponent> LastVisibleContainers = new(); public static List<InventoryComponent> GetActiveContainers()
        {
            var res = new List<InventoryComponent>();
            Se2CargoHelper.TryGetLocalPlayer(out _, out var playerEnt);
            foreach (var inv in InventoryCachePatch.GetSnapshot())
            {
                if (inv?.Entity == null || inv.Entity == playerEnt || inv.Items.Length == 40) continue;
                res.Add(inv);
            }
            return res;
        }

        private static void RefreshResults()
        {
            if (_resultsPanel == null) return;
            _resultsPanel.Children.Clear();
            if (!Se2CargoHelper.TryGetLocalPlayer(out var localId, out var playerEnt)) return;

            var baseInv = playerEnt.Components.OfType<InventoryComponent>().FirstOrDefault();
            var playerRelated = baseInv != null ? baseInv.GetAllRelatedInventories().Append(baseInv).Where(x => x != null).Distinct().ToList() : new System.Collections.Generic.List<InventoryComponent>();
            var playerInv = playerRelated.OrderByDescending(x => x.Items.Length).FirstOrDefault() ?? baseInv;
            string query = (_searchBox?.Text ?? string.Empty).Trim();

            var allInvs = new HashSet<InventoryComponent>(InventoryCachePatch.GetSnapshot()); if (baseInv != null) allInvs.Add(baseInv);
            if (playerEnt.Scene != null)
            {
                var m = playerEnt.Scene.GetType().GetMethods().FirstOrDefault(x => x.GetParameters().Length == 0 && typeof(System.Collections.IEnumerable).IsAssignableFrom(x.ReturnType) && x.Name.Contains("Entit"));
                if (m?.Invoke(playerEnt.Scene, null) is System.Collections.IEnumerable ents)
                    foreach (var obj in ents)
                        if (obj is Keen.VRage.DCS.Components.Entity ent)
                            foreach (var inv in ent.Components.OfType<InventoryComponent>())
                                allInvs.Add(inv);
            }

            int found = 0;
            
            var rawList = allInvs.Where(x => x?.Entity?.Scene != null && x.Entity != playerEnt && x.Items.Length != 40).ToList();
            var groups = rawList
                .Select(c => new { Inv = c, Net = c.GetType().GetProperty("ConveyorSystem")?.GetValue(c) })
                .Where(x => x.Net != null)
                .GroupBy(x => x.Net)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault();
            LastVisibleContainers = groups != null ? groups.Select(x => x.Inv).ToList() : rawList.Take(25).ToList(); foreach (var inv in LastVisibleContainers)
            {
                if (inv == null || inv.Entity == null || inv.Entity == playerEnt || !Se2CargoHelper.HasContainerAccess(inv.Entity, localId)) continue;
                string cName = Se2CargoHelper.GetContainerCustomName(inv.Entity);
                if (cName.Contains("Battery", StringComparison.OrdinalIgnoreCase) || cName == "Root Entity") continue;

                var items = inv.Items;
                for (int i = 0; i < items.Length; i++)
                {
                    var amt = items[i].Amount;
                    if (amt <= FixedPoint.Zero) continue;
                    var def = inv.GetItemDefinition(i);
                    if (def == null) continue;
                    


                    string displayName = GetCleanItemName(def);
                    if (!string.IsNullOrEmpty(query) && !displayName.Contains(query, StringComparison.OrdinalIgnoreCase) && !cName.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;

                    found++;
                    var row = new Border { Background = new SolidColorBrush(Color.Parse("#1E293B")), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 6) };
                    var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
                    var info = new StackPanel();
                    info.Children.Add(new TextBlock { Text = $"{displayName}  ×{Math.Round((double)amt, 1)}", Foreground = Brushes.White, FontWeight = FontWeight.SemiBold, FontSize = 13, TextWrapping = TextWrapping.Wrap });
                    info.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(cName) ? "Container" : cName, Foreground = new SolidColorBrush(Color.Parse("#60A5FA")), FontSize = 11 });

                    var srcCopy = inv; var defCopy = def; var amtCopy = amt;
                    var take10 = new Button { Content = "+10", Background = new SolidColorBrush(Color.Parse("#334155")), Foreground = Brushes.White, Margin = new Thickness(4, 0), Padding = new Thickness(8, 3) };
                    take10.Click += (_, _) =>
                    {
                        if (playerInv == null) return;
                        try
                        {
                            var req = amtCopy < (FixedPoint)10 ? amtCopy : (FixedPoint)10;
                            var moved = srcCopy.TransferByDef(playerInv, defCopy, 0, req, true);
                            if (moved <= FixedPoint.Zero) moved = srcCopy.TransferByDef(playerInv, defCopy, null, req, true);
                            if (_statusLabel != null) _statusLabel.Text = IsRu ? $"Взято: {moved}" : $"Took: {moved}";
                            RefreshResults();
                        }
                        catch (Exception ex) { Plugin.Log($"Take10 err: {ex.Message}"); }
                    };

                    var takeAll = new Button { Content = IsRu ? "Всё" : "All", Background = new SolidColorBrush(Color.Parse("#059669")), Foreground = Brushes.White, Padding = new Thickness(8, 3) };
                    takeAll.Click += (_, _) =>
                    {
                        if (playerInv == null) return;
                        try
                        {
                            var moved = srcCopy.TransferByDef(playerInv, defCopy, 0, amtCopy, true);
                            if (moved <= FixedPoint.Zero) moved = srcCopy.TransferByDef(playerInv, defCopy, null, amtCopy, true);
                            if (_statusLabel != null) _statusLabel.Text = IsRu ? $"Взято: {moved}" : $"Took: {moved}";
                            RefreshResults();
                        }
                        catch (Exception ex) { Plugin.Log($"TakeAll err: {ex.Message}"); }
                    };

                    Grid.SetColumn(info, 0); Grid.SetColumn(take10, 1); Grid.SetColumn(takeAll, 2);
                    grid.Children.Add(info); grid.Children.Add(take10); grid.Children.Add(takeAll);
                    row.Child = grid;
                    _resultsPanel.Children.Add(row);
                }
            }

            if (found == 0)
                _resultsPanel.Children.Add(new TextBlock { Text = IsRu ? "Ничего не найдено по запросу." : "No matching items found.", Foreground = new SolidColorBrush(Color.Parse("#94A3B8")), Margin = new Thickness(4, 12) });
        }
    }
}























