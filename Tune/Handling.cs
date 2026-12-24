using System;
using System.Collections.Generic;
using Chassis.Api;
using Chassis.Compat;
using Chassis.Vehicles;
using HarmonyLib;

namespace Chassis.Tune
{
    /// <summary>
    /// Driving values from the installed parts. The stock values of a car are read once, the first time a part changes
    /// them; every apply sets stock times the parts' factors, so the result never drifts. Vanilla reads all of these
    /// live and never writes them, except the tyre friction, which <see cref="Wheel.ApplyFriction"/> rewrites every
    /// physics step on the driver's peer: <see cref="GripPatch"/> scales it right after.
    /// </summary>
    internal static class Handling
    {
        internal sealed class Stock
        {
            internal Keyframe[] Torque;
            internal WrapMode Pre, Post;
            internal float Brake, HandBrake, Downforce, Steer, Mass, Pitch = 1f;
            internal readonly List<WheelCollider> Wheels = new List<WheelCollider>();
            internal readonly List<JointSpring> Springs = new List<JointSpring>();
            internal readonly List<Vector3> Centers = new List<Vector3>();
            internal readonly List<WheelSpot> Spots = new List<WheelSpot>();
            internal readonly List<KeyValuePair<Transform, Vector3>> Exits = new List<KeyValuePair<Transform, Vector3>>();
            internal GameVehicleSound Sound;
            /// <summary>What the parts ask for now: the body's height over the wheels, and over the ground.</summary>
            internal float Ride, Lift;
            internal Vector3 Balance;
        }

        /// <summary>One wheel as the car came with it, and what is changed on it.</summary>
        internal sealed class WheelSpot
        {
            internal Wheel W;
            /// <summary>Its index in the vehicle's wheel list (see <see cref="Compat.GameMembers.AllWheels"/>).</summary>
            internal int Index;
            /// <summary>+1 on the car's right side, -1 on its left.</summary>
            internal float Side;
            internal float Radius;
            internal Vector3 ModelScale, ModelPos, SmokePos;
            /// <summary>Metres pushed out by <see cref="SetDrop"/>.</summary>
            internal float Drop;
        }

        // Grip factor per car, by the LandVehicle's instance id; read in every physics step of the driver.
        private static readonly Dictionary<int, float> _grip = new Dictionary<int, float>();

        internal static float GripOf(LandVehicle v)
        {
            if (_grip.Count == 0 || v == null) return 1f;
            return _grip.TryGetValue(v.GetInstanceID(), out float g) ? g : 1f;
        }

