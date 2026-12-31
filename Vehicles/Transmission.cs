using System;
using System.Collections.Generic;
using System.Globalization;
using Chassis.Api;
using Chassis.Compat;
using Chassis.Instruments;
using Chassis.Interior;
using Chassis.Net;
using Chassis.Seating;
using HarmonyLib;

namespace Chassis.Vehicles
{
    /// <summary>
    /// Gears for the vehicles a mod gave a <see cref="TransmissionProfile"/>. The driver's own peer decides the gear, from
    /// the keys or by the automatic, and tells the others through the host:
    ///   req.gear vehicle player gear manual -> gear vehicle player gear manual
    /// The mode is kept with the car's switches (<see cref="Store"/>), so the host saves it and late joiners get it.
    ///
    /// Vanilla keeps doing the driving. Before it sets the torque of the drive wheels, the gear's share comes off the throttle
    /// (<see cref="Ease"/>); the brakes, the torque curve and the top speed stay vanilla's. Vehicles an NPC drives are left alone.
    /// </summary>
    internal static class Transmission
    {
        private const string ModeKey = "chassis.manual";
        private const float ScanSeconds = 0.5f;
        /// <summary>A lever whose model a mod adds late is looked for this many scans.</summary>
        private const int LeverTries = 20;
        /// <summary>Share of the shift the hand takes to the knob, and the lever into its slot.</summary>
        internal const float Phase = 0.45f;

        internal sealed class Lever
        {
            internal Transform T;
            internal Vector3 Knob;
            internal float Seconds;
            internal Quaternion Rest, FromParent;   // rest in the parent's space; the parent's turn seen from the frame
            internal Vector3 RestAt, Foot;          // in the parent's space
            internal float Forward, Side, ToForward, ToSide, Speed, Waited, KeepUntil;
            internal bool Settled = true;
        }

        internal sealed class Box
        {
            internal LandVehicle V;
            internal int Id;
            internal TransmissionProfile P;
            internal Gearset Gears;
            internal int Gear;
            internal bool Manual;
            internal float Top;
            internal Lever Lever;
            internal int Tries;
            internal bool HadDriver;
            // The driver's own peer only.
            internal bool Mine, Hold, Braked, Swapped, Eased;
            internal float Pedal, CutUntil, NextAuto, ResendAt;
            internal readonly List<WheelCollider> Wheels = new List<WheelCollider>();
        }

        private static readonly Dictionary<string, TransmissionProfile> _set = new Dictionary<string, TransmissionProfile>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int, Box> _boxes = new Dictionary<int, Box>();
        private static readonly HashSet<string> _warned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<int> _gone = new List<int>();
        private struct Word { internal int Player, Gear; internal bool Manual; }

        /// <summary>Gears that came before their car or their driver was ready here, by net id: 0.5 s late to find it, or still joining.</summary>
        private static readonly Dictionary<int, Word> _early = new Dictionary<int, Word>();
        private static float _next;

        // ---- which vehicles ----------------------------------------------------------------------------------------

        internal static void Set(string code, TransmissionProfile gears)
        {
            if (string.IsNullOrEmpty(code)) throw new ArgumentException("a gearbox needs a vehicle code");
            if (gears == null) _set.Remove(code);
            else _set[code] = gears;
            _warned.Remove(code);
            Core.Log.Msg("[Gears] '" + code + "' " + (gears != null ? "gets a gearbox with " + (gears.Ratios?.Length ?? 0) + " gears." : "loses its gearbox."));
            Changed(code);
        }

        /// <summary>
        /// A gearbox or a profile changed. A vanilla cabin that is already fitted gets or loses only its lever; what mods
        /// changed in its profile stays.
        /// </summary>
        internal static void Changed(string code)
        {
            ForgetAll();
            var fitted = ChassisApi.Get(code);
            if (BaseInterior.IsFitted(fitted) && BaseInterior.SetLever(fitted)) BaseInterior.Rebuild(code);
        }

        /// <summary>The gearbox a mod set for this code, or null; the profile's own is not looked at.</summary>
        internal static TransmissionProfile SetFor(string code) => code != null && _set.TryGetValue(code, out var p) ? p : null;

        internal static Box Of(LandVehicle lv) => lv != null && _boxes.TryGetValue(lv.GetInstanceID(), out var b) && b.P != null ? b : null;

