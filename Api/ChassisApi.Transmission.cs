// Copyright (c) 2026 DooDesch. DooDesch API License (see LICENSE.md): you may copy this file unchanged.
using System;
using Chassis.Vehicles;

namespace Chassis.Api
{
    public static partial class ChassisApi
    {
        // ---- gears -------------------------------------------------------------------------------------------------

        /// <summary>
        /// Gives every vehicle of a code a gearbox, vanilla cars included, or takes it away again with null. It wins over
        /// <see cref="ChassisProfile.Transmission"/>. Call it on every peer.
        /// </summary>
        /// <param name="code">A vehicle code such as "shitbox", or your own from <see cref="Assign"/>.</param>
        /// <param name="gears">The gearbox; ratios that make no sense are logged and the vehicle stays without one.</param>
        /// <example>
        /// Four gears for the Shitbox, and a sound of your own when they change:
        /// <code>
        /// ChassisApi.SetTransmission("shitbox", new TransmissionProfile { Ratios = new[] { 3.6f, 2.0f, 1.35f, 1f } });
        /// ChassisApi.GearChanged += (vehicle, from, to) => MySounds.Clunk(vehicle);
        /// </code>
        /// </example>
        public static void SetTransmission(string code, TransmissionProfile gears) => Transmission.Set(code, gears);

        /// <summary>Whether this vehicle has a gearbox.</summary>
        public static bool HasGears(LandVehicle vehicle) => Transmission.Of(vehicle) != null;

        /// <summary>The gear on every peer: -1 reverse, 0 neutral (also without a player at the wheel or without a gearbox), 1 and up.</summary>
        public static int Gear(LandVehicle vehicle) => Transmission.Of(vehicle)?.Gear ?? 0;

        /// <summary>The gear as the game's speed display shows it: "R", "N", "3", or "D3" in automatic mode; empty without a gearbox.</summary>
        public static string GearText(LandVehicle vehicle) => Transmission.Text(Transmission.Of(vehicle));

        /// <summary>Whether the driver shifts by hand.</summary>
        public static bool IsManual(LandVehicle vehicle) => Transmission.Of(vehicle)?.Manual ?? false;

        /// <summary>
        /// Shifts as if the driver did, e.g. for a paddle or a switch of your own. Works on the peer whose player drives, in
        /// manual mode.
        /// </summary>
        /// <returns>False when nothing shifted: nobody drives here, automatic mode, or a gear this speed does not allow.</returns>
        public static bool ShiftTo(LandVehicle vehicle, int gear) => Transmission.ShiftTo(vehicle, gear);

        /// <summary>Switches between manual and automatic, on the peer whose player drives. False when that is not possible here.</summary>
        public static bool SetManual(LandVehicle vehicle, bool manual) => Transmission.SetManual(vehicle, manual);

        /// <summary>Raised on every peer after a gear change, with the gear before and the gear now.</summary>
        public static event Action<LandVehicle, int, int> GearChanged;

        internal static void RaiseGear(LandVehicle v, int from, int to)
        {
            if (GearChanged == null) return;
            try { GearChanged(v, from, to); }
            catch (Exception e) { Core.Log.Error("[Gears] a GearChanged handler failed: " + e); }
        }
    }
}
