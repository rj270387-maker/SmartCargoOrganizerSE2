using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Keen.Game2.Client.GameSystems.PlayerControl;
using Keen.Game2.Simulation.GameSystems.Ownership;
using Keen.Game2.Simulation.GameSystems.Permissions;
using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.WorldObjects.Characters;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Plugins;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Library.Utils;

namespace SmartCargoOrganizerSE2
{
    public class Plugin : IPlugin
    {
        public static Plugin Instance { get; private set; }
        private static readonly string LogPath = ResolveLogPath();

        private static string ResolveLogPath()
        {
            try
            {
                string appData = Singleton<VRageCore>.Instance?.AppDataPath;
                if (!string.IsNullOrWhiteSpace(appData))
                {
                    Directory.CreateDirectory(appData);
                    return Path.Combine(appData, "SmartCargoOrganizerSE2.log");
                }
            }
            catch { }

            string fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SpaceEngineers2", "Plugins");
            try { Directory.CreateDirectory(fallback); } catch { }
            return Path.Combine(fallback, "SmartCargoOrganizerSE2.log");
        }

        public static void Log(string msg)
        {
            try { File.AppendAllText(LogPath, $"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}"); } catch { }
        }

        public Plugin()
        {
            Instance = this;
            Log("--- SmartCargoOrganizerSE2 starting ---");
            try
            {
                CargoSearchOverlay.InitGlobalHook();
                var harmony = new Harmony("com.rjohn.se2.smartcargoorganizer");
                foreach (Type type in Assembly.GetExecutingAssembly().GetTypes())
                {
                    if (type.GetCustomAttributes<HarmonyPatch>().Any())
                    {
                        try
                        {
                            harmony.CreateClassProcessor(type).Patch();
                            Log($"Patched {type.Name} successfully.");
                        }
                        catch (Exception ex) { Log($"Patch error {type.Name}: {ex.Message}"); }
                    }
                }
            }
            catch (Exception ex) { Log($"Startup error: {ex.Message}"); }
        }

        public void Update() => CargoSorterEngine.Tick();
        public void Dispose() => CargoSearchOverlay.Cleanup();
    }

    [HarmonyPatch(typeof(ClientPlayersSessionComponent), "Init")]
    public static class ClientPlayersInitPatch
    {
        static void Postfix(ClientPlayersSessionComponent __instance)
        {
            Se2CargoHelper.ClientPlayers = __instance;
        }
    }

    public static class Se2CargoHelper
    {
        public static ClientPlayersSessionComponent ClientPlayers;

        private static readonly FieldInfo ControllerControlledField =
            typeof(PlayerControllerComponent).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(f => f.FieldType == typeof(Entity));

        private static readonly MethodInfo PermGetOwnerMethod =
            AccessTools.Method(typeof(PermissionsSessionComponent), "GetOwner", new[] { typeof(Entity) });

        private static readonly MethodInfo PermHasOwnerAccessMethod =
            AccessTools.Method(typeof(PermissionsSessionComponent), "HasOwnerAccess", new[] { typeof(IdentityId?), typeof(IdentityId) });

        private static readonly MethodInfo PermIsFriendlyMethod =
            AccessTools.Method(typeof(PermissionsSessionComponent), "IsFriendly", new[] { typeof(IdentityId), typeof(Entity) });

        private static readonly PropertyInfo CustomNameProp =
            AccessTools.Property(typeof(CubeBlockComponent), "CustomName")
            ?? AccessTools.Property(typeof(CubeBlockComponent), "DisplayNameText")
            ?? AccessTools.Property(typeof(CubeBlockComponent), "DisplayName");

        public static PermissionsSessionComponent GetPermissions()
        {
            var cpEntity = ClientPlayers?.Entity;
            if (cpEntity == null) return null;
            foreach (var comp in cpEntity.Components)
            {
                if (comp is PermissionsSessionComponent p) return p;
            }
            return null;
        }

        public static string GetContainerCustomName(Entity entity)
        {
            if (entity == null) return string.Empty;
            try
            {
                foreach (var comp in entity.Components)
                {
                    if (comp == null) continue;
                    var f = comp.GetType().GetField("_displayName", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    if (f != null)
                    {
                        var val = f.GetValue(comp)?.ToString();
                        if (!string.IsNullOrWhiteSpace(val)) return val;
                    }
                    if (comp is CubeBlockComponent && CustomNameProp != null)
                    {
                        var val = CustomNameProp.GetValue(comp)?.ToString();
                        if (!string.IsNullOrWhiteSpace(val)) return val;
                    }
                }
                return entity.DebugName ?? string.Empty;
            }
            catch { return entity.DebugName ?? string.Empty; }
        }

        public static bool TryGetLocalPlayer(out IdentityId identity, out Entity controlledEntity)
        {
            identity = default;
            controlledEntity = null;
            var cp = ClientPlayers;
            if (cp != null)
            {
                identity = cp.LocalPlayerIdentity;
                var controller = cp.LocalPlayerController;
                if (controller != null && ControllerControlledField != null)
                    controlledEntity = ControllerControlledField.GetValue(controller) as Entity;
            }

            if (controlledEntity == null)
            {
                var entsList = InventoryCachePatch.GetSnapshot().Select(x => x?.Entity).Where(x => x != null).ToList();
                if (entsList.Count == 0 && cp?.Entity?.Scene != null)
                {
                    var m = cp.Entity.Scene.GetType().GetMethods().FirstOrDefault(x => x.GetParameters().Length == 0 && typeof(System.Collections.IEnumerable).IsAssignableFrom(x.ReturnType) && x.Name.Contains("Entit"));
                    if (m?.Invoke(cp.Entity.Scene, null) is System.Collections.IEnumerable scEnts)
                        foreach (var o in scEnts) if (o is Entity e) entsList.Add(e);
                }
                foreach (var ent in entsList)
                {
                    
                    if (ent == null) continue;
                    bool isChar = false;
                    OwnershipComponent own = null;
                    foreach (var c in ent.Components)
                    {
                        if (c is CharacterComponent) isChar = true;
                        else if (c is OwnershipComponent o) own = o;
                    }
                    if (isChar && (identity == default || (own != null && own.Owner.Equals(identity))))
                    {
                        controlledEntity = ent;
                        break;
                    }
                }
            }

            return controlledEntity != null;
        }

        public static bool HasContainerAccess(Entity containerEntity, IdentityId localIdentity)
        {
            if (containerEntity == null || containerEntity.Scene == null) return false;
            try
            {
                foreach (var comp in containerEntity.Components)
                {
                    if (comp is CharacterComponent) return false;
                }

                string debugName = containerEntity.DebugName ?? string.Empty;
                if (debugName.IndexOf("Delivery", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    debugName.IndexOf("Contract", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    debugName.IndexOf("NPC", StringComparison.OrdinalIgnoreCase) >= 0)
                    return false;

                var permissions = GetPermissions();
                if (permissions == null) return true;

                var owner = PermGetOwnerMethod?.Invoke(permissions, new object[] { containerEntity }) as IdentityId?;
                if (!owner.HasValue) return true;

                bool hasOwner = PermHasOwnerAccessMethod?.Invoke(permissions, new object[] { owner, localIdentity }) is bool b1 && b1;
                bool isFriend = PermIsFriendlyMethod?.Invoke(permissions, new object[] { localIdentity, containerEntity }) is bool b2 && b2;
                return hasOwner || isFriend;
            }
            catch { return false; }
        }
    }
}