        private static Box Bind(LandVehicle lv)
        {
            int key = lv.GetInstanceID();
            _boxes.TryGetValue(key, out var b);
            var profile = ChassisApi.For(lv);
            string code = ChassisApi.CodeOf(lv);
            var p = SetFor(code) ?? profile?.Transmission;
            Gearset gears = null;
            if (p != null && (b == null || b.P != p))
            {
                gears = new Gearset(p.Ratios, p.ReverseRatio, p.IdleRpm, p.RedlineRpm);
                if (!gears.Valid)
                {
                    if (_warned.Add(code)) Core.Log.Warning("[Gears] the gearbox of '" + code + "' is ignored: ratios must be above 0 and fall from gear to gear, and the redline must be above idle.");
                    p = null;
                }
            }
            if (p == null)
            {
                if (b != null) { Unbind(b); _boxes.Remove(key); }
                return null;
            }
            if (b == null) _boxes[key] = b = new Box { V = lv, Id = Ids.Of(lv) };
            if (gears != null)
            {
                Unbind(b);
                b.P = p;
                b.Gears = gears;
                b.Gear = Mathf.Min(b.Gear, gears.Count);
            }
            if (b.Id < 0) b.Id = Ids.Of(lv);
            b.Top = lv.TopSpeed * Mathf.Max(1f, Tune.Apply.Find(lv)?.Stats?.Gearing ?? 1f);
            // The driver's own word counts: the switches sent for someone who joins may still hold the mode from before.
            if (b.Mine) SetMode(b, b.Manual);
            else
            {
                bool manual = ManualOf(b);
                if (manual != b.Manual) { b.Manual = manual; Aim(b); }
            }
            if (b.Lever == null && p.Lever != null && b.Tries < LeverTries) BindLever(b, profile, code);
            if (_early.Count > 0 && lv.DriverPlayer != null && _early.TryGetValue(b.Id, out var early))
            {
                _early.Remove(b.Id);
                if (!lv.LocalPlayerIsDriver && Ids.Of(lv.DriverPlayer) == early.Player) Take(b, early.Gear, early.Manual);
            }
            return b;
        }

        private static bool ManualOf(Box b)
        {
            string modes = (b.P.Modes ?? "").ToLowerInvariant();
            if (modes == "manual") return true;
            if (modes == "automatic") return false;
            var cab = b.Id >= 0 ? Store.Of(b.Id) : null;
            return cab != null && cab.Controls.TryGetValue(ModeKey, out float v) && v > 0.5f;
        }

        /// <summary>Whether the driver may switch between automatic and manual.</summary>
        internal static bool Switchable(Box b)
        {
            string modes = (b?.P.Modes ?? "automatic").ToLowerInvariant();
            return modes != "manual" && modes != "automatic";
        }

        /// <summary>The lever back at rest and the wheels free, before a gearbox changes or goes.</summary>
        private static void Unbind(Box b)
        {
            Release(b);
            var l = b.Lever;
            if (l?.T != null) { l.T.localRotation = l.Rest; l.T.localPosition = l.RestAt; }
            b.Lever = null;
            b.Tries = 0;
        }

        /// <summary>A profile changed: every gearbox reads its settings and finds its lever again. Gears stay in.</summary>
        private static void ForgetAll()
        {
            foreach (var b in _boxes.Values) { Unbind(b); b.P = null; }
            _next = 0f;
        }

        internal static void Reset()
        {
            _boxes.Clear();
            _early.Clear();
            _next = 0f;
        }

        // ---- per frame ---------------------------------------------------------------------------------------------

        internal static void Tick()
        {
            if (Time.unscaledTime >= _next)
            {
                _next = Time.unscaledTime + ScanSeconds;
                foreach (var lv in Registry.All) if (lv != null) Bind(lv);
                _gone.Clear();
                foreach (var kv in _boxes) if (kv.Value.V == null) _gone.Add(kv.Key);
                foreach (int k in _gone) _boxes.Remove(k);
            }
            Box mine = null;
            foreach (var b in _boxes.Values)
            {
                if (b.P == null || b.V == null) continue;
                bool driven = b.V.DriverPlayer != null;
                if (b.HadDriver && !driven) { Release(b); b.Mine = b.Swapped = false; Apply(b, 0); }
                b.HadDriver = driven;
                if (b.V.LocalPlayerIsDriver) { mine = b; Mine(b); }
                Move(b, Time.deltaTime);
            }
            GearHud.Show(mine);
        }