        internal static void Apply(Tune.Apply.Car c, TuningStats s)
        {
            string key = s.ToString();
            if (key == c.HandlingKey) return;
            bool stock = key == "stock";
            if (c.Stock == null)
            {
                if (stock) { c.HandlingKey = key; c.Stats = s; return; }
                c.Stock = Read(c.V);
            }
            var lv = c.V;
            var st = c.Stock;

            var curve = new AnimationCurve();
            foreach (var k0 in st.Torque)
            {
                var k = k0;
                k.time *= s.Gearing;
                // The same torque pushes less at the rim of a bigger wheel.
                float pull = s.Torque * s.WheelScale;
                k.value *= pull;
                float slope = pull / Mathf.Max(0.01f, s.Gearing);
                k.inTangent *= slope;
                k.outTangent *= slope;
                curve.AddKey(k);
            }
            curve.preWrapMode = st.Pre;
            curve.postWrapMode = st.Post;
            lv.motorTorque = curve;
            lv.BrakeForceMultiplier = st.Brake * s.Brake * s.WheelScale;
            lv.handBrakeForce = st.HandBrake * s.Brake * s.WheelScale;
            lv.downforce = st.Downforce * s.Downforce;
            lv.maxSteeringAngle = st.Steer * s.Steer;
            if (lv.Rb != null) lv.Rb.mass = st.Mass * s.Mass;
            float ride = 0f, lift = 0f;
            for (int i = 0; i < st.Wheels.Count; i++)
            {
                var wc = st.Wheels[i];
                if (wc == null) continue;
                var spring = st.Springs[i];
                spring.spring *= s.Spring;
                spring.damper *= s.Damper;
                wc.suspensionSpring = spring;
                float scale = DropScale(st, i);
                ride = Mathf.Max(s.RideHeight, Lowest) * scale;
                wc.radius = st.Spots[i].Radius * s.WheelScale;
                lift = ride + st.Spots[i].Radius * wc.transform.lossyScale.y * (s.WheelScale - 1f);
            }
            float before = st.Lift;
            st.Ride = ride;
            st.Lift = lift;
            Balance(lv, st);
            for (int i = 0; i < st.Wheels.Count; i++) Place(lv, st, i, s);
            Exits(lv, st);
            if (Mathf.Abs(lift - before) > 0.001f) Stand(lv, st);
            if (st.Sound != null) st.Sound.EnginePitchMultiplier = st.Pitch * s.EnginePitch;
            if (Mathf.Abs(s.Grip - 1f) > 0.0001f) _grip[lv.GetInstanceID()] = s.Grip;
            else _grip.Remove(lv.GetInstanceID());

            c.HandlingKey = key;
            c.Stats = s;
            Core.Log.Msg("[Tuning] " + Registry.Name(lv) + " drives " + key + ": torque " + Tune.Apply.F(Peak(curve)) + " peak, brake x" + Tune.Apply.F(lv.BrakeForceMultiplier) + ", steer " + Tune.Apply.F(lv.maxSteeringAngle) + " deg, mass " + Tune.Apply.F(lv.Rb != null ? lv.Rb.mass : 0f) + " kg, ride " + Tune.Apply.F(ride) + " m, stands " + Tune.Apply.F(lift) + " m higher, balance " + Tune.Apply.F(lv.Rb != null ? lv.Rb.centerOfMass.y : 0f) + " m (stock " + Tune.Apply.F(st.Balance.y) + ").");
        }

        /// <summary>
        /// Wheels and axles this tall are heavy and stay low, so the centre of mass takes only a part of the lift above
        /// <see cref="TallFrom"/> metres. With the whole lift a car on monster truck wheels lands on its roof in a tight
        /// turn at 30 km/h.
        /// </summary>
        private const float TallFrom = 0.4f;
#if DEBUG
        /// <summary>The console tries other values: <c>chassis tune balance</c>.</summary>
        internal static float LowWeight = 0.5f;
#else
        private const float LowWeight = 0.5f;
#endif

        internal static void Balance(LandVehicle lv, Stock st)
        {
            if (lv.Rb != null) lv.Rb.centerOfMass = st.Balance + Vector3.down * (Mathf.Max(0f, st.Lift - TallFrom) * LowWeight);
        }

#if DEBUG
        /// <summary>Tries springs and dampers on one car, as shares of its stock ones, until its parts change.</summary>
        internal static void Springs(Stock st, float springs, float dampers)
        {
            for (int i = 0; i < st.Wheels.Count; i++)
            {
                if (st.Wheels[i] == null) continue;
                var s = st.Springs[i];
                s.spring *= springs;
                s.damper *= dampers;
                st.Wheels[i].suspensionSpring = s;
            }
        }
#endif

        /// <summary>The lowest a body may sit over its wheels, in metres on a car: below it the tyres stand in the bonnet.</summary>
        private const float Lowest = -0.14f;

        /// <summary>
        /// Hangs one wheel where the parts want it. The wheel hangs from its collider's centre; a higher centre puts the
        /// body lower over the same wheel, so the centre moves against the ride height, along the car's up, whatever the
        /// wheel transform's scale. Track moves it sideways, away from the body.
        /// </summary>
        private static void Place(LandVehicle lv, Stock st, int i, TuningStats s)
        {
            var wc = st.Wheels[i];
            var spot = st.Spots[i];
            if (wc == null || spot.W == null) return;
            Vector3 up = lv.transform.up, move = up * -(st.Ride + spot.Drop) + lv.transform.right * (spot.Side * s.Track);
            wc.center = st.Centers[i] + wc.transform.InverseTransformVector(move);
            var model = spot.W.wheelModel;
            if (model != null)
            {
                // The axle of a wheel model is its X.
                model.localScale = Vector3.Scale(spot.ModelScale, new Vector3(s.WheelWidth, s.WheelScale, s.WheelScale));
                if (!wc.enabled) Rest(st, i);
            }
            var smoke = spot.W.DriftParticles;
            if (smoke != null && smoke.transform.parent != null)
                smoke.transform.localPosition = spot.SmokePos + smoke.transform.parent.InverseTransformVector(up * -st.Lift + lv.transform.right * (spot.Side * s.Track));
        }

