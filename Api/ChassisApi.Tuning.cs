// Copyright (c) 2026 DooDesch. DooDesch API License (see LICENSE.md): you may copy this file unchanged.
using System;
using System.Collections.Generic;
using Chassis.Tune;

namespace Chassis.Api
{
    public static partial class ChassisApi
    {
        // ---- tuning ------------------------------------------------------------------------------------------------
        //
        // A car's tuning is a list of keys: part.<slot> (part id), paint and paint2 (RRGGBB,finish), rims (RRGGBB,finish),
        // xenon (RRGGBB), neon (RRGGBB,sides from f b l r), tint (RRGGBBAA), smoke (RRGGBB), horn (sound name), and keys
        // of your own. Every setter asks the host: it accepts a request from the car's owner, and everything a mod or the
        // console does on the host itself. Refusals are logged with the reason. The host saves the tuning of player
        // cars with the game.

        /// <summary>Raised on every peer with the car and the key after its tuning changed ("*": everything at once).</summary>
        public static event Action<LandVehicle, string> TuningChanged;

        /// <summary>Adds or replaces a tuning part. Register the same parts on every peer; cars that carry it rebuild.</summary>
        public static void RegisterTuningPart(TuningPart part) => Catalog.Register(part);

        /// <summary>Removes a tuning part; cars that carry it show the stock part until it is registered again.</summary>
        public static bool RemoveTuningPart(string id) => Catalog.Remove(id);

        /// <summary>The registered part with this id, or null.</summary>
        public static TuningPart TuningPartById(string id) => Catalog.Get(id);

        /// <summary>The registered parts that fit this car, optionally only one slot.</summary>
        public static List<TuningPart> TuningParts(LandVehicle vehicle, string slot = null)
        {
            var list = new List<TuningPart>();
            string code = CodeOf(vehicle);
            foreach (var p in Catalog.All)
                if (p.FitsCode(code) && (slot == null || string.Equals(p.Slot, slot, StringComparison.OrdinalIgnoreCase))) list.Add(p);
            return list;
        }

        /// <summary>Installs a part into its slot, replacing what was there.</summary>
        public static bool InstallPart(LandVehicle vehicle, string partId)
        {
            var p = Catalog.Get(partId);
            if (p == null) { Core.Log.Warning("[Tuning] InstallPart: no part '" + partId + "' is registered."); return false; }
            return State.Request(vehicle, "part." + p.Slot, p.Id, "InstallPart");
        }

        /// <summary>Takes the part out of a slot; the car shows the stock part again.</summary>
        public static bool RemovePart(LandVehicle vehicle, string slot) => State.Request(vehicle, "part." + slot, "", "RemovePart");

        /// <summary>The part id in a slot, or null for stock.</summary>
        public static string InstalledPart(LandVehicle vehicle, string slot) => State.Get(vehicle, "part." + slot);

        /// <summary>Paints the body, or with <paramref name="secondary"/> the second paint (secondary paint targets and "paint2" parts), in any colour with a finish from <see cref="TuningFinish"/>.</summary>
        public static bool SetPaint(LandVehicle vehicle, Color colour, string finish = TuningFinish.Classic, bool secondary = false)
            => State.Request(vehicle, secondary ? "paint2" : "paint", Values.Hex(colour) + "," + (finish ?? TuningFinish.Classic), "SetPaint");

        /// <summary>
        /// Names the material slots that take this car's body paint, for a car whose visible body is not its
        /// <c>VehicleColor.BodyMeshes</c> (a model of your own on a stock car). Set it on every peer. Null goes back to
        /// the body meshes. A paint already on the car moves to the new slots.
        /// </summary>
        public static void SetPaintTargets(LandVehicle vehicle, IEnumerable<PaintTarget> targets) => Paint.SetTargets(vehicle, targets);

        /// <summary>The same for every car of a vehicle code; a target set on the car itself comes first. Null removes it.</summary>
        public static void SetPaintTargets(string code, Func<LandVehicle, IEnumerable<PaintTarget>> targets) => Paint.SetTargets(code, targets);

        /// <summary>The material slots the car's body paint goes on now.</summary>
        public static List<PaintTarget> PaintTargetsOf(LandVehicle vehicle) => Paint.TargetsOf(vehicle, out _);

        /// <summary>
        /// True when a mod named this car's paint targets. The game's own colours (<c>LandVehicle.ApplyColor</c>) still
        /// paint the vanilla body, so a shop offers only custom paint for such a car.
        /// </summary>
        public static bool HasOwnPaintTargets(LandVehicle vehicle)
        {
            Paint.TargetsOf(vehicle, out bool own);
            return own;
        }

        /// <summary>True when the car has <see cref="PaintTarget.Secondary"/> targets, so the second paint shows on its body.</summary>
        public static bool HasSecondPaint(LandVehicle vehicle) => Paint.TargetsOf(vehicle, out _).Exists(t => t.Secondary);

        /// <summary>
        /// Paints material slots that belong to no tuned car, on this machine only: e.g. a model that stays when the car
        /// it rides on is gone. <paramref name="paint"/> is a "paint" value (RRGGBB,finish); null or empty puts the
        /// original materials back. The mod saves and syncs the value itself.
        /// </summary>
        public static bool PaintRenderers(IEnumerable<PaintTarget> targets, string paint) => Paint.PaintFree(targets, paint);

        /// <summary>Back to the vanilla paint.</summary>
        public static bool ClearPaint(LandVehicle vehicle, bool secondary = false) => State.Request(vehicle, secondary ? "paint2" : "paint", "", "ClearPaint");