        private static void Mine(Box b)
        {
            if (!b.Mine)
            {
                b.Mine = true;
                b.Wheels.Clear();
                foreach (var w in b.V.AllWheels()) if (w != null && w.wheelCollider != null) b.Wheels.Add(w.wheelCollider);
                Apply(b, b.Gears.Automatic(1, Mathf.Max(0f, b.V.Speed_Kmh), b.Top, 0f));
                Send(b);
                // The host may learn only after this who sits at the wheel; a second word a moment later settles it.
                b.ResendAt = Time.time + 1f;
            }
            else if (b.ResendAt > 0f && Time.time >= b.ResendAt) { b.ResendAt = 0f; Send(b); }

            if (GameInput.IsTyping || (b.V.State != null && !b.V.State.IsAcceptingInput)) return;
            if (Bindings.GearMode.Down() && Switchable(b)) SetManual(b.V, !b.Manual);
            int step = (Bindings.GearUp.Down() ? 1 : 0) - (Bindings.GearDown.Down() ? 1 : 0);
            if (step == 0 || !b.Manual) return;
            int to = b.Gears.Step(b.Gear, step, b.V.Speed_Kmh, b.Top);
            if (to != b.Gear) Shift(b, to);
        }

        internal static bool ShiftTo(LandVehicle lv, int gear)
        {
            var b = Of(lv);
            if (b == null || !b.Mine || !b.Manual || gear == b.Gear) return false;
            bool up = gear > b.Gear && b.Gear >= 1 && gear <= b.Gears.Count;
            if (!up && !b.Gears.Allows(gear, lv.Speed_Kmh, b.Top)) return false;
            Shift(b, gear);
            return true;
        }

        internal static bool SetManual(LandVehicle lv, bool manual)
        {
            var b = Of(lv);
            if (b == null || !b.Mine) return false;
            if (b.Manual == manual) return true;
            if (!Switchable(b)) return false;
            SetMode(b, manual);
            Send(b);
            Core.Log.Msg("[Gears] " + Registry.Name(lv) + " shifts " + (manual ? "by hand." : "by itself."));
            return true;
        }

        private static void SetMode(Box b, bool manual)
        {
            if (b.Id >= 0) Store.Of(b.Id).Controls[ModeKey] = manual ? 1f : 0f;
            manual = ManualOf(b);
            if (b.Manual == manual) return;
            b.Manual = manual;
            Aim(b);
        }

        private static void Shift(Box b, int gear)
        {
            b.CutUntil = Time.time + Mathf.Max(0f, b.P.ShiftSeconds);
            // Long enough in a gear that the next shift reads as one of its own.
            b.NextAuto = b.CutUntil + 0.4f;
            Apply(b, gear);
            Send(b);
        }

        private static void Apply(Box b, int gear)
        {
            int from = b.Gear;
            if (from == gear) return;
            b.Gear = gear;
            Aim(b);
            ChassisApi.RaiseGear(b.V, from, gear);
        }

        // ---- network -----------------------------------------------------------------------------------------------

        private static string S(int i) => i.ToString(CultureInfo.InvariantCulture);

        private static void Send(Box b)
        {
            int player = Ids.Of(Player.Local);
            if (b.Id >= 0 && player >= 0) ChassisNet.ToHost("req.gear", S(b.Id), S(player), S(b.Gear), b.Manual ? "1" : "0");
        }

        /// <summary>Host: a driver's gear, passed on once that player is known to sit in the vehicle.</summary>
        internal static void HostGear(int vehicle, int player, int gear, bool manual)
        {
            var lv = Registry.ById(vehicle);
            var p = Ids.PlayerById(player);
            if (lv == null || p == null || p.CurrentVehicle == null || p.CurrentVehicle.transform != lv.transform)
            {
                Core.Log.Msg("[Gears] gear for net " + vehicle + " from player net " + player + ", who does not sit in it - not passed on.");
                return;
            }
            ChassisNet.ToAll("gear", S(vehicle), S(player), S(gear), manual ? "1" : "0");
        }

