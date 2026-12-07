using System;
using Chassis.Instruments;
using Chassis.Net;
using DooDesch.Compat;
using HarmonyLib;

namespace Chassis.Vehicles
{
    /// <summary>
    /// Keeps Chassis' files in the save folder. At the end of a save, vanilla deletes every file in the folder that no
    /// saveable claimed (<c>ClearBaseLevelOutdatedSaves</c>), which took <c>Chassis.vehicles</c> and
    /// <c>Chassis.instruments</c> with it (and now <c>Chassis.tuning</c> and <c>Chassis.glovebox</c>). The prefix reads both files before that can happen, the postfix claims
    /// their names and writes them again.
    /// </summary>
    [HarmonyPatch(typeof(GameSaveManager), nameof(GameSaveManager.Save), new Type[] { typeof(string) })]
    internal static class SaveFiles
    {
        private static void Prefix()
        {
            if (!ChassisNet.IsHost) return;
            try { Fleet.EnsureLoaded(); Store.EnsureLoaded(); Tune.State.EnsureLoaded(); Glovebox.EnsureLoaded(); }
            catch (Exception e) { Core.Log.Error("[Save] reading Chassis' files before the save failed: " + e); }
        }

        private static void Keep(object approved, string file)
        {
            if (!(GameCompat.Call(approved, new[] { "Contains" }, file) is bool known))
            {
                Core.Log.Warning("[Save] could not ask the game's list of kept files for '" + file + "'.");
                return;
            }
            if (!known) GameCompat.Call(approved, new[] { "Add" }, file);
        }

        private static void Postfix(GameSaveManager __instance)
        {
            if (!ChassisNet.IsHost) return;
            try
            {
                // 0.4.7: public ApprovedBaseLevelPaths, 0.4.8: private _approvedBaseLevelPaths; the list type differs
                // per backend, so it is used through its methods.
                object approved = GameCompat.Get<object>(__instance, "_approvedBaseLevelPaths", "ApprovedBaseLevelPaths");
                if (approved == null) Core.Log.Warning("[Save] the game has no list of kept files - Chassis' files may be deleted at the end of the save.");
                else
                {
                    Keep(approved, Fleet.FileName);
                    Keep(approved, Store.FileName);
                    Keep(approved, Tune.State.FileName);
                    Keep(approved, Glovebox.FileName);
                }
            }
            catch (Exception e) { Core.Log.Error("[Save] could not mark Chassis' files as kept: " + e); }
            try { Fleet.SaveWithGame(); }
            catch (Exception e) { Core.Log.Error("[Save] saving the owner records failed: " + e); }
            try { Store.Save(); }
            catch (Exception e) { Core.Log.Error("[Save] saving the cockpits failed: " + e); }
            try { Tune.State.Save(); }
            catch (Exception e) { Core.Log.Error("[Save] saving the tuning failed: " + e); }
            try { Glovebox.Save(); }
            catch (Exception e) { Core.Log.Error("[Save] saving the gloveboxes failed: " + e); }
        }
    }
}