        /// <summary>
        /// The wheel model of a car nobody simulates here (parked, or driven on another machine). Vanilla puts it at the
        /// stock suspension's rest; the parts' share comes on top.
        /// </summary>
        private static void Rest(Stock st, int i)
        {
            var wc = st.Wheels[i];
            var model = st.Spots[i].W.wheelModel;
            if (model == null || model.parent == null) return;
            var rest = new Vector3(st.Spots[i].ModelPos.x, wc.suspensionDistance * (wc.suspensionSpring.targetPosition - 1f), st.Spots[i].ModelPos.z);
            model.localPosition = rest + model.parent.InverseTransformVector(wc.transform.TransformVector(wc.center - st.Centers[i]));
        }

        /// <summary>Vanilla switched a wheel between simulated and resting.</summary>
        internal static void AfterPhysics(Wheel w)
        {
            if (w == null || w.wheelCollider == null || w.wheelCollider.enabled) return;
            var st = Tune.Apply.Find(w.vehicle)?.Stock;
            if (st == null) return;
            for (int i = 0; i < st.Spots.Count; i++) if (Interop.Same(st.Spots[i].W, w)) { Rest(st, i); return; }
        }

        /// <summary>The points where people get out stay as high over the ground as on the stock car.</summary>
        private static void Exits(LandVehicle lv, Stock st)
        {
            foreach (var kv in st.Exits)
                if (kv.Key != null && kv.Key.parent != null)
                    kv.Key.localPosition = kv.Value + kv.Key.parent.InverseTransformVector(lv.transform.up * -st.Lift);
        }

        /// <summary>
        /// After the height changed: a car whose tyres would stand in the ground goes up onto it, and a resting car, which
        /// no suspension moves, also comes down onto it. A car somebody else drives follows that machine.
        /// </summary>
        private static void Stand(LandVehicle lv, Stock st)
        {
            if (lv.IsOccupied && !lv.LocalPlayerIsDriver) return;
            Vector3 up = lv.transform.up;
            float need = float.MinValue;
            for (int i = 0; i < st.Wheels.Count; i++)
            {
                var wc = st.Wheels[i];
                if (wc == null) continue;
                float size = wc.transform.lossyScale.y;
                Vector3 hub = wc.transform.TransformPoint(wc.center) - up * (wc.suspensionDistance * size * (1f - wc.suspensionSpring.targetPosition));
                float bottom = hub.y - wc.radius * size;
                if (!Ground(lv, hub, out float ground)) continue;
                need = Mathf.Max(need, ground - bottom);
            }
            if (need == float.MinValue) { Core.Log.Msg("[Tuning] " + Registry.Name(lv) + ": no ground under the wheels - it keeps its place."); return; }
            bool resting = lv.Rb == null || lv.Rb.isKinematic;
            if (Mathf.Abs(need) < 0.005f || Mathf.Abs(need) > 2f || (!resting && need < 0f)) return;
            Move(lv, need);
            Core.Log.Msg("[Tuning] " + Registry.Name(lv) + " moved " + Tune.Apply.F(need) + " m onto its wheels" + (resting ? " (resting)." : "."));
        }

        private static void Move(LandVehicle lv, float up)
        {
            Vector3 p = lv.transform.position + Vector3.up * up;
            lv.transform.position = p;
            if (lv.Rb != null) lv.Rb.position = p;
        }

        private static int _groundMask;

        private static bool Ground(LandVehicle lv, Vector3 hub, out float y)
        {
            if (_groundMask == 0) _groundMask = LayerMask.GetMask("Default", "Terrain");
            y = float.MinValue;
            foreach (var hit in Physics.RaycastAll(hub + Vector3.up * 0.9f, Vector3.down, 3.4f, _groundMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == null || hit.collider.transform.IsChildOf(lv.transform)) continue;
                if (hit.point.y > y) y = hit.point.y;
            }
            return y > float.MinValue;
        }