        /// <summary>
        /// Everyone: a driver's gear. The driver's own peer is ahead of it already. It counts only while that player drives:
        /// the last word of one who just got out would leave an empty car in gear, or shift for the next driver.
        /// </summary>
        internal static void OnGear(int vehicle, int player, int gear, bool manual)
        {
            var lv = Registry.ById(vehicle);
            if (lv != null && lv.LocalPlayerIsDriver) return;
            var b = lv != null ? Of(lv) ?? Bind(lv) : null;
            if (b == null || Ids.Of(lv.DriverPlayer) != player) { _early[vehicle] = new Word { Player = player, Gear = gear, Manual = manual }; return; }
            _early.Remove(vehicle);
            Take(b, gear, manual);
        }

        private static void Take(Box b, int gear, bool manual)
        {
            SetMode(b, manual);
            Apply(b, Mathf.Clamp(gear, -1, b.Gears.Count));
        }

        /// <summary>Host: the gears of the cars being driven, for a client that joined late. The modes travel with the switches.</summary>
        internal static void HostReplay()
        {
            foreach (var b in _boxes.Values)
                if (b.P != null && b.V != null && b.V.DriverPlayer != null) ChassisNet.ToAll("gear", S(b.Id), S(Ids.Of(b.V.DriverPlayer)), S(b.Gear), b.Manual ? "1" : "0");
        }

        // ---- driving (the driver's peer) ---------------------------------------------------------------------------

        /// <summary>Vanilla: a pedal against the direction of travel brakes, down to walking pace.</summary>
        private static bool Brakes(float kmh, float pedal) => Mathf.Abs(kmh) >= Gearset.StandKmh && Mathf.Sign(kmh) != Mathf.Sign(pedal);

        /// <summary>
        /// By hand the lever picks the direction and the pedals keep their meaning: in reverse the forward key drives backwards
        /// and the other one brakes. From the throttle postfix in DriveInput, before anything else reads the throttle.
        /// </summary>
        internal static void Swap(LandVehicle lv)
        {
            var b = Of(lv);
            if (b == null || !b.Mine || !b.Manual || b.Gear >= 0) return;
            lv.currentThrottle = -lv.currentThrottle;
            b.Swapped = true;
        }

        /// <summary>From the prefix: vanilla finds its own value, should it not read the keys this time. Swapping twice would flip it.</summary>
        internal static void Unswap(LandVehicle lv)
        {
            var b = Of(lv);
            if (b == null || !b.Swapped) return;
            lv.currentThrottle = -lv.currentThrottle;
            b.Swapped = false;
        }

        /// <summary>From the throttle postfix in DriveInput, after the pedals were read: the automatic, and the pedal a gear has no use for.</summary>
        internal static void Drive(LandVehicle lv)
        {
            var b = Of(lv);
            if (b == null || !b.Mine) return;
            float kmh = lv.Speed_Kmh, pedal = lv.currentThrottle;
            if (!b.Manual)
            {
                int want;
                float ahead = Mathf.Max(0f, kmh);
                if (Gearset.Reverses(b.Gear < 0, kmh, pedal)) want = -1;
                else if (b.Gear < 1) want = b.Gears.Automatic(1, ahead, b.Top, pedal);
                // The shortest time in a gear must not hold the car at the rev limit; with nitro it gets there sooner.
                else want = Time.time < b.NextAuto && b.Gears.Pull(b.Gear, ahead, b.Top) > 0f ? b.Gear : b.Gears.Automatic(b.Gear, ahead, b.Top, Mathf.Max(0f, pedal));
                if (want != b.Gear) Shift(b, want);
            }
            // A throttle against the gear never drives the other way: it brakes and then holds the car.
            bool against = b.Gear < 0 ? pedal > 0f : pedal < 0f;
            b.Hold = against && !Brakes(kmh, pedal);
            if (b.Hold) { b.Pedal = pedal; lv.currentThrottle = 0f; }
        }

        private static void Release(Box b)
        {
            b.Hold = false;
            if (!b.Braked) return;
            b.Braked = false;
            foreach (var wc in b.Wheels) if (wc != null) wc.brakeTorque = 0f;
        }