        /// <summary>Rim colour; null for the stock rim colour.</summary>
        public static bool SetRimColor(LandVehicle vehicle, Color? colour, string finish = TuningFinish.Metal)
            => State.Request(vehicle, "rims", colour.HasValue ? Values.Hex(colour.Value) + "," + (finish ?? TuningFinish.Metal) : "", "SetRimColor");

        /// <summary>Headlight colour; null for the stock headlights.</summary>
        public static bool SetXenon(LandVehicle vehicle, Color? colour) => State.Request(vehicle, "xenon", colour.HasValue ? Values.Hex(colour.Value) : "", "SetXenon");

        /// <summary>Underglow in a colour on the given sides ("fblr": front, back, left, right); null switches it off.</summary>
        public static bool SetNeon(LandVehicle vehicle, Color? colour, string sides = "fblr")
            => State.Request(vehicle, "neon", colour.HasValue ? Values.Hex(colour.Value) + "," + (string.IsNullOrEmpty(sides) ? "fblr" : sides) : "", "SetNeon");

        /// <summary>Window glass colour with its alpha as the darkness; null for the profile's tint. Needs the base interior.</summary>
        public static bool SetWindowTint(LandVehicle vehicle, Color? tint) => State.Request(vehicle, "tint", tint.HasValue ? Values.HexA(tint.Value) : "", "SetWindowTint");

        /// <summary>Drift smoke colour; null for the stock white. The smoke shows on the driver's screen, as in vanilla.</summary>
        public static bool SetTyreSmoke(LandVehicle vehicle, Color? colour) => State.Request(vehicle, "smoke", colour.HasValue ? Values.Hex(colour.Value) : "", "SetTyreSmoke");

        /// <summary>Horn sound from <see cref="RegisterSound"/>; null or empty for the profile's horn.</summary>
        public static bool SetHorn(LandVehicle vehicle, string sound) => State.Request(vehicle, "horn", sound ?? "", "SetHorn");

        /// <summary>Sets any tuning key; an empty value removes it.</summary>
        public static bool SetTuning(LandVehicle vehicle, string key, string value) => State.Request(vehicle, key, value, "SetTuning");

        /// <summary>The value of one tuning key, or null.</summary>
        public static string GetTuning(LandVehicle vehicle, string key) => State.Get(vehicle, key);

        /// <summary>A copy of every tuning key of a car.</summary>
        public static Dictionary<string, string> Tuning(LandVehicle vehicle) => new Dictionary<string, string>(State.Of(vehicle), StringComparer.OrdinalIgnoreCase);

        // ---- preview -----------------------------------------------------------------------------------------------
        //
        // A shop shows a part or a colour before the player buys it. A preview changes the car on this machine only: it
        // is not sent to the host, not saved and does not raise TuningChanged. It sits on top of the real tuning until
        // EndPreview; a real change underneath still shows where the preview does not cover it.

        /// <summary>
        /// Shows a tuning key on this machine only. Same keys and values as <see cref="SetTuning"/>; an empty value shows
        /// the key removed, key "*" with an empty value shows the whole car stock.
        /// </summary>
        public static bool PreviewTuning(LandVehicle vehicle, string key, string value) => State.Preview(vehicle, key, value, "PreviewTuning");

        /// <summary>Shows a part in its slot on this machine only.</summary>
        public static bool PreviewPart(LandVehicle vehicle, string partId)
        {
            var p = Catalog.Get(partId);
            if (p == null) { Core.Log.Warning("[Tuning] PreviewPart: no part '" + partId + "' is registered."); return false; }
            return State.Preview(vehicle, "part." + p.Slot, p.Id, "PreviewPart");
        }

        /// <summary>Ends the preview of one key, or every preview on the car when <paramref name="key"/> is null.</summary>
        public static bool EndPreview(LandVehicle vehicle, string key = null) => State.EndPreview(vehicle, key, "EndPreview");

        /// <summary>Whether the car shows a preview on this machine.</summary>
        public static bool IsPreviewing(LandVehicle vehicle) => vehicle != null && State.HasPreview(vehicle);

        /// <summary>The value the car shows on this machine: the preview where there is one, else the real tuning.</summary>
        public static string ShownTuning(LandVehicle vehicle, string key) => vehicle == null ? null : State.GetShown(vehicle, key);

        /// <summary>The driving factors of all parts on the car together.</summary>
        public static TuningStats TuningStatsOf(LandVehicle vehicle)
        {
            var c = Tune.Apply.Find(vehicle);
            return c?.Stats ?? new TuningStats();
        }

        /// <summary>
        /// Metres the car's body stands higher than stock on level ground, from its ride height and the growth of its
        /// wheels (negative: lower).
        /// </summary>
        public static float RideLift(LandVehicle vehicle) => Handling.LiftOf(vehicle);

        /// <summary>
        /// Pushes one wheel out of the body by some metres, on this machine only: hydraulics. On the machine that
        /// simulates the car the body rises over that wheel; everywhere else only the wheel moves. It is not saved or
        /// sent; 0 takes it back. <paramref name="wheel"/> is the index in <c>LandVehicle.wheels</c> (<c>Wheels</c> on game 0.4.8).
        /// </summary>
        public static void SetWheelDrop(LandVehicle vehicle, int wheel, float metres) => Handling.SetDrop(vehicle, wheel, metres);

        /// <summary>Puts the whole car back to stock.</summary>
        public static bool ClearTuning(LandVehicle vehicle) => State.Request(vehicle, State.ClearAll, "", "ClearTuning");

        internal static void RaiseTuning(LandVehicle vehicle, string key)
        {
            if (TuningChanged == null || vehicle == null) return;
            try { TuningChanged(vehicle, key); }
            catch (Exception e) { Core.Log.Error("[Tuning] a TuningChanged handler failed: " + e); }
        }
    }
}