        /// <summary>
        /// The game puts a car onto a parking spot by its stock size: the height of the parts comes on top, here and for
        /// everyone when the game sent the spot to everyone.
        /// </summary>
        internal static void AfterAlign(LandVehicle lv, bool network)
        {
            float lift = LiftOf(lv);
            if (Mathf.Abs(lift) < 0.001f) return;
            Move(lv, lift);
            if (network) lv.SetTransform_Server(lv.transform.position, lv.transform.rotation);
        }

        internal static float LiftOf(LandVehicle lv) => Tune.Apply.Find(lv)?.Stock?.Lift ?? 0f;

        /// <summary>The body's height over its wheels compared with stock, in metres.</summary>
        internal static float RideOf(LandVehicle lv) => Tune.Apply.Find(lv)?.Stock?.Ride ?? 0f;

        internal static void SetDrop(LandVehicle lv, int wheel, float metres)
        {
            if (lv == null) { Core.Log.Warning("[Tuning] SetWheelDrop: no vehicle."); return; }
            var c = Tune.Apply.For(lv);
            if (c.Stock == null)
            {
                if (metres == 0f) return;
                c.Stock = Read(lv);
            }
            for (int i = 0; i < c.Stock.Spots.Count; i++)
            {
                var spot = c.Stock.Spots[i];
                if (spot.Index != wheel) continue;
                if (Mathf.Approximately(spot.Drop, metres)) return;
                spot.Drop = metres;
                Place(lv, c.Stock, i, c.Stats ?? Plain);
                return;
            }
            Core.Log.Warning("[Tuning] SetWheelDrop: " + Registry.Name(lv) + " has no wheel " + wheel + ".");
        }

        private static readonly TuningStats Plain = new TuningStats();

        private static Stock Read(LandVehicle lv)
        {
            var st = new Stock();
            var src = lv.motorTorque;
            var keys = src.keys;
            st.Torque = new Keyframe[keys.Length];
            for (int i = 0; i < keys.Length; i++) st.Torque[i] = keys[i];
            st.Pre = src.preWrapMode;
            st.Post = src.postWrapMode;
            st.Brake = lv.BrakeForceMultiplier;
            st.HandBrake = lv.handBrakeForce;
            st.Downforce = lv.downforce;
            st.Steer = lv.maxSteeringAngle;
            st.Mass = lv.Rb != null ? lv.Rb.mass : 0f;
            if (lv.Rb != null) st.Balance = lv.Rb.centerOfMass;
            var wheels = lv.AllWheels();
            for (int i = 0; i < wheels.Count; i++)
            {
                var w = wheels[i];
                var wc = w != null ? w.wheelCollider : null;
                if (wc == null) continue;
                st.Spots.Add(new WheelSpot
                {
                    W = w, Index = i, Radius = wc.radius, Side = lv.transform.InverseTransformPoint(w.transform.position).x < 0f ? -1f : 1f,
                    ModelScale = w.wheelModel != null ? w.wheelModel.localScale : Vector3.one,
                    ModelPos = w.wheelModel != null ? w.wheelModel.localPosition : Vector3.zero,
                    SmokePos = w.DriftParticles != null ? w.DriftParticles.transform.localPosition : Vector3.zero,
                });
                st.Wheels.Add(wc);
                st.Springs.Add(wc.suspensionSpring);
                st.Centers.Add(wc.center);
            }
            if (lv.exitPoints != null) foreach (var e in lv.exitPoints) if (e != null) st.Exits.Add(new KeyValuePair<Transform, Vector3>(e, e.localPosition));
            st.Sound = lv.GetComponentInChildren<GameVehicleSound>(true);
            if (st.Sound != null) st.Pitch = st.Sound.EnginePitchMultiplier;
            Core.Log.Msg("[Tuning] stock driving of " + Registry.Name(lv) + ": torque " + Tune.Apply.F(Peak(src)) + " peak over " + st.Torque.Length + " key(s), brake x" + Tune.Apply.F(st.Brake) + ", handbrake " + Tune.Apply.F(st.HandBrake) + ", downforce " + Tune.Apply.F(st.Downforce) + ", steer " + Tune.Apply.F(st.Steer) + ", mass " + Tune.Apply.F(st.Mass) + ", " + st.Wheels.Count + " wheel(s)" + (st.Sound == null ? ", no engine sound" : "") + ".");
            return st;
        }