        /// <summary>As strong as vanilla's own brake at walking pace, on all wheels.</summary>
        private static void Brake(LandVehicle lv, Box b)
        {
            float force = lv.brakeForce != null && lv.Rb != null ? Mathf.Abs(b.Pedal) * lv.brakeForce.Evaluate(0f) * lv.BrakeForceMultiplier * lv.Rb.mass : 0f;
            foreach (var wc in b.Wheels)
            {
                if (wc == null) continue;
                wc.motorTorque = 0f;
                wc.brakeTorque = Mathf.Max(wc.brakeTorque, force);
            }
            b.Braked = true;
        }

        /// <summary>
        /// The gear's share, taken off the throttle while the torque is set and given back after. Vanilla's torque and what
        /// other mods add to it (the nitro of Marco's Bodyshop sets the torque anew and pushes the body) go by the throttle,
        /// so neutral, the rev limit and the shift cut hold for them too. The gauges and the sound keep the real pedal.
        /// </summary>
        private static void Ease(LandVehicle lv, Box b)
        {
            float pedal = lv.currentThrottle, kmh = lv.Speed_Kmh;
            if (pedal == 0f || Brakes(kmh, pedal)) return;
            // Only a shift by hand costs pull. The automatic keeps it, so it drives like the car without gears; a cut while the
            // throttle holds a slide would end it.
            float pull = b.Manual && Time.time < b.CutUntil ? 0f : b.Gear < 0 ? 1f : b.Gears.Pull(b.Gear, Mathf.Max(0f, kmh), b.Top);
            if (pull >= 1f) return;
            b.Pedal = pedal;
            b.Eased = true;
            lv.currentThrottle = pedal * pull;
        }

        [HarmonyPatch(typeof(LandVehicle), "ApplyThrottle")]
        private static class PullPatch
        {
            private static bool _failed;

            private static void Prefix(LandVehicle __instance)
            {
                if (_failed || !__instance.LocalPlayerIsDriver) return;
                var b = Of(__instance);
                if (b == null) return;
                // Vanilla sets the brakes from scratch; what held the car last step must not stay on.
                if (b.Braked)
                {
                    bool hold = b.Hold;
                    Release(b);
                    b.Hold = hold;
                }
                if (!b.Mine || b.Hold) return;
                try { Ease(__instance, b); }
                catch (Exception e) { Fail(e); }
            }

            [HarmonyPriority(Priority.Last)]
            private static void Postfix(LandVehicle __instance)
            {
                var b = _failed ? null : Of(__instance);
                if (b == null) return;
                if (b.Eased) { b.Eased = false; __instance.currentThrottle = b.Pedal; }
                if (!b.Mine || !b.Hold || !__instance.LocalPlayerIsDriver) return;
                try { Brake(__instance, b); }
                catch (Exception e) { Fail(e); }
            }

            private static void Fail(Exception e)
            {
                _failed = true;
                Core.Log.Error("[Gears] applying a gear's pull failed - gears no longer change the driving in this session: " + e);
            }
        }

        // ---- revs and sound ----------------------------------------------------------------------------------------

        /// <summary>The engine speed of a vehicle a player drives with gears, on every peer.</summary>
        internal static bool Revs(LandVehicle lv, out float rpm)
        {
            var b = Of(lv);
            rpm = 0f;
            if (b == null || !b.HadDriver) return false;
            var t = Pedals.Throttle(lv);
            rpm = b.Gears.EngineRpm(b.Gear, lv.Speed_Kmh, b.Top, t.Valid ? t.Value : 0f);
            return true;
        }

        /// <summary>Vanilla pitches the engine loop by speed alone; with gears it follows the revs, so a shift can be heard.</summary>
        [HarmonyPatch(typeof(GameVehicleSound), "UpdateEngineLoop")]
        private static class LoopPatch
        {
            private static void Prefix(GameVehicleSound __instance, ref float __1)
            {
                var lv = __instance.Vehicle;
                if (Revs(lv, out float rpm) && Of(lv) is Box b) __1 = Mathf.InverseLerp(b.P.IdleRpm, b.P.RedlineRpm, rpm);
            }
        }

        // ---- lever -------------------------------------------------------------------------------------------------

