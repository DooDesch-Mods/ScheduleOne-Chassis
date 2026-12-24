using System.Collections.Generic;
using DooDesch.Compat;
#if IL2CPP
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using WheelList = Il2CppSystem.Collections.Generic.List<Il2CppScheduleOne.Vehicles.Wheel>;
#else
using WheelList = System.Collections.Generic.List<ScheduleOne.Vehicles.Wheel>;
#endif

namespace Chassis.Compat
{
    /// <summary>
    /// Game members that 0.4.7 and 0.4.8 name or type differently. They are read by name, so one DLL runs on both.
    /// </summary>
    internal static class GameMembers
    {
        /// <summary>
        /// The car's wheels: <c>wheels</c> on 0.4.7, <c>Wheels</c> on 0.4.8. Never null: without a list from the game it
        /// is empty.
        /// </summary>
        internal static WheelList AllWheels(this LandVehicle v) => GameCompat.Get<WheelList>(v, "Wheels", "wheels") ?? new WheelList();

        private static readonly List<WheelCollider> _driven = new List<WheelCollider>();
        private static bool _unknownDriven;

        /// <summary>
        /// The colliders of the driven wheels. 0.4.7 lists the colliders in <c>driveWheels</c>, 0.4.8 the wheels in
        /// <c>_driveWheels</c>. The returned list is reused by the next call.
        /// </summary>
        internal static List<WheelCollider> DriveWheelColliders(this LandVehicle v)
        {
            _driven.Clear();
            object wheels = GameCompat.Get<object>(v, "_driveWheels", "driveWheels");
            switch (wheels)
            {
#if IL2CPP
                case Il2CppReferenceArray<WheelCollider> colliders:
                    foreach (var c in colliders) if (c != null) _driven.Add(c);
                    break;
                case Il2CppReferenceArray<Wheel> all:
                    foreach (var w in all) if (w != null && w.wheelCollider != null) _driven.Add(w.wheelCollider);
                    break;
#else
                case WheelCollider[] colliders:
                    foreach (var c in colliders) if (c != null) _driven.Add(c);
                    break;
                case Wheel[] all:
                    foreach (var w in all) if (w != null && w.wheelCollider != null) _driven.Add(w.wheelCollider);
                    break;
#endif
                case null:
                    break;
                default:
                    if (_unknownDriven) break;
                    _unknownDriven = true;
                    Core.Log.Error("[Compat] the driven wheels are a " + wheels.GetType().Name + " in this game version - the reverse speed cap is off.");
                    break;
            }
            return _driven;
        }

#if DEBUG
        /// <summary>
        /// The police pursuit level by name. The enum is nested in <c>PlayerCrimeData</c> on 0.4.7 and lives in
        /// <c>ScheduleOne.Law</c> on 0.4.8.
        /// </summary>
        internal static string PursuitName(GameCrimeData data) => GameCompat.Get<object>(data, "CurrentPursuitLevel")?.ToString() ?? "?";
#endif
    }
}