        /// <summary>Tyre radius of a stock car; the ride height of a part is meant for a wheel this size.</summary>
        private const float CarTyreRadius = 0.35f;

        /// <summary>
        /// A bigger wheel drops further, so a lowered RV or truck shows it as clearly as a car: the ride height grows with
        /// the tyre's radius in metres over a car's, never below the part's own value.
        /// </summary>
        private static float DropScale(Stock st, int i)
        {
            float radius = st.Spots[i].Radius * st.Wheels[i].transform.lossyScale.y;
            return Mathf.Max(1f, radius / CarTyreRadius);
        }

        internal static float Peak(AnimationCurve c)
        {
            float max = 0f;
            var keys = c.keys;
            for (int i = 0; i < keys.Length; i++) max = Mathf.Max(max, keys[i].value);
            return max;
        }

        /// <summary>Stock and current values for the console.</summary>
        internal static string Describe(LandVehicle lv)
        {
            var c = Tune.Apply.Find(lv);
            var st = c?.Stock;
            string now = "torque " + Tune.Apply.F(Peak(lv.motorTorque)) + " peak (last key at " + Tune.Apply.F(LastTime(lv.motorTorque)) + "), brake x" + Tune.Apply.F(lv.BrakeForceMultiplier) + ", handbrake " + Tune.Apply.F(lv.handBrakeForce)
                + ", downforce " + Tune.Apply.F(lv.downforce) + ", steer " + Tune.Apply.F(lv.maxSteeringAngle) + ", mass " + Tune.Apply.F(lv.Rb != null ? lv.Rb.mass : 0f) + ", grip x" + Tune.Apply.F(GripOf(lv));
            var wheels = lv.AllWheels();
            var w = wheels.Count > 0 && wheels[0] != null ? wheels[0].wheelCollider : null;
            if (w != null) now += ", spring " + Tune.Apply.F(w.suspensionSpring.spring) + ", damper " + Tune.Apply.F(w.suspensionSpring.damper) + ", wheel centre y " + Tune.Apply.F(w.center.y);
            var snd = lv.GetComponentInChildren<GameVehicleSound>(true);
            if (snd != null) now += ", pitch x" + Tune.Apply.F(snd.EnginePitchMultiplier);
            if (st == null) return "now:   " + now + "\nstock: same (no part changed the driving)";
            string stock = "torque " + Tune.Apply.F(MaxOf(st.Torque)) + " peak, brake x" + Tune.Apply.F(st.Brake) + ", handbrake " + Tune.Apply.F(st.HandBrake) + ", downforce " + Tune.Apply.F(st.Downforce)
                + ", steer " + Tune.Apply.F(st.Steer) + ", mass " + Tune.Apply.F(st.Mass) + (st.Springs.Count > 0 ? ", spring " + Tune.Apply.F(st.Springs[0].spring) + ", damper " + Tune.Apply.F(st.Springs[0].damper) + ", wheel centre y " + Tune.Apply.F(st.Centers[0].y) : "") + ", pitch x" + Tune.Apply.F(st.Pitch);
            string cap = c.Stats != null && c.HandlingKey != "stock" ? ", reverse cap " + Tune.Apply.F(ReversePatch.CapOf(lv, c.Stats)) + " km/h" : "";
            return "now:   " + now + "\nstock: " + stock + "\nparts: " + (c.Stats != null ? c.Stats.ToString() : "stock") + cap;
        }

        private static float MaxOf(Keyframe[] k) { float m = 0f; foreach (var x in k) m = Mathf.Max(m, x.value); return m; }

        private static float LastTime(AnimationCurve c) { var k = c.keys; return k.Length > 0 ? k[k.Length - 1].time : 0f; }

        internal static void Forget(int instanceId) => _grip.Remove(instanceId);

        internal static void Reset() => _grip.Clear();
    }