        private static void BindLever(Box b, ChassisProfile profile, string code)
        {
            if (!BaseInterior.Ready(b.V, profile)) return;
            b.Tries++;
            var lp = b.P.Lever;
            bool kit = string.IsNullOrEmpty(lp.Path);
            Transform frame = Frames.Resolve(b.V.transform, profile?.Frame) ?? b.V.transform;
            Transform t = kit ? Frames.Deep(frame, BaseInterior.GearLever) ?? FindStick(frame) : Frames.Resolve(frame, lp.Path);
            if (t == null || t == b.V.transform)
            {
                if (b.Tries == LeverTries && _warned.Add(code + "|" + lp.Path))
                    Core.Log.Warning("[Gears] '" + code + "' has no " + (kit ? "part named like a gear stick" : "lever '" + lp.Path + "'") + " below its frame - the hands stay on the wheel.");
                return;
            }
            var l = b.Lever = new Lever
            {
                T = t, Knob = lp.Knob, Rest = t.localRotation, RestAt = t.localPosition, Foot = t.localPosition, Seconds = Mathf.Max(0.05f, b.P.ShiftSeconds),
                FromParent = Quaternion.Inverse(frame.rotation) * t.parent.rotation,
            };
            bool measured = Measure(frame, t, out Vector3 foot, out Vector3 knob, out bool footIsOrigin);
            if (measured && !footIsOrigin) l.Foot = t.parent.InverseTransformPoint(frame.TransformPoint(foot));
            if (measured && l.Knob == Vector3.zero) l.Knob = t.InverseTransformPoint(frame.TransformPoint(knob));
            if (_warned.Add(code + "|found " + t.name))
                Core.Log.Msg("[Gears] '" + code + "' shifts with '" + t.name + "', knob at " + ProfileJson.F(frame.InverseTransformPoint(t.TransformPoint(l.Knob))) + " in the frame"
                    + (!measured ? ", no mesh of its own to measure" : footIsOrigin ? "" : ", leaning about its foot " + ProfileJson.F(foot)) + ".");
            Aim(b);
            l.Forward = l.ToForward; l.Side = l.ToSide; l.Settled = true;
            Pose(l);
        }

        /// <summary>The first part below the frame that is named like a gear stick and has a mesh the size of one.</summary>
        private static Transform FindStick(Transform frame)
        {
            foreach (var t in frame.GetComponentsInChildren<Transform>(true))
                if (t != null && t != frame && Gearset.IsStickName(t.name) && Measure(frame, t, out Vector3 foot, out Vector3 knob, out _) && knob.y - foot.y > 0.04f && knob.y - foot.y < 0.8f) return t;
            return null;
        }