    /// <summary>
    /// Reverse keeps vanilla's share of the forward speed on a tuned car. Vanilla reads the torque curve at
    /// <c>speed / reverseMultiplier</c> in reverse, so reverse reaches the curve's flat end at a fraction of the forward
    /// speed, and parts multiply that flat end: a tuned car reversed nearly as fast as it drove forward. On a tuned car
    /// the drive wheels get no torque once reverse passes <c>reverseMultiplier</c> x the car's top speed x the parts'
    /// gearing and torque. A car without driving parts stays vanilla.
    /// </summary>
    [HarmonyPatch(typeof(LandVehicle), "ApplyThrottle")]
    internal static class ReversePatch
    {
        private static bool _failed;
        private static int _loggedFor;

        internal static float CapOf(LandVehicle lv, TuningStats s) =>
            lv.reverseMultiplier * lv.TopSpeed * Mathf.Max(1f, s.Gearing) * Mathf.Max(1f, s.Torque);

        private static void Postfix(LandVehicle __instance)
        {
            if (_failed || !__instance.LocalPlayerIsDriver) return;
            try
            {
                if (__instance.currentThrottle >= 0f || __instance.Speed_Kmh > -0.1f) return;
                var c = Tune.Apply.Find(__instance);
                var s = c?.Stats;
                if (s == null || c.HandlingKey == "stock") return;
                float cap = CapOf(__instance, s);
                if (-__instance.Speed_Kmh < cap) return;
                foreach (var wc in __instance.DriveWheelColliders()) wc.motorTorque = 0f;
                int id = __instance.GetInstanceID();
                if (_loggedFor != id)
                {
                    _loggedFor = id;
                    Core.Log.Msg("[Tuning] " + Registry.Name(__instance) + " reverses at its cap of " + Tune.Apply.F(cap) + " km/h (" + Tune.Apply.F(__instance.reverseMultiplier) + " x top " + Tune.Apply.F(__instance.TopSpeed) + " km/h x gearing " + Tune.Apply.F(s.Gearing) + " x torque " + Tune.Apply.F(s.Torque) + ").");
                }
            }
            catch (Exception e)
            {
                _failed = true;
                Core.Log.Error("[Tuning] capping the reverse speed failed - tuned cars reverse without a cap for this session: " + e);
            }
        }
    }

    /// <summary>A wheel that stops being simulated goes back to its stock rest; the parts' height comes on top.</summary>
    [HarmonyPatch(typeof(Wheel), nameof(Wheel.SetPhysicsEnabled))]
    internal static class WheelRestPatch
    {
        private static void Postfix(Wheel __instance)
        {
            try { Handling.AfterPhysics(__instance); }
            catch (Exception e) { Core.Log.Error("[Tuning] placing a resting wheel failed - it shows at its stock height: " + e.Message); }
        }
    }

    /// <summary>Parking and the garage put a car down by its stock size.</summary>
    [HarmonyPatch(typeof(LandVehicle), nameof(LandVehicle.AlignTo))]
    internal static class AlignPatch
    {
        private static void Postfix(LandVehicle __instance, bool network)
        {
            try { Handling.AfterAlign(__instance, network); }
            catch (Exception e) { Core.Log.Error("[Tuning] lifting a parked car onto its wheels failed: " + e.Message); }
        }
    }

    /// <summary>Scales the tyre friction vanilla has just written from the weather settings.</summary>
    [HarmonyPatch(typeof(Wheel), "ApplyFriction")]
    internal static class GripPatch
    {
        private static bool _failed;

        private static void Postfix(Wheel __instance)
        {
            if (_failed) return;
            try
            {
                float g = Handling.GripOf(__instance.vehicle);
                if (g == 1f) return;
                var wc = __instance.wheelCollider;
                var f = wc.forwardFriction;
                f.stiffness *= g;
                wc.forwardFriction = f;
                var sw = wc.sidewaysFriction;
                sw.stiffness *= g;
                wc.sidewaysFriction = sw;
            }
            catch (Exception e)
            {
                _failed = true;
                Core.Log.Error("[Tuning] scaling the tyre grip failed - grip parts stay without effect for this session: " + e);
            }
        }
    }
}