        /// <summary>
        /// Foot and knob of a lever in the frame's space, from its meshes: the middle of the lowest 2 cm and of the highest
        /// 4 cm. A mesh that cannot be read counts with its box. False without a mesh that can move by itself.
        /// </summary>
        private static bool Measure(Transform frame, Transform t, out Vector3 foot, out Vector3 knob, out bool footIsOrigin)
        {
            foot = knob = Vector3.zero;
            footIsOrigin = true;
            var points = new List<Vector3>();
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                if (mesh == null || mesh.name.StartsWith("Combined Mesh")) continue;
                Matrix4x4 to = frame.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                if (mesh.isReadable && mesh.vertexCount < 20000) foreach (var v in mesh.vertices) points.Add(to.MultiplyPoint3x4(v));
                else
                {
                    var box = mesh.bounds;
                    for (int i = 0; i < 8; i++)
                        points.Add(to.MultiplyPoint3x4(box.center + Vector3.Scale(box.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
                }
            }
            if (points.Count == 0) return false;
            var all = Around(points, float.MinValue, float.MaxValue);
            foot = Around(points, float.MinValue, all.min.y + 0.02f).center;
            foot.y = all.min.y;
            knob = Around(points, all.max.y - 0.04f, float.MaxValue).center;
            // An origin in the lower half of the lever is a pivot its maker put there.
            Vector3 origin = frame.InverseTransformPoint(t.position);
            var near = all;
            near.Expand(0.06f);
            footIsOrigin = near.Contains(origin) && origin.y <= all.center.y;
            return true;
        }

        private static Bounds Around(List<Vector3> points, float low, float high)
        {
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            foreach (var p in points) if (p.y >= low && p.y <= high) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            return new Bounds((min + max) * 0.5f, max - min);
        }

        /// <summary>Sends the lever on its way to the slot of the gear that is in.</summary>
        private static void Aim(Box b)
        {
            var l = b.Lever;
            if (l == null) return;
            var lp = b.P.Lever;
            Gearset.Slot(b.Gear, b.Gears.Count, b.Manual, out float forward, out float side);
            l.ToForward = forward * lp.Throw;
            l.ToSide = side * lp.Gate;
            if (b.Manual && lp.Slots != null)
                foreach (var s in lp.Slots) if (s != null && s.Gear == b.Gear) { l.ToForward = s.Forward; l.ToSide = s.Side; }
            if (l.Forward == l.ToForward && l.Side == l.ToSide) return;
            float way = l.Side == l.ToSide ? Mathf.Abs(l.ToForward - l.Forward) : Mathf.Abs(l.Forward) + Mathf.Abs(l.ToSide - l.Side) + Mathf.Abs(l.ToForward);
            l.Speed = way / (l.Seconds * Phase);
            l.Settled = false;
            l.Waited = 0f;
        }

        private static void Move(Box b, float dt)
        {
            var l = b.Lever;
            if (l == null) return;
            // The interior was built again.
            if (l.T == null) { b.Lever = null; b.Tries = 0; return; }
            if (l.Settled) return;
            var driver = b.V.DriverPlayer;
            var rig = driver != null ? Occupants.Of(driver) : null;
            // The lever waits for the hand, but never for one that does not come (it holds an item or a switch).
            if (rig != null && rig.HandsPlaced && !rig.OnKnob && l.Waited < l.Seconds + 0.3f) { l.Waited += dt; return; }
            l.Settled = Gearset.MoveLever(ref l.Forward, ref l.Side, l.ToForward, l.ToSide, l.Speed * dt);
            Pose(l);
            if (!l.Settled) return;
            l.KeepUntil = Time.time + 0.1f;
            if (driver != null) Sounds.InCabin(b.V, l.T.position, Sounds.Click, 0.6f);
        }

        private static void Pose(Lever l)
        {
            Quaternion lean = Quaternion.Inverse(l.FromParent) * Quaternion.Euler(l.Forward, 0f, -l.Side) * l.FromParent;
            l.T.localRotation = lean * l.Rest;
            l.T.localPosition = l.Foot + lean * (l.RestAt - l.Foot);
        }

        /// <summary>The lever this player's hand should be on now, or null.</summary>
        internal static Lever Wanted(LandVehicle lv, Player player)
        {
            var b = Of(lv);
            var l = b?.Lever;
            if (l == null || l.T == null || (l.Settled && Time.time >= l.KeepUntil)) return null;
            return lv.DriverPlayer == player ? l : null;
        }

        // ---- text --------------------------------------------------------------------------------------------------

        private static readonly string[] _names = { "R", "N", "1", "2", "3", "4", "5", "6", "7", "8" };

        internal static string Letter(int gear) => gear + 1 >= 0 && gear + 1 < _names.Length ? _names[gear + 1] : S(gear);

        internal static string Text(Box b) => b == null ? string.Empty : b.Manual || b.Gear < 1 ? Letter(b.Gear) : "D" + Letter(b.Gear);

        internal static string Describe(LandVehicle lv)
        {
            var b = Of(lv);
            if (b == null) return (lv != null ? Registry.Name(lv) : "no vehicle") + ": no gearbox";
            Revs(lv, out float rpm);
            return Registry.Name(lv) + ": gear " + Text(b) + " of " + b.Gears.Count + ", " + (b.Manual ? "manual" : "automatic") + ", rpm " + rpm.ToString("0") + " of " + b.P.RedlineRpm.ToString("0")
                + ", " + lv.Speed_Kmh.ToString("0.0") + " of " + b.Top.ToString("0") + " km/h, pull " + b.Gears.Pull(b.Gear, Mathf.Max(0f, lv.Speed_Kmh), b.Top).ToString("0.00")
                + ", lever " + (b.Lever == null ? "none" : b.Lever.T.name + " at " + b.Lever.Forward.ToString("0") + "/" + b.Lever.Side.ToString("0"));
        }
    }
}
