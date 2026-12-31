using System;
using System.Collections.Generic;
using System.Globalization;
using Chassis.Api;
using Chassis.Compat;
using Chassis.Vehicles;

namespace Chassis.Interior
{
    /// <summary>
    /// The base interior for the vanilla cars, which have none: seats, a dashboard and a steering wheel from simple
    /// shapes, the inside of the body shell drawn as a dark lining, and tinted see-through windows in place of the
    /// opaque ones. Built on every peer for each vehicle whose profile has an <see cref="InteriorProfile"/>.
    ///
    /// A vanilla car gets a fitted profile the first time one of its kind is seen: the window band of the body mesh
    /// gives the belt line, the roof and the windscreen; the vanilla seat transforms give where each seat stands.
    /// A JSON file for the code replaces the fitted values, as for any profile.
    /// </summary>
    internal static class BaseInterior
    {
        internal const string RootName = "Chassis_Interior";
        internal const string WheelName = "Chassis_Wheel";
        private const string LiningName = "Chassis_Lining";

        /// <summary>The vanilla cars, by vehicle code.</summary>
        internal static readonly HashSet<string> VanillaCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "hotbox", "cheetah", "dinkler", "hounddog", "shitbox", "shitbox_police", "bruiser", "bruiser_police", "veeper",
        };

        /// <summary>Vanilla bodies whose cabin is closed by a lid at the belt line.</summary>
        private static readonly HashSet<string> LiddedCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "cheetah", "shitbox", "shitbox_police" };

        /// <summary>
        /// Lowest cushion top of a fitted seat above the lowest point of the body. Below zero on purpose: the hips rest
        /// about 0.11 m above the cushion, so their underside still stays in the car, and the head 1.07 m above it stays
        /// under the roof of the low cabins. The debug console tunes it live.
        /// </summary>
        internal static float CushionAboveUnderside = -0.08f;

        /// <summary>Lowest ankle above the lowest point of the body, so the feet stay in the car; the knees bend up instead.</summary>
        private const float FeetAboveUnderside = 0.10f;

        /// <summary>Hips above the cushion top for the fitted seats.</summary>
        private const float HipHeight = 0.08f;

        /// <summary>The fitted kit gives way where it would reach out of the body. The debug console switches it, to compare.</summary>
        internal static bool FitToShell = true;

        /// <summary>Debug: whether the cabin light and the rear-view mirror move back under the roof; off keeps their formula places.</summary>
        internal static bool FitCabinParts = true;

        /// <summary>Glazed bodies cast both faces, so their floor blocks the sun. The debug console switches it, to compare.</summary>
        internal static bool FloorCasts = true;

        /// <summary>Vanilla cars get the base interior. Set from the preference at start; the debug console switches it live.</summary>
        internal static bool Enabled;

        /// <summary>Reads <c>BaseInterior</c> from the Chassis preferences (on unless the player turned it off).</summary>
        internal static void LoadSetting()
        {
            try
            {
                var cat = MelonLoader.MelonPreferences.CreateCategory("Chassis");
                var entry = cat.CreateEntry("BaseInterior", true, L10n.T("Base interior"),
                    L10n.T("Seats, dashboard, steering wheel and tinted glass for the vanilla cars, and visible NPC drivers."));
                Enabled = entry.Value;
                Core.Log.Msg("[Interior] base interior " + (Enabled ? "on" : "off") + " (preference BaseInterior).");
            }
            catch (Exception e)
            {
                Enabled = true;
                Core.Log.Warning("[Interior] reading the BaseInterior preference failed - the base interior stays on: " + e.Message);
            }
        }

        private sealed class Built
        {
            internal LandVehicle V;
            internal GameObject Root;
            /// <summary>The kit is active, following the vehicle model.</summary>
            internal bool Shown = true;
            internal readonly List<Renderer> Glazed = new List<Renderer>();
            /// <summary>Per glazed renderer: it only belongs to LODs past the first and has opaque panes.</summary>
            internal readonly List<bool> Far = new List<bool>();
            /// <summary>Per glazed renderer: how it cast shadows before the glass went in.</summary>
            internal readonly List<UnityEngine.Rendering.ShadowCastingMode> Shadows = new List<UnityEngine.Rendering.ShadowCastingMode>();
            internal Color LiningColor;
            internal readonly List<Material[]> Original = new List<Material[]>();
            internal readonly List<GameObject> Linings = new List<GameObject>();
            internal GlassProfile Glass;
            internal readonly List<KeyValuePair<Renderer, bool[]>> LiningGlass = new List<KeyValuePair<Renderer, bool[]>>();
            internal readonly List<MeshFilter> Opened = new List<MeshFilter>();
            internal readonly List<Mesh> Closed = new List<Mesh>();
            /// <summary>The ignition key's fob material, this car's own copy, and the colour it shows.</summary>
            internal Material KeyTag;
            internal Color KeyTagColour;
            /// <summary>The kit has no ignition key; the tag is not looked for again.</summary>
            internal bool NoKey;
        }

        private static readonly Dictionary<int, Built> _built = new Dictionary<int, Built>();
        private static readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();
        private static readonly Dictionary<string, Mesh> _kitMeshes = new Dictionary<string, Mesh>();
        private static readonly HashSet<string> _fitFailed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<int> _gone = new List<int>();
        private static readonly Dictionary<string, Func<LandVehicle, GameObject>> _factories = new Dictionary<string, Func<LandVehicle, GameObject>>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<ChassisProfile> _fitted = new HashSet<ChassisProfile>();
        private static readonly HashSet<string> _fittedCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Bounds> _bands = new Dictionary<string, Bounds>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Per vehicle code and side mirror housing name: the outline of the vanilla mirror face, filled with flat triangles in housing x and y.</summary>
        private static readonly Dictionary<string, Vector2[]> _outlines = new Dictionary<string, Vector2[]>(StringComparer.OrdinalIgnoreCase);

        // ---- interiors from mods -----------------------------------------------------------------------------------

        internal static void SetFactory(string code, Func<LandVehicle, GameObject> build) => _factories[code] = build;

        internal static bool RemoveFactory(string code) => !string.IsNullOrEmpty(code) && _factories.Remove(code);

        /// <summary>A profile Chassis fitted to a vanilla car, whose gauges and switches name the base kit.</summary>
        internal static bool IsFitted(ChassisProfile p) => p != null && _fitted.Contains(p);

        /// <summary>Fits every vanilla code again from one of its cars and rebuilds their interiors. Returns the codes fitted.</summary>
        internal static int Refit()
        {
            int n = 0;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var lv in Registry.All)
            {
                if (lv == null) continue;
                string code = ChassisApi.CodeOf(lv);
                if (!VanillaCodes.Contains(code) || !seen.Add(code)) continue;
                var old = ChassisApi.Get(code);
                if (old != null && !_fittedCodes.Contains(code)) { Core.Log.Msg("[Interior] refit: '" + code + "' has a profile of its own - kept."); continue; }
                if (old != null) _fitted.Remove(old);
                _fitFailed.Remove(code);
                // Out first: a built interior has its own glass in the window slots, and the fit looks for the vanilla one.
                Rebuild(code);
                FitVanilla(lv);
                n++;
            }
            return n;
        }

        /// <summary>
        /// A vanilla car a mod gave gears gets a lever on the console plate of the dash kit (KitMesh.Dash), one without gears
        /// loses it. Touches nothing else in the fitted profile, nor a lever that is already there. True when that changed the parts.
        /// </summary>
        internal static bool SetLever(ChassisProfile fitted)
        {
            var parts = fitted.Interior?.Parts;
            if (parts == null) return false;
            var lever = (Vehicles.Transmission.SetFor(fitted.Code) ?? fitted.Transmission)?.Lever;
            var dash = parts.Find(p => p.Kind == "dash");
            bool wanted = lever != null && string.IsNullOrEmpty(lever.Path) && dash != null;
            if (wanted == parts.Exists(p => p.Name == GearLever)) return false;
            if (!wanted) parts.RemoveAll(p => p.Name == GearLever);
            else
                parts.Add(new KitPart { Kind = "lever", Name = GearLever, Position = dash.Position + new Vector3(0f, 0.205f - dash.Size.y, -dash.Size.z - 0.2f), Size = new Vector3(0.042f, 0.2f, 0.08f), Color = new Color(0.5f, 0.5f, 0.52f) });
            return true;
        }

        /// <summary>Takes the interior out of every vehicle of this code; the next tick builds it again.</summary>
        internal static void Rebuild(string code)
        {
            _gone.Clear();
            foreach (var kv in _built)
                if (kv.Value.V != null && string.Equals(ChassisApi.CodeOf(kv.Value.V), code, StringComparison.OrdinalIgnoreCase)) _gone.Add(kv.Key);
            foreach (int k in _gone)
            {
                Remove(_built[k]);
                _built.Remove(k);
            }
            _next = 0f;
            if (_gone.Count > 0) Core.Log.Msg("[Interior] rebuilding " + _gone.Count + " interior(s) of '" + code + "'.");
        }

        /// <summary>Takes the interior out of one car so the next tick builds it again; false when it has none built.</summary>
        internal static bool RebuildVehicle(LandVehicle lv)
        {
            if (lv == null || !_built.TryGetValue(lv.GetInstanceID(), out var b)) return false;
            Remove(b);
            _built.Remove(lv.GetInstanceID());
            _next = 0f;
            Core.Log.Msg("[Interior] rebuilding the interior of " + Registry.Name(lv) + ".");
            return true;
        }

        /// <summary>
        /// Puts the current tint into the window slots of a built interior in place, outside glass and the lining's inside
        /// glass. The other slots keep what they hold now, so a custom paint stays on; a rebuild would put the stock
        /// materials back for a moment. False when the car has no built interior with glass.
        /// </summary>
        internal static bool RetintVehicle(LandVehicle lv)
        {
            if (lv == null || !_built.TryGetValue(lv.GetInstanceID(), out var b) || b.Glass == null || b.Glazed.Count == 0) return false;
            Color tint = Chassis.Tune.Apply.TintOf(lv) ?? b.Glass.Tint;
            Material outside = Glass(tint), inside = Glass(tint, true), solid = FarGlass(tint, b.LiningColor);
            for (int i = 0; i < b.Glazed.Count; i++)
            {
                var r = b.Glazed[i];
                if (r == null) continue;
                var mats = r.sharedMaterials;
                var orig = b.Original[i];
                for (int k = 0; k < mats.Length && k < orig.Length; k++) if (IsWindow(orig[k], b.Glass)) mats[k] = b.Far[i] ? solid : outside;
                r.sharedMaterials = mats;
            }
            foreach (var kv in b.LiningGlass)
            {
                if (kv.Key == null) continue;
                var mats = kv.Key.sharedMaterials;
                for (int k = 0; k < mats.Length && k < kv.Value.Length; k++) if (kv.Value[k]) mats[k] = inside;
                kv.Key.sharedMaterials = mats;
            }
            return true;
        }

        /// <summary>
        /// The vehicle's cockpit is in place for gauges and switches to bind: it has no base interior, or the interior is
        /// built. Before that, their paths would not be found yet.
        /// </summary>
        internal static bool Ready(LandVehicle lv, ChassisProfile profile)
        {
            if (profile?.Interior == null || !Enabled) return true;
            return _built.TryGetValue(lv.GetInstanceID(), out var b) && b.Root != null;
        }

        // ---- per second, from the registry -------------------------------------------------------------------------

        private static float _next;

        internal static void Tick()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.5f;
            if (_built.Count > 0)
            {
                _gone.Clear();
                foreach (var kv in _built)
                {
                    if (kv.Value.V == null) _gone.Add(kv.Key);
                    else { FollowModel(kv.Value); FollowKeyTag(kv.Value); }
                }
                foreach (int k in _gone) _built.Remove(k);
            }
            if (!Enabled) return;
            foreach (var lv in Registry.All)
            {
                if (lv == null || _built.ContainsKey(lv.GetInstanceID())) continue;
                string code = ChassisApi.CodeOf(lv);
                if (VanillaCodes.Contains(code) && ChassisApi.Get(code) == null && !_fitFailed.Contains(code)) FitVanilla(lv);
                var profile = ChassisApi.For(lv);
                if (profile?.Interior == null) continue;
                Build(lv, profile);
            }
        }

        /// <summary>
        /// The kit hangs under the vehicle's frame, outside the vanilla <c>vehicleModel</c>, so it stays drawn when vanilla
        /// switches the model off (an NPC car parked on an invalid spot). It follows the model's active state instead.
        /// </summary>
        private static void FollowModel(Built b)
        {
            if (b.Root == null) return;
            GameObject model = b.V.vehicleModel;
            if (model == null) return;
            bool shown = model.activeSelf;
            if (shown == b.Shown) return;
            b.Shown = shown;
            b.Root.SetActive(shown);
            Core.Log.Msg("[Interior] " + Registry.Name(b.V) + ": the car model is " + (shown ? "shown" : "hidden") + " - the interior follows.");
        }

        /// <summary>
        /// The fob on the ignition key takes the colour the body shows now: the vanilla colour, a custom paint or a
        /// repaint, on every peer, since each peer reads its own body material. Checked with the tick, so a repaint
        /// shows on the fob within half a second.
        /// </summary>
        private static void FollowKeyTag(Built b)
        {
            if (b.NoKey) return;
            if (b.KeyTag == null)
            {
                Transform key = Frames.Deep(b.V.transform, IgnitionKey);
                var r = key != null ? key.GetComponent<MeshRenderer>() : null;
                if (r == null) { b.NoKey = true; return; }
                var mats = r.sharedMaterials;
                if (mats.Length < 2 || mats[1] == null)
                {
                    b.NoKey = true;
                    Core.Log.Warning("[Interior] " + Registry.Name(b.V) + ": the ignition key has no fob material - the fob keeps its kit colour.");
                    return;
                }
                b.KeyTag = new Material(mats[1]) { name = "Chassis_key_tag" };
                mats[1] = b.KeyTag;
                r.sharedMaterials = mats;
                b.KeyTagColour = new Color(-1f, -1f, -1f);
            }
            Color body = Chassis.Tune.Paint.BodyColour(b.V, out float metallic, out float smooth);
            body.a = 1f;
            if (body == b.KeyTagColour) return;
            b.KeyTagColour = body;
            Chassis.Tune.Paint.Colour(b.KeyTag, body, metallic, smooth);
            Core.Log.Msg("[Interior] " + Registry.Name(b.V) + ": key fob takes the body colour " + Chassis.Tune.Values.Hex(body) + ".");
        }

        /// <summary>The colour the ignition key's fob shows and the body colour, for the debug check.</summary>
        internal static string DescribeKeyTag(LandVehicle lv)
        {
            if (lv == null || !_built.TryGetValue(lv.GetInstanceID(), out var b)) return "no interior built";
            if (b.KeyTag == null) return b.NoKey ? "no ignition key" : "fob not set up yet";
            Color body = Chassis.Tune.Paint.BodyColour(lv, out _, out _);
            return "fob " + Chassis.Tune.Values.Hex(b.KeyTag.color) + ", body " + Chassis.Tune.Values.Hex(body);
        }

        // ---- fitting a vanilla car ---------------------------------------------------------------------------------

        /// <summary>The window band of a car in its root space, or false when its body has no window material.</summary>
        internal static bool WindowBand(LandVehicle lv, GlassProfile glass, out Bounds band)
        {
            band = default;
            bool any = false;
            Transform root = lv.transform;
            foreach (var r in lv.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r == null || r.gameObject.name == LiningName) continue;
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length && i < mesh.subMeshCount; i++)
                {
                    if (!IsWindow(mats[i], glass)) continue;
                    Bounds b = mesh.GetSubMesh(i).bounds;
                    foreach (Vector3 c in Corners(b))
                    {
                        Vector3 p = root.InverseTransformPoint(r.transform.TransformPoint(c));
                        if (!any) { band = new Bounds(p, Vector3.zero); any = true; }
                        else band.Encapsulate(p);
                    }
                }
                // The lower LODs repeat the same windows.
                if (any) break;
            }
            return any;
        }

        /// <summary>
        /// A profile for a vanilla car: one kit seat per vanilla seat (a bench where two sit side by side behind the
        /// front row), a dashboard below the windscreen and a steering wheel ahead of the driver.
        /// </summary>
        private static void FitVanilla(LandVehicle lv)
        {
            string code = ChassisApi.CodeOf(lv);
            try
            {
                var glass = new GlassProfile();
                if (!WindowBand(lv, glass, out Bounds band))
                {
                    _fitFailed.Add(code);
                    Core.Log.Warning("[Interior] " + code + " has no window material - it keeps the vanilla cabin.");
                    return;
                }
                var seats = lv.Seats;
                if (seats == null || seats.Length == 0)
                {
                    _fitFailed.Add(code);
                    Core.Log.Warning("[Interior] " + code + " has no seats - it keeps the vanilla cabin.");
                    return;
                }
                Transform root = lv.transform;
                float belt = band.min.y, roof = band.max.y;
                // The avatars' heads are large for the vanilla cabins. The body sits low enough that the top of the head
                // and a tall hairstyle stay under the roof: they reach about 1.2 m above the cushion. First person looks
                // from the natural eye height, under the roof and at least just above the belt line.
                float cushion = Mathf.Min(belt + (roof - belt) * 0.45f - 0.70f, roof - 1.26f);
                // In the low cabins that rule puts the cushion so low that seat, hips and legs show under the car. The
                // cushion rises to just below the underside, and the feet below rise into the car further down.
                float underside = Underside(lv, root, Lod0(lv.GetComponentInChildren<LODGroup>(true)));
                float lowered = cushion;
                if (!float.IsNaN(underside)) cushion = Mathf.Max(cushion, underside + CushionAboveUnderside);
                float eyes = Mathf.Max(Mathf.Min(cushion + 0.86f, roof - 0.08f), belt + 0.19f);
                // These bodies close the cabin with a lid at the belt line. It is cut out of the body mesh; where that
                // fails, dashboard, wheel and eyes sit above it.
                bool lid = LiddedCodes.Contains(code);
                bool opened = lid && OpenShell(lv, glass, code, band, Lod0(lv.GetComponentInChildren<LODGroup>(true)), null) > 0;
                bool closed = lid && !opened;
                float lift = closed ? 0.16f : 0f;
                if (closed) eyes = Mathf.Max(eyes, Mathf.Min(belt + 0.30f, roof - 0.08f));
                float floor = cushion - 0.32f;

                var profile = new ChassisProfile { Code = code, Interior = new InteriorProfile { Glass = glass, OpenLid = lid } };
                var parts = profile.Interior.Parts;

                int driver = -1;
                float frontZ = float.MinValue;
                var local = new Vector3[seats.Length];
                for (int i = 0; i < seats.Length; i++)
                {
                    if (seats[i] == null) continue;
                    local[i] = root.InverseTransformPoint(seats[i].transform.position);
                    if (seats[i].isDriverSeat) driver = i;
                    frontZ = Mathf.Max(frontZ, local[i].z);
                }
                if (driver < 0) driver = 0;

                // Some vanilla seat transforms sit right at the windscreen; every row moves back until the front row
                // has room for a wheel and a chest behind the dashboard.
                float shift = Mathf.Min(0f, band.max.z - 0.7f - frontZ);
                for (int i = 0; i < seats.Length; i++) local[i].z += shift;
                frontZ += shift;

                // Steering wheel and dashboard, from the driver's place.
                Vector3 d = local[driver];
                float seatZ = d.z;
                // In the short cabins the windscreen starts barely 0.2 m ahead of where the wheel wants to be; the
                // wheel stays clear of the windscreen and the dashboard gets shallower instead of covering the wheel.
                float dashFront = band.max.z;
                Vector3 wheelAt = new Vector3(d.x, belt - 0.13f + lift, Mathf.Min(seatZ + 0.5f, dashFront - 0.18f));
                parts.Add(new KitPart { Kind = "wheel", Position = wheelAt, Rotation = new Vector3(22f, 0f, 0f), Size = new Vector3(0.17f, 0f, 0.3f), Color = new Color(0.12f, 0.12f, 0.13f) });
                float dashBack = wheelAt.z + 0.08f;
                var dash = new KitPart
                {
                    Kind = "dash",
                    Position = new Vector3(band.center.x, belt + 0.02f + lift, dashFront),
                    Size = new Vector3(Mathf.Max(0.6f, band.size.x - 0.12f), closed ? 0.2f : Mathf.Clamp(belt + 0.02f - floor - 0.3f, 0.2f, 0.45f), Mathf.Max(0.08f, dashFront - dashBack)),
                    Color = new Color(0.22f, 0.22f, 0.23f),
                };
                parts.Add(dash);

                // The kit stays inside the body. The windscreen often starts above the belt line and leans back over the
                // dashboard; the dashboard's front edge gives way, then its top. The rear window and the roof slope
                // down over the back row; the seat backs get shorter. The test runs against the body as read back
                // from the GPU, without the cabin lid that is cut out.
                _bands[code] = band;
                var shell = ShellFit.Of(lv, Lod0(lv.GetComponentInChildren<LODGroup>(true)), CabinCentre(band), lid ? band : (Bounds?)null, m => IsWindow(m, glass), out string shellReport);
                var fitNotes = new List<string>();
                if (shell == null) Core.Log.Warning("[Interior] " + code + ": the shell test cannot run (" + shellReport + ") - the kit keeps its formula sizes.");
                else if (FitToShell)
                {
                    float seen = belt - BeltMargin;
                    int before = OutsideCount(shell, dash, underside, seen), now = before;
                    float back0 = dash.Position.z, top0 = dash.Position.y;
                    while (now > 0 && dash.Size.z - DashStep >= 0.08f)
                    {
                        dash.Position -= new Vector3(0f, 0f, DashStep);
                        dash.Size -= new Vector3(0f, 0f, DashStep);
                        now = OutsideCount(shell, dash, underside, seen);
                    }
                    while (now > 0 && top0 - dash.Position.y < DashMaxDrop - 0.001f)
                    {
                        dash.Position -= new Vector3(0f, DashStep, 0f);
                        now = OutsideCount(shell, dash, underside, seen);
                    }
                    if (before > 0)
                        fitNotes.Add("dash " + before + " corner(s) outside, front moved back " + (back0 - dash.Position.z).ToString("F2") + ", top lowered " + (top0 - dash.Position.y).ToString("F2") + (now > 0 ? ", " + now + " still outside" : ""));
                }
                float dashTop = dash.Position.y;
                SetLever(profile);
                Vector3 gaugesAt = new Vector3(d.x, dashTop - 0.06f, dashBack);
                parts.Add(new KitPart { Kind = "gauges", Position = gaugesAt, Size = new Vector3(0.3f, 0.1f, 0.05f), Color = new Color(0.16f, 0.16f, 0.17f) });
                AddInstruments(profile, gaugesAt, wheelAt, new Vector3(band.center.x, dashTop, dashBack));
                AddCabin(profile, band, roof, seatZ, d.x, dash);
                // A sloped windscreen reaches back over the front seats below the top of the window band: the cabin
                // light gives way to the rear until it sits under the roof.
                if (shell != null && FitToShell && FitCabinParts)
                {
                    var dome = parts.FindAll(p => p.Name == DomeHousing || p.Name == Vehicles.CabinLight.DomeName);
                    string note = FitInside(shell, dome, underside, belt - BeltMargin, "cabin light", 0.02f, DomeMaxBack, DomeMaxDrop);
                    if (note != null) fitNotes.Add(note);
                }

                // Seats: the front row one each, a row behind it as one bench.
                var done = new bool[seats.Length];
                for (int i = 0; i < seats.Length; i++)
                {
                    if (seats[i] == null || done[i]) continue;
                    bool front = local[i].z > frontZ - 0.3f;
                    if (front)
                    {
                        parts.Add(new KitPart { Kind = "seat", Position = new Vector3(local[i].x, cushion, local[i].z), Size = new Vector3(0.5f, 0.62f, 0.48f) });
                        done[i] = true;
                        continue;
                    }
                    float minX = local[i].x, maxX = local[i].x;
                    for (int j = i; j < seats.Length; j++)
                    {
                        if (seats[j] == null || done[j] || Mathf.Abs(local[j].z - local[i].z) > 0.3f) continue;
                        minX = Mathf.Min(minX, local[j].x); maxX = Mathf.Max(maxX, local[j].x);
                        done[j] = true;
                    }
                    parts.Add(new KitPart { Kind = "bench", Position = new Vector3((minX + maxX) * 0.5f, cushion, local[i].z), Size = new Vector3(maxX - minX + 0.55f, 0.62f, 0.48f) });
                }
                if (shell != null && Mirrors.Codes.Contains(code))
                {
                    _eyes[code] = new Vector3(d.x, eyes, seatZ);
                    AddRearMirror(parts, shell, code, band, roof, _eyes[code], underside, belt - BeltMargin, fitNotes);
                }
                if (shell != null)
                {
                    foreach (var part in parts)
                    {
                        if (!FitToShell || (part.Kind != "seat" && part.Kind != "bench")) continue;
                        int before = OutsideCount(shell, part, underside, belt - BeltMargin), now = before;
                        float back0 = part.Size.y;
                        while (now > 0 && part.Size.y - BackStep >= BackMin - 0.001f)
                        {
                            part.Size -= new Vector3(0f, BackStep, 0f);
                            now = OutsideCount(shell, part, underside, belt - BeltMargin);
                        }
                        if (before > 0)
                            fitNotes.Add(part.Kind + " at z " + part.Position.z.ToString("F2") + " " + before + " corner(s) outside, back " + back0.ToString("F2") + " -> " + part.Size.y.ToString("F2") + (now > 0 ? ", " + now + " still outside" : ""));
                    }
                    // What still reaches out above the belt line after the fit, part by part.
                    var still = new List<string>();
                    foreach (var part in parts)
                    {
                        int n = OutsideCount(shell, part, underside, belt - BeltMargin);
                        if (n > 0) still.Add(part.Kind + (string.IsNullOrEmpty(part.Name) ? "" : " " + part.Name) + " " + n);
                    }
                    Core.Log.Msg("[Interior] " + code + " shell test (" + shellReport + "): " + (!FitToShell ? "fit off" : fitNotes.Count > 0 ? string.Join("; ", fitNotes) : "every part inside") + "." + (still.Count > 0 ? " Still outside: " + string.Join(", ", still) + "." : ""));
                    if (still.Count > 0) Core.Log.Warning("[Interior] " + code + ": " + still.Count + " kit part(s) still reach out of the body.");
                }
                // After the shell test: the side mirrors sit outside the body on purpose.
                if (shell != null && Mirrors.Codes.Contains(code)) AddSideMirrors(parts, shell, code, band, belt, new Vector3(d.x, eyes, seatZ));

                float feetRaised = 0f;
                profile.Steering = new SteeringProfile { Path = WheelName, Axis = Vector3.forward, Ratio = 5f, Max = 170f };
                for (int i = 0; i < seats.Length; i++)
                {
                    if (seats[i] == null) continue;
                    Vector3 point = root.TransformPoint(new Vector3(local[i].x, cushion, local[i].z));
                    var seat = ChassisApi.FitSeat(lv, i, point, root, null, HipHeight);
                    seat.Eyes = new Vector3(seat.Eyes.x, eyes, seat.Eyes.z);
                    if (seat.Feet != null && !float.IsNaN(underside) && seat.Feet.Position.y < underside + FeetAboveUnderside)
                    {
                        float up = underside + FeetAboveUnderside - seat.Feet.Position.y;
                        seat.Feet.Position += Vector3.up * up;
                        seat.Feet.Knee += Vector3.up * up;
                        feetRaised = Mathf.Max(feetRaised, up);
                    }
                    profile.Seats.Add(seat);
                }
                // Hands on the wheel need the wheel's transform; the kit builds it, so the driver's grip is set here.
                var ds = profile.Seat(driver);
                if (ds != null)
                {
                    ds.Hands.Mode = "wheel";
                    ds.Hands.GripStart = wheelAt + Vector3.right * 0.17f;
                    // The kit wheel's rim: 0.17 m to the middle of a tube 0.024 m thick each way, in the pivot's plane.
                    ds.Hands.RimRadius = 0.17f;
                    ds.Hands.RimThickness = 0.048f;
                }

                _fitted.Add(profile);
                bool used = ChassisApi.Register(profile);
                if (used) _fittedCodes.Add(code);
                Core.Log.Msg("[Interior] fitted " + code + ": window band " + ProfileJson.F(band.min) + " .. " + ProfileJson.F(band.max) + ", cushion "
                    + cushion.ToString("F2") + (cushion > lowered ? " (raised " + (cushion - lowered).ToString("F2") + " above the underside " + underside.ToString("F2") + ")" : "") + (feetRaised > 0f ? ", feet raised " + feetRaised.ToString("F2") : "") + ", driver z " + seatZ.ToString("F2") + (shift < 0f ? " (moved back " + (-shift).ToString("F2") + ")" : "") + (opened ? ", cabin lid cut out" : closed ? ", above the cabin lid" : "") + ", wheel z " + wheelAt.z.ToString("F2") + ", dash " + (dashFront - dashBack).ToString("F2") + " m deep, " + parts.Count + " kit part(s), " + profile.Seats.Count + " seat(s)" + (used ? "." : " - a JSON file wins."));
            }
            catch (Exception e)
            {
                _fitFailed.Add(code);
                Core.Log.Error("[Interior] fitting " + code + " failed - it keeps the vanilla cabin: " + e);
            }
        }

        /// <summary>Where the shell test starts its segments: the middle of the window band, halfway up.</summary>
        private static Vector3 CabinCentre(Bounds band) => new Vector3(band.center.x, (band.min.y + band.max.y) * 0.5f, band.center.z);

        private const string MarksName = "Chassis_ShellMarks";

        /// <summary>
        /// Debug: tests the built kit of <paramref name="lv"/> against its body and, with <paramref name="mark"/>, puts a
        /// small red cube on every corner outside and a green one at the cabin centre. Without it, removes the cubes.
        /// </summary>
        internal static string Probe(LandVehicle lv, bool mark)
        {
            if (lv == null) return "no car";
            string code = ChassisApi.CodeOf(lv);
            var old = lv.transform.Find(MarksName);
            if (old != null) { old.SetParent(null, false); UnityEngine.Object.Destroy(old.gameObject); }
            if (!_built.TryGetValue(lv.GetInstanceID(), out var b) || b.Root == null) return code + ": no interior built";
            if (!_bands.TryGetValue(code, out var band)) return code + ": not fitted in this session, no window band";
            var shell = ShellFit.Of(lv, Lod0(lv.GetComponentInChildren<LODGroup>(true)), CabinCentre(band), LiddedCodes.Contains(code) ? band : (Bounds?)null, m => false, out string report);
            if (shell == null) return code + ": shell test cannot run (" + report + ")";
            Transform root = lv.transform;
            var found = new List<Vector3>();
            var per = new List<string>();
            var tested = new List<string>();
            foreach (var mf in b.Root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null) continue;
                tested.Add(mf.gameObject.name);
                int from = found.Count;
                shell.OutsidePoints(mf.sharedMesh, root.worldToLocalMatrix * mf.transform.localToWorldMatrix, found);
                int n = Keep(found, from, band.min.y - BeltMargin);
                if (n == 0) continue;
                per.Add(mf.gameObject.name + " " + n);
                var at = new List<string>();
                for (int i = from; i < found.Count; i++) at.Add(ProfileJson.F(found[i]));
                Core.Log.Msg("[Interior] probe " + code + " " + mf.gameObject.name + " outside at " + string.Join(" ", at));
            }
            // The occupants: an ellipsoid around each seat's head, from the chin to the crown, against the body.
            var heads = new List<string>();
            var profile = ChassisApi.Get(code);
            if (profile == null) Core.Log.Warning("[Interior] probe " + code + ": no profile, the occupants' heads are not tested.");
            else
                for (int i = 0; i < profile.Seats.Count; i++)
                {
                    Vector3 eyes = profile.Seats[i].Eyes;
                    var outside = new List<string>();
                    foreach (var point in HeadPoints(eyes + new Vector3(0f, HeadUp, -0.02f), HeadSize))
                        if (!shell.Inside(point)) { outside.Add(ProfileJson.F(point)); found.Add(point); }
                    heads.Add("seat " + i + " " + (outside.Count == 0 ? "inside" : outside.Count + " point(s) outside") + " (eyes " + ProfileJson.F(eyes) + (outside.Count > 0 ? ", at " + string.Join(" ", outside) : "") + ")");
                }
            Core.Log.Msg("[Interior] probe " + code + " tested: " + string.Join(", ", tested) + ".");
            Core.Log.Msg("[Interior] probe " + code + " heads: " + (heads.Count > 0 ? string.Join(", ", heads) : "none tested") + ".");
            // Where an outside camera should look: the top of the windscreen, between the cabin light and the mirror.
            Vector3 top = root.TransformPoint(new Vector3(band.center.x, band.max.y, band.max.z));
            foreach (var t in b.Root.GetComponentsInChildren<Transform>(true))
                if (t != null && (t.name == DomeHousing || t.name == Mirrors.RearName))
                    Core.Log.Msg("[Interior] probe " + code + " world " + t.name + " " + ProfileJson.F(t.position) + ".");
            Core.Log.Msg("[Interior] probe " + code + " pose: windscreen front top " + ProfileJson.F(top) + ", forward " + ProfileJson.F(root.forward) + ", right " + ProfileJson.F(root.right) + ".");
            if (mark)
            {
                var holder = new GameObject(MarksName).transform;
                holder.SetParent(root, false);
                Cube(holder, shell.Centre, new Color(0.1f, 0.9f, 0.2f), 0.06f);
                foreach (var p in found) Cube(holder, p, new Color(1f, 0.05f, 0.05f), 0.035f);
            }
            return code + ": " + report + ", " + found.Count + " kit corner(s) outside above the belt line" + (per.Count > 0 ? " - " + string.Join(", ", per) : "") + (mark ? " (red cubes)" : "");
        }

#if DEBUG
        /// <summary>Writes the shell the mirror search reads of <paramref name="lv"/> to UserData/Chassis/shell-&lt;code&gt;.obj.</summary>
        internal static string WriteShell(LandVehicle lv)
        {
            if (lv == null) return "not in a car";
            string code = ChassisApi.CodeOf(lv);
            if (!_bands.TryGetValue(code, out var band)) return code + ": not fitted in this session, no window band";
            var shell = ShellFit.Of(lv, Lod0(lv.GetComponentInChildren<LODGroup>(true)), CabinCentre(band), LiddedCodes.Contains(code) ? band : (Bounds?)null, m => false, out string report);
            if (shell == null) return code + ": shell cannot be read (" + report + ")";
            DumpShell(shell, code, band, float.NaN);
            return code + ": " + report + ", written to " + System.IO.Path.Combine(ChassisApi.Folder, "shell-" + code + ".obj");
        }
#endif

        /// <summary>The probe's head of a seated occupant: an ellipsoid 0.18 m wide, 0.24 m from chin to crown, 0.22 m deep, its middle 4 cm above the eyes.</summary>
        private static readonly Vector3 HeadSize = new Vector3(0.18f, 0.24f, 0.22f);
        private const float HeadUp = 0.04f;

        /// <summary>
        /// 26 points on the surface of the ellipsoid inside a box of <paramref name="size"/>: the six axis ends, the twelve
        /// edge middles and the eight diagonals. A head is round, so the box's own corners (empty space at the crown's
        /// front, where a sloped windscreen meets the roof) are not tested.
        /// </summary>
        private static IEnumerable<Vector3> HeadPoints(Vector3 centre, Vector3 size)
        {
            Vector3 h = size * 0.5f;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                    {
                        if (x == 0 && y == 0 && z == 0) continue;
                        var d = new Vector3(x, y, z).normalized;
                        yield return centre + new Vector3(d.x * h.x, d.y * h.y, d.z * h.z);
                    }
        }

        /// <summary>Drops the points from <paramref name="from"/> on that lie at or below <paramref name="minY"/>; returns how many stay.</summary>
        private static int Keep(List<Vector3> points, int from, float minY)
        {
            var above = new List<Vector3>();
            for (int i = from; i < points.Count; i++) if (points[i].y > minY) above.Add(points[i]);
            points.RemoveRange(from, points.Count - from);
            points.AddRange(above);
            return above.Count;
        }

        private static void Cube(Transform parent, Vector3 at, Color c, float size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localScale = Vector3.one * size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Backlit(c);
        }

        /// <summary>Steps and limits of the shell fit: the dashboard moves in 2 cm steps and drops at most 12 cm; seat backs shrink in 4 cm steps to 0.30 m.</summary>
        private const float DashStep = 0.02f, DashMaxDrop = 0.12f, BackStep = 0.04f, BackMin = 0.30f;

        /// <summary>
        /// The rear-view mirror housing, hung from the top of the windscreen in the middle of the car and turned so the
        /// driver's eye sees straight back through the rear window. The windscreen is where a line forward from above
        /// the driver's eye, just under the roof, first leaves the shell; walls behind the driver, such as a van's
        /// partition, do not count. <see cref="Mirrors"/> puts the glass on its back face.
        /// </summary>
        private static void AddRearMirror(List<KitPart> parts, ShellFit shell, string code, Bounds band, float roof, Vector3 eye, float underside, float minY, List<string> fitNotes)
        {
            float y = roof - 0.10f, x = band.center.x;
            float from = eye.z, limit = band.max.z + 0.5f;
            float exit = shell.FirstExit(new Vector3(x, y, from), new Vector3(0f, 0f, limit - from));
            float z = from + exit * (limit - from);
            if (float.IsNaN(exit))
            {
                Core.Log.Warning("[Interior] " + code + ": no windscreen found ahead of z " + from.ToString("F2") + " at y " + y.ToString("F2") + " - no rear-view mirror.");
#if DEBUG
                DumpShell(shell, code, band, float.NaN);
#endif
                return;
            }
            var at = new Vector3(x, y, z - 0.06f);
            var behind = new Vector3(band.center.x, eye.y, band.min.z - 10f);
            Vector3 normal = ((eye - at).normalized + (behind - at).normalized).normalized;
            Vector3 rotation = Quaternion.LookRotation(-normal, Vector3.up).eulerAngles;
            var mirror = new KitPart { Kind = "mirror", Name = Mirrors.RearName, Position = at, Rotation = rotation, Size = Mirrors.RearSize, Color = new Color(0.10f, 0.10f, 0.11f) };
            parts.Add(mirror);
            // Turned towards the driver, the housing's front corners reach further forward than its centre; on a
            // sloped windscreen its top edge meets the glass sooner. It moves back until all of it is behind the glass.
            if (FitToShell && FitCabinParts)
            {
                string note = FitInside(shell, new List<KitPart> { mirror }, underside, minY, "rear-view mirror", 0.01f, MirrorMaxBack, 0f);
                if (note != null) fitNotes.Add(note);
            }
            Core.Log.Msg("[Interior] " + code + ": rear-view mirror at " + mirror.Position.ToString("F2") + ", windscreen at z " + z.ToString("F2") + ", turned " + rotation.ToString("F1") + ".");
        }

        /// <summary>
        /// An invisible plate on the face of each outside mirror of the body. The vanilla mirrors are part of the body
        /// mesh, so they are found as the shell points ahead of the side windows that stand out further than the door;
        /// their face is the flat part of them that looks back. The plate takes the face's size and angle, and
        /// <see cref="Mirrors"/> puts the glass on it.
        /// </summary>
        private static void AddSideMirrors(List<KitPart> parts, ShellFit shell, string code, Bounds band, float belt, Vector3 eye)
        {
            int before = parts.Count;
            for (int side = -1; side <= 1; side += 2)
                AddSideMirror(parts, shell, code, band, belt, eye, side < 0);
#if DEBUG
            if (parts.Count - before < 2) DumpShell(shell, code, band, belt);
#endif
        }

#if DEBUG
        /// <summary>Writes the shell of a car whose mirror search failed to UserData/Chassis/shell-&lt;code&gt;.obj.</summary>
        private static void DumpShell(ShellFit shell, string code, Bounds band, float belt)
        {
            string path = System.IO.Path.Combine(Chassis.Api.ChassisApi.Folder, "shell-" + code + ".obj");
            try
            {
                System.IO.Directory.CreateDirectory(Chassis.Api.ChassisApi.Folder);
                shell.WriteObj(path);
                Core.Log.Msg("[Interior] " + code + ": shell written to " + path + "; window band " + band.min.ToString("F2") + " to " + band.max.ToString("F2") + (float.IsNaN(belt) ? "" : ", belt " + belt.ToString("F2")) + ".");
            }
            catch (Exception e) { Core.Log.Error("[Interior] " + code + ": writing the shell to " + path + " failed: " + e.Message); }
        }
#endif

        /// <summary>How far behind the length band the face of a cut-off mirror housing is searched, in metres.</summary>
        private const float FaceReach = 0.15f;

        private static void AddSideMirror(List<KitPart> parts, ShellFit shell, string code, Bounds band, float belt, Vector3 eye, bool left)
        {
            string label = left ? "left" : "right";
            // The door is measured first from just under the window line. A body that bulges out below the window
            // line stands out as far as the mirror there, so the second try measures the door from the line up.
            float door = 0f, yMin = belt - 0.15f, yMax = belt + 0.35f, zMin = band.max.z - 0.5f, zMax = band.max.z + 0.6f;
            Vector3 min = Vector3.zero, max = Vector3.zero, face = Vector3.zero, normal = Vector3.zero;
            Vector2 extent = Vector2.zero;
            Vector2[] outline = null;
            int count = 0, faces = 0;
            string miss = null;
            string name = left ? Mirrors.SideLName : Mirrors.SideRName;
            _outlines.Remove(code + "|" + name);
            float[] doorFrom = { yMin, belt };
            for (int k = 0; k < doorFrom.Length; k++)
            {
                if (k > 0) Core.Log.Msg("[Interior] " + code + ": " + miss + "; measuring the door from y " + doorFrom[k].ToString("F2") + " up instead.");
                if (!shell.SideExtent(zMin, zMax, yMin, yMax, doorFrom[k], left, out door, out min, out max, out count))
                    miss = "no " + label + " outside mirror found on the body (door reaches " + door.ToString("F2") + " m out)";
                // A box that reaches the back end of the length band is a housing the band cuts off; its face lies
                // further back, behind the cut.
                else if (!shell.MirrorFace(min.z <= zMin + 0.01f ? zMin - FaceReach : zMin, zMax, yMin, yMax, left, door, out face, out normal, out extent, out faces, out outline))
                    miss = "no " + label + " outside mirror face found on the body (mirror box " + min.ToString("F2") + " to " + max.ToString("F2") + ", " + count + " point(s), none facing back)";
                else if (extent.x < 0.04f || extent.y < 0.03f || extent.x > 0.4f || extent.y > 0.3f)
                    miss = "the " + label + " outside mirror face is " + extent.x.ToString("F2") + " x " + extent.y.ToString("F2") + " m, not a mirror";
                else { miss = null; break; }
            }
            if (miss != null)
            {
                Core.Log.Warning("[Interior] " + code + ": " + miss + " - no " + label + " side mirror.");
                return;
            }
            // An invisible plate just behind the face: Mirrors lays the glass GlassGap in front of its back, so the
            // picture lies on the vanilla mirror and the vanilla housing stays the only one.
            const float depth = 0.004f;
            Vector3 at = face - normal * (depth * 0.5f);
            Quaternion turn = Quaternion.LookRotation(-normal, Vector3.up);
            if (outline != null && outline.Length >= 3) _outlines[code + "|" + name] = outline;
            parts.Add(new KitPart { Kind = "mirror", Name = name, Position = at, Rotation = turn.eulerAngles, Size = new Vector3(extent.x, extent.y, depth), Color = new Color(0.10f, 0.10f, 0.11f) });
            float toEye = Vector3.Angle(normal, eye - face);
            Core.Log.Msg("[Interior] " + code + ": " + label + " side mirror at " + at.ToString("F2") + ", " + extent.x.ToString("F2") + " x " + extent.y.ToString("F2") + " m, turned " + turn.eulerAngles.ToString("F1")
                + ", on the body mirror face (" + faces + " triangle(s), " + toEye.ToString("F0") + " deg off the driver's eye); mirror box " + min.ToString("F2") + " to " + max.ToString("F2") + " (" + count + " point(s)), door " + door.ToString("F2") + " m out.");
        }

        /// <summary>The built mirror housing <paramref name="name"/> of a car, or null when it has none or its kit is hidden.</summary>
        internal static Transform Mirror(LandVehicle lv, string name)
        {
            if (lv == null || !_built.TryGetValue(lv.GetInstanceID(), out var b) || b.Root == null || !b.Shown) return null;
            foreach (var t in b.Root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        /// <summary>
        /// The outline of the vanilla mirror face behind side mirror housing <paramref name="name"/> of a car, filled with
        /// flat triangles in the housing's x and y, three corners each; null when the face search kept none.
        /// </summary>
        internal static Vector2[] MirrorOutline(LandVehicle lv, string name)
        {
            string code = lv != null ? ChassisApi.CodeOf(lv) : null;
            return code != null && _outlines.TryGetValue(code + "|" + name, out var outline) ? outline : null;
        }

        /// <summary>Driver's eye per vehicle code in kit space, where the mirrors were set for it.</summary>
        private static readonly Dictionary<string, Vector3> _eyes = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Where a driver's eyes would be in a car, in world space, or null when its kit is not built or hidden. The kit
        /// root sits on the car's frame without offset, so kit space is frame space.
        /// </summary>
        internal static Vector3? DriverEye(LandVehicle lv)
        {
            if (lv == null || !_built.TryGetValue(lv.GetInstanceID(), out var b) || b.Root == null || !b.Shown) return null;
            string code = ChassisApi.CodeOf(lv);
            if (code == null || !_eyes.TryGetValue(code, out var eye)) return null;
            return b.Root.transform.TransformPoint(eye);
        }

        /// <summary>
        /// How many corners of a kit part lie outside the shell above <paramref name="minY"/>. Below the belt line the
        /// body is opaque: a cushion corner just under the floor or a pedestal in the door does not show.
        /// </summary>
        private static int OutsideCount(ShellFit shell, KitPart part, float underside, float minY = float.NegativeInfinity)
        {
            Mesh mesh = MeshOf(part, underside, out Vector3 at);
            if (mesh == null) return 0;
            try
            {
                var found = new List<Vector3>();
                shell.OutsidePoints(mesh, Matrix4x4.TRS(at, Quaternion.Euler(part.Rotation), Vector3.one), found);
                int n = 0;
                foreach (var p in found) if (p.y > minY) n++;
                return n;
            }
            finally { UnityEngine.Object.Destroy(mesh); }
        }

        /// <summary>Kit corners this far below the belt line still count: the windscreen and the side windows start there.</summary>
        private const float BeltMargin = 0.05f;

        /// <summary>
        /// Moves <paramref name="group"/> back towards the rear in <paramref name="step"/> steps, at most
        /// <paramref name="maxBack"/>, then down in 1 cm steps, at most <paramref name="maxDrop"/>, until a copy of every
        /// part grown by <see cref="FitGrow"/> on each side has no corner outside the body above <paramref name="minY"/>.
        /// The grown copy keeps the part clear of the glass rather than touching it. Returns a note for the shell test
        /// line, or null when the group fits where it is.
        /// </summary>
        private static string FitInside(ShellFit shell, List<KitPart> group, float underside, float minY, string label, float step, float maxBack, float maxDrop)
        {
            if (group.Count == 0)
            {
                Core.Log.Warning("[Interior] shell fit of the " + label + ": no part of it in the kit.");
                return null;
            }
            int Outside()
            {
                int n = 0;
                foreach (var p in group)
                    n += OutsideCount(shell, new KitPart { Kind = p.Kind, Name = p.Name, Position = p.Position, Rotation = p.Rotation, Size = p.Size + FitGrow * 2f }, underside, minY);
                return n;
            }
            void Move(Vector3 by) { foreach (var p in group) p.Position += by; }
            int before = Outside(), now = before;
            if (before == 0) return null;
            float back = 0f, drop = 0f;
            while (now > 0 && back + step <= maxBack + 0.001f) { Move(new Vector3(0f, 0f, -step)); back += step; now = Outside(); }
            while (now > 0 && drop + 0.01f <= maxDrop + 0.001f) { Move(new Vector3(0f, -0.01f, 0f)); drop += 0.01f; now = Outside(); }
            return label + " " + before + " corner(s) outside, moved back " + back.ToString("F2") + (drop > 0f ? ", lowered " + drop.ToString("F2") : "") + (now > 0 ? ", " + now + " still outside" : "");
        }

        /// <summary>How far the shell fit keeps the cabin light and the rear-view mirror from the body: 1 cm sideways and forward, 3 mm up and down.</summary>
        private static readonly Vector3 FitGrow = new Vector3(0.01f, 0.003f, 0.01f);

        /// <summary>The cabin light moves back at most 0.24 m and down at most 4 cm; the rear-view mirror back at most 0.15 m.</summary>
        private const float DomeMaxBack = 0.24f, DomeMaxDrop = 0.04f, MirrorMaxBack = 0.15f;

        /// <summary>The kit's instruments: two needles, three warning lamps, the light and hazard switches, the indicator stalk and the horn.</summary>
        private static void AddInstruments(ChassisProfile profile, Vector3 gauges, Vector3 wheel, Vector3 stack)
        {
            var parts = profile.Interior.Parts;
            // The dials of the gauges kit: 0.22 of its width either side, 0.55 of its height down, on its face.
            const float DialX = 0.066f, DialY = -0.055f;
            var needle = new Vector3(0.004f, 0.032f, 0.002f);
            var orange = new Color(0.95f, 0.32f, 0.08f);
            parts.Add(new KitPart { Kind = "needle", Name = SpeedNeedle, Position = gauges + new Vector3(-DialX, DialY, -0.017f), Size = needle, Color = orange });
            parts.Add(new KitPart { Kind = "needle", Name = RpmNeedle, Position = gauges + new Vector3(DialX, DialY, -0.017f), Size = needle, Color = orange });
            var dark = new Color(0.1f, 0.1f, 0.1f);
            var lamp = new Vector3(0.011f, 0.007f, 0.004f);
            // The side of the cabin the driver sits on: -1 left, 1 right.
            float toWheel = wheel.x > stack.x ? 1f : -1f;
            parts.Add(new KitPart { Kind = "lamp", Name = "Chassis_LampLeft", Position = gauges + new Vector3(-0.013f, -0.03f, -0.014f), Size = lamp, Color = dark });
            parts.Add(new KitPart { Kind = "lamp", Name = "Chassis_LampRight", Position = gauges + new Vector3(0.013f, -0.03f, -0.014f), Size = lamp, Color = dark });
            parts.Add(new KitPart { Kind = "lamp", Name = "Chassis_LampLights", Position = gauges + new Vector3(0f, -0.08f, -0.014f), Size = lamp, Color = dark });

            // Light switch beside the wheel on the door's side (towards the middle the centre stack would cover it), hazard
            // switch on the centre stack (backlit, so it shows in a dark cabin),
            // horn in the hub. The stalk leaves the column down and to the left, between the left forearm and the lower
            // spoke, and its pale tip reaches past the rim.
            parts.Add(new KitPart { Kind = "rocker", Name = LightSwitch, Position = new Vector3(wheel.x + toWheel * 0.25f, gauges.y - 0.05f, gauges.z - 0.008f), Size = new Vector3(0.022f, 0.034f, 0.014f), Color = new Color(0.13f, 0.13f, 0.14f) });
            parts.Add(new KitPart { Kind = "rocker", Name = HazardSwitch, Position = new Vector3(stack.x, stack.y - 0.12f, stack.z - 0.09f), Size = new Vector3(0.042f, 0.03f, 0.014f), Color = new Color(0.9f, 0.1f, 0.06f) });
            var column = Quaternion.Euler(22f, 0f, 0f);
            parts.Add(new KitPart { Kind = "stalk", Name = IndicatorStalk, Position = wheel + column * new Vector3(-0.02f, -0.01f, 0.05f), Rotation = new Vector3(22f, 0f, 55f), Size = new Vector3(0.2f, 0.012f, 0f), Color = new Color(0.1f, 0.1f, 0.11f) });
            parts.Add(new KitPart { Kind = "button", Name = HornButton, Parent = WheelName, Position = wheel + column * new Vector3(0f, 0f, -0.008f), Rotation = new Vector3(22f, 0f, 0f), Size = new Vector3(0.036f, 0f, 0.01f), Color = new Color(0.12f, 0.12f, 0.13f) });

            bool mph = Chassis.Instruments.Sources.Mph;
            profile.Gauges.Add(new GaugeProfile { Name = "speed", Kind = "needle", Path = SpeedNeedle, Source = "speed", Min = 0f, Max = mph ? 80f : 130f });
            profile.Gauges.Add(new GaugeProfile { Name = "rpm", Kind = "needle", Path = RpmNeedle, Source = "rpm", Min = 0f, Max = 7000f });
            var green = new Color(0.25f, 1f, 0.3f);
            profile.Gauges.Add(new GaugeProfile { Name = "indicator_left", Kind = "lamp", Path = "Chassis_LampLeft", Source = "indicator_left", Color = green });
            profile.Gauges.Add(new GaugeProfile { Name = "indicator_right", Kind = "lamp", Path = "Chassis_LampRight", Source = "indicator_right", Color = green });
            profile.Gauges.Add(new GaugeProfile { Name = "lights", Kind = "lamp", Path = "Chassis_LampLights", Source = "lights", Color = new Color(0.3f, 0.65f, 1f) });

            profile.Controls.Add(new ControlProfile { Name = "lights", Label = L10n.N("Lights"), Kind = "toggle", Path = LightSwitch, Action = "lights", Source = "lights", Axis = Vector3.right, Angle = 24f });
            profile.Controls.Add(new ControlProfile { Name = "hazard", Label = L10n.N("Hazard lights"), Kind = "toggle", Path = HazardSwitch, Action = "hazard", Source = "hazard", Axis = Vector3.right, Angle = 20f });
            profile.Controls.Add(new ControlProfile { Name = "indicator", Label = L10n.N("Indicator"), Kind = "knob", Path = IndicatorStalk, Action = "indicator", Source = "indicator", Axis = Vector3.back, Angle = 24f, Min = -1f, Max = 1f, Step = 1f, Default = 0f });
            profile.Controls.Add(new ControlProfile { Name = "horn", Label = L10n.N("Horn"), Kind = "button", Path = HornButton, Action = "horn", Axis = Vector3.forward, Press = 0.006f });

            // Ignition lock on the driver's edge of the centre stack face, level with the hazard switch: right beside
            // the wheel and in the driver's reach, and in view past the rim, where a lock on the dashboard face would
            // sit behind it. The key sticks out of it, blade and upright head, a fob in the body colour hanging below, and turns an
            // eighth to the right while the engine may run. The auto ignition button sits on the other side of the hazard switch, its amber
            // lamp above it lit while it is on.
            var lockAt = new Vector3(stack.x + toWheel * LockFromStackCentre, stack.y - 0.12f, stack.z - 0.088f);
            parts.Add(new KitPart { Kind = "button", Name = IgnitionLock, Position = lockAt, Size = new Vector3(0.016f, 0f, 0.008f), Color = new Color(0.2f, 0.2f, 0.21f) });
            parts.Add(new KitPart { Kind = "key", Name = IgnitionKey, Parent = IgnitionLock, Position = lockAt + new Vector3(0f, 0f, -0.008f), Size = new Vector3(0.006f, 0.026f, 0.04f), Color = new Color(0.78f, 0.78f, 0.8f) });
            var autoAt = new Vector3(stack.x - toWheel * 0.05f, stack.y - 0.12f, stack.z - 0.09f);
            parts.Add(new KitPart { Kind = "button", Name = AutoIgnitionButton, Position = autoAt, Size = new Vector3(0.012f, 0f, 0.012f), Color = new Color(0.13f, 0.13f, 0.14f) });
            parts.Add(new KitPart { Kind = "lamp", Name = AutoIgnitionLamp, Position = autoAt + new Vector3(0f, 0.022f, -0.004f), Size = new Vector3(0.008f, 0.005f, 0.004f), Color = dark });
            profile.Gauges.Add(new GaugeProfile { Name = Vehicles.Ignition.AutoName, Kind = "lamp", Path = AutoIgnitionLamp, Source = "auto_ignition", Color = new Color(1f, 0.62f, 0.1f) });
            profile.Controls.Add(new ControlProfile { Name = Vehicles.Ignition.ControlName, Label = L10n.N("Ignition"), Kind = "toggle", Path = IgnitionKey, Action = Vehicles.Ignition.ControlName, Source = "ignition", Axis = Vector3.back, Angle = 45f });
            profile.Controls.Add(new ControlProfile { Name = Vehicles.Ignition.AutoName, Label = L10n.N("Auto ignition"), Kind = "toggle", Path = AutoIgnitionButton, Action = Vehicles.Ignition.AutoName, Source = "auto_ignition", Default = 1f, Axis = Vector3.forward, Angle = 0f, Press = 0.004f });
        }

        internal const string IgnitionLock = "Chassis_IgnitionLock", IgnitionKey = "Chassis_IgnitionKey";
        /// <summary>How far the ignition lock sits from the centre of the 0.26 m wide centre stack, towards the wheel.</summary>
        private const float LockFromStackCentre = 0.085f;
        internal const string AutoIgnitionButton = "Chassis_AutoIgnition", AutoIgnitionLamp = "Chassis_LampAutoIgnition";

        /// <summary>
        /// The cabin light in the middle of the roof, just behind the front seats' eyes, and the glovebox lid on the
        /// passenger's side of the dashboard face. Both are switches: the lamp presses in, the lid swings open.
        /// </summary>
        private static void AddCabin(ChassisProfile profile, Bounds band, float roof, float seatZ, float driverX, KitPart dash)
        {
            var parts = profile.Interior.Parts;
            // A dark housing flush with the headliner and, set into it, a smaller milky lens that sits a few millimetres
            // proud of it. The lens is the switch: a click presses it up into the housing, which stays put. CabinLight
            // fades the lens itself; a lamp gauge only knows lit or dark.
            var domeAt = new Vector3(band.center.x, roof, seatZ + 0.12f);
            parts.Add(new KitPart { Kind = "panel", Name = DomeHousing, Position = domeAt + new Vector3(0f, -0.009f, 0f), Size = new Vector3(0.2f, 0.018f, 0.12f), Color = new Color(0.11f, 0.11f, 0.12f) });
            parts.Add(new KitPart { Kind = "panel", Name = Vehicles.CabinLight.DomeName, Position = domeAt + new Vector3(0f, -0.02f, 0f), Size = new Vector3(0.14f, 0.01f, 0.07f), Color = new Color(0.86f, 0.84f, 0.78f) });
            // Three positions (Auto, On, Off); a click steps through them, the wheel too.
            profile.Controls.Add(new ControlProfile { Name = Vehicles.CabinLight.ControlName, Label = L10n.N("Cabin light"), Kind = "knob", Min = Vehicles.CabinLight.Auto, Max = Vehicles.CabinLight.Off, Step = 1f, Default = Vehicles.CabinLight.Auto, Path = Vehicles.CabinLight.DomeName, Angle = 0f, Axis = Vector3.up, Press = 0.006f });

            // The passenger side mirrors the driver across the middle of the cabin.
            float passengerX = 2f * band.center.x - driverX;
            float faceZ = dash.Position.z - dash.Size.z - 0.004f;
            float y = dash.Position.y - Mathf.Min(0.12f, dash.Size.y * 0.5f);
            parts.Add(new KitPart { Kind = "panel", Name = GloveboxLid, Position = new Vector3(passengerX, y, faceZ), Size = new Vector3(0.3f, 0.11f, 0.012f), Color = new Color(0.19f, 0.19f, 0.2f) });
            profile.Controls.Add(new ControlProfile { Name = Vehicles.Glovebox.ControlName, Label = L10n.N("Glovebox"), Kind = "button", Path = GloveboxLid, Action = Vehicles.Glovebox.ControlName, Axis = Vector3.forward, Press = 0.004f });
        }

        internal const string GloveboxLid = "Chassis_GloveboxLid", DomeHousing = "Chassis_DomeHousing";
        internal const string GearLever = "Chassis_GearLever";
        internal const string SpeedNeedle = "Chassis_SpeedNeedle", RpmNeedle = "Chassis_RpmNeedle";
        internal const string LightSwitch = "Chassis_LightSwitch", HazardSwitch = "Chassis_HazardSwitch", IndicatorStalk = "Chassis_IndicatorStalk", HornButton = "Chassis_HornButton";

        // ---- building ----------------------------------------------------------------------------------------------

        private static void Build(LandVehicle lv, ChassisProfile profile)
        {
            var b = new Built { V = lv };
            _built[lv.GetInstanceID()] = b;
            try
            {
                Transform frame = Frames.Resolve(lv.transform, profile.Frame);
                if (frame == null) { Core.Log.Warning("[Interior] " + Registry.Name(lv) + ": frame '" + profile.Frame + "' not found - no interior."); return; }
                var ip = profile.Interior;
                LODGroup lod = lv.GetComponentInChildren<LODGroup>(true);
                var kitRenderers = new List<Renderer>();

                var old = frame.Find(RootName);
                if (old != null)
                {
                    // Out of the frame at once: Destroy waits for the end of the frame, and gauges bind by name meanwhile.
                    old.SetParent(null, false);
                    UnityEngine.Object.Destroy(old.gameObject);
                }
                b.Root = new GameObject(RootName);
                b.Root.transform.SetParent(frame, false);

                string source;
                float underside = float.NaN, raised = 0f;
                if (_factories.TryGetValue(profile.Code, out var factory))
                {
                    source = "mod interior";
                    GameObject made = null;
                    try { made = factory(lv); }
                    catch (Exception e) { Core.Log.Error("[Interior] the interior factory for '" + profile.Code + "' failed on " + Registry.Name(lv) + ": " + e); }
                    if (made != null)
                    {
                        made.transform.SetParent(b.Root.transform, false);
                        foreach (var r in made.GetComponentsInChildren<Renderer>(true)) if (r != null) kitRenderers.Add(r);
                    }
                    else Core.Log.Warning("[Interior] the interior factory for '" + profile.Code + "' gave nothing for " + Registry.Name(lv) + " - the cabin stays empty.");
                }
                else
                {
                    source = "kit";
                    int n = 0;
                    var placed = new List<KeyValuePair<KitPart, Transform>>();
                    underside = Underside(lv, frame, Lod0(lod));
                    foreach (var part in ip.Parts)
                    {
                        string k = (part.Kind ?? "").ToLowerInvariant();
                        if (!float.IsNaN(underside) && (k == "seat" || k == "bench")) raised = Mathf.Max(raised, underside + SeatAboveUnderside - part.Position.y);
                    }
                    foreach (var part in ip.Parts)
                    {
                        var r = Piece(b.Root.transform, part, profile.Code + "_" + n++, underside);
                        if (r == null) continue;
                        kitRenderers.Add(r);
                        placed.Add(new KeyValuePair<KitPart, Transform>(part, r.transform));
                    }
                    // A part can hang below another one, e.g. the horn button below the wheel, and moves with it.
                    foreach (var kv in placed)
                    {
                        if (string.IsNullOrEmpty(kv.Key.Parent)) continue;
                        var parent = b.Root.transform.Find(kv.Key.Parent);
                        if (parent == null) { Core.Log.Warning("[Interior] kit part '" + kv.Key.Name + "' hangs below '" + kv.Key.Parent + "', which is not in the kit - it stays where it is."); continue; }
                        kv.Value.SetParent(parent, true);
                    }
                }

                int opened = 0;
                if (ip.OpenLid && ip.Glass != null && WindowBand(lv, ip.Glass, out Bounds band))
                    opened = OpenShell(lv, ip.Glass, profile.Code, band, Lod0(lod), b);
                b.Glass = ip.Glass;
                b.LiningColor = ip.LiningColor;
                int glazed = ip.Glass != null ? Glaze(lv, ip.Glass, b) : 0;
                int lined = ip.Lining ? Line(lv, ip, b, kitRenderers, lod) : 0;
                AddToLod(lod, kitRenderers, Registry.Name(lv));
                // The steering wheel, needles and switches only exist from now on; their rigs look them up again.
                Vehicles.Parts.Forget(lv);
                Instruments.Gauges.Forget(lv);
                Instruments.Controls.Forget(lv);
                Core.Log.Msg("[Interior] " + Registry.Name(lv) + ": " + kitRenderers.Count + " " + source + " renderer(s), " + glazed + " window slot(s) tinted, " + lined + " shell(s) lined" + (ip.OpenLid ? ", " + opened + " opened" : "") + (float.IsNaN(underside) ? "" : ", underside y " + underside.ToString("F2")) + (raised > 0f ? ", seats raised " + raised.ToString("F2") + " m into the body" : "") + ".");
            }
            catch (Exception e) { Core.Log.Error("[Interior] building the interior of " + Registry.Name(lv) + " failed: " + e); }
        }

        /// <summary>
        /// Lowest point of the car body in the frame: the most detailed body meshes, without the wheels and the kit.
        /// NaN when the car has no such mesh.
        /// </summary>
        private static float Underside(LandVehicle lv, Transform frame, HashSet<int> lod0)
        {
            float low = float.NaN;
            try
            {
                var wheels = new List<Transform>();
                foreach (var w in lv.AllWheels()) if (w != null) wheels.Add(w.transform);
                foreach (var r in lv.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r == null || r.gameObject.name.StartsWith("Chassis_") || InKit(r.transform)) continue;
                    if (lod0 != null && !lod0.Contains(r.GetInstanceID())) continue;
                    bool onWheel = false;
                    foreach (var w in wheels) if (r.transform.IsChildOf(w)) { onWheel = true; break; }
                    if (onWheel) continue;
                    var mf = r.GetComponent<MeshFilter>();
                    var mesh = mf != null ? mf.sharedMesh : null;
                    if (mesh == null) continue;
                    foreach (Vector3 c in Corners(mesh.bounds))
                    {
                        float y = frame.InverseTransformPoint(r.transform.TransformPoint(c)).y;
                        if (float.IsNaN(low) || y < low) low = y;
                    }
                }
            }
            catch (Exception e) { Core.Log.Warning("[Interior] measuring the underside of " + Registry.Name(lv) + " failed - the seats keep their full pedestals: " + e.Message); }
            return low;
        }

        /// <summary>True for anything under an interior root, including one that is still waiting to be destroyed.</summary>
        private static bool InKit(Transform t)
        {
            for (; t != null; t = t.parent) if (t.name == RootName) return true;
            return false;
        }

        /// <summary>Lowest height of a kit seat's cushion top above the lowest point of the body: a 4 cm cushion plus 1 cm.</summary>
        private const float SeatAboveUnderside = 0.05f;

        /// <summary>
        /// In the low cabins the cushion sits just above the body's underside: it gets thinner, and the pedestal reaches
        /// at most 0.32 m down and ends above the underside, so nothing shows under the car.
        /// </summary>
        private static void SeatShape(float underside, ref Vector3 at, out float thick, out float drop)
        {
            thick = 0.12f;
            drop = 0.32f;
            if (float.IsNaN(underside)) return;
            at.y = Mathf.Max(at.y, underside + SeatAboveUnderside);
            thick = Mathf.Clamp(at.y - underside - 0.01f, SeatAboveUnderside - 0.01f, 0.12f);
            drop = Mathf.Clamp(at.y - underside - 0.08f, 0f, 0.32f);
        }

        /// <summary>
        /// The mesh of a kit part for a car, shared by all parts of the same shape. These meshes outlive the scene, so one
        /// per car would pile up with every load. Seat shapes compare to the millimetre, because the underside of two cars
        /// of one model differs by rounding.
        /// </summary>
        private static Mesh SharedMeshOf(KitPart part, float underside, out Vector3 at)
        {
            string kind = (part.Kind ?? "").ToLowerInvariant();
            at = part.Position;
            var key = new System.Text.StringBuilder(kind);
            foreach (float f in new[] { part.Size.x, part.Size.y, part.Size.z }) key.Append('|').Append(f.ToString("F4", CultureInfo.InvariantCulture));
            if (kind == "seat" || kind == "bench")
            {
                SeatShape(underside, ref at, out float thick, out float drop);
                key.Append('|').Append(thick.ToString("F3", CultureInfo.InvariantCulture)).Append('|').Append(drop.ToString("F3", CultureInfo.InvariantCulture));
            }
            string shape = key.ToString();
            if (_kitMeshes.TryGetValue(shape, out var mesh) && mesh != null) return mesh;
            mesh = MeshOf(part, underside, out at);
            if (mesh != null) _kitMeshes[shape] = mesh;
            return mesh;
        }

        /// <summary>A new mesh for a kit part and where it stands in the frame (seats rise above the underside), or null for an unknown kind.</summary>
        private static Mesh MeshOf(KitPart part, float underside, out Vector3 at)
        {
            Mesh mesh;
            string kind = (part.Kind ?? "").ToLowerInvariant();
            at = part.Position;
            switch (kind)
            {
                case "seat":
                case "bench":
                {
                    SeatShape(underside, ref at, out float thick, out float drop);
                    mesh = KitMesh.Seat(part.Size, drop, "Chassis_" + kind, thick);
                    break;
                }
                case "dash":
                    mesh = KitMesh.Dash(part.Size, "Chassis_dash");
                    break;
                case "wheel":
                    mesh = KitMesh.Wheel(part.Size.x, part.Size.z, "Chassis_wheel");
                    break;
                case "gauges":
                    mesh = KitMesh.Gauges(part.Size, "Chassis_gauges");
                    break;
                case "needle":
                    mesh = KitMesh.Needle(part.Size, "Chassis_needle");
                    break;
                case "rocker":
                    mesh = KitMesh.Rocker(part.Size, "Chassis_rocker");
                    break;
                case "button":
                    mesh = KitMesh.Button(part.Size, "Chassis_button");
                    break;
                case "stalk":
                    mesh = KitMesh.Stalk(part.Size, "Chassis_stalk");
                    break;
                case "lever":
                    mesh = KitMesh.Lever(part.Size, "Chassis_lever");
                    break;
                case "key":
                    mesh = KitMesh.Key(part.Size, "Chassis_key");
                    break;
                case "lamp":
                    mesh = new KitMesh().Box(Vector3.zero, part.Size).Build("Chassis_lamp");
                    break;
                case "panel":
                    mesh = new KitMesh().Box(Vector3.zero, part.Size).Build("Chassis_panel");
                    break;
                case "mirror":
                    mesh = new KitMesh().Box(Vector3.zero, part.Size).Build("Chassis_mirror");
                    break;
                default:
                    Core.Log.Warning("[Interior] unknown kit part '" + part.Kind + "' - skipped.");
                    return null;
            }
            return mesh;
        }

        private static Renderer Piece(Transform parent, KitPart part, string name, float underside)
        {
            string kind = (part.Kind ?? "").ToLowerInvariant();
            Mesh mesh = SharedMeshOf(part, underside, out Vector3 at);
            if (mesh == null) return null;
            string objectName = !string.IsNullOrEmpty(part.Name) ? part.Name : kind == "wheel" ? WheelName : "Chassis_" + kind + "_" + name;
            var go = new GameObject(objectName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(part.Rotation);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            var body = objectName == HazardSwitch ? Backlit(part.Color) : Flat(part.Color);
            if (mesh.subMeshCount > 1) r.sharedMaterials = new[] { body, Flat(Accent(kind, part.Color)) };
            else r.sharedMaterial = body;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // A side mirror plate only carries the glass; the vanilla mirror around it is the housing.
            if (objectName == Mirrors.SideLName || objectName == Mirrors.SideRName) r.enabled = false;
            return r;
        }

        /// <summary>
        /// Swaps the body meshes of the most detailed LOD that carry windows for copies without the cabin lid. With no
        /// <paramref name="b"/> it only makes the copies, to learn whether the lid can go. Runs before the glass goes in,
        /// while the window slots still have their vanilla materials.
        /// </summary>
        private static int OpenShell(LandVehicle lv, GlassProfile glass, string code, Bounds band, HashSet<int> lod0, Built b)
        {
            int opened = 0;
            Transform root = lv.transform;
            foreach (var r in lv.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r == null || r.gameObject.name == LiningName) continue;
                if (lod0 != null && !lod0.Contains(r.GetInstanceID())) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var mats = r.sharedMaterials;
                var window = new bool[mats.Length];
                bool any = false;
                for (int i = 0; i < mats.Length; i++) any |= window[i] = IsWindow(mats[i], glass);
                if (!any) continue;
                // Under a tuning cut, the cabin opens from the whole mesh; the tuning cuts the opened copy again.
                Mesh src = Chassis.Tune.Body.Uncut(mf) ?? mf.sharedMesh;
                Matrix4x4 toRoot = root.worldToLocalMatrix * r.transform.localToWorldMatrix;
                Mesh open = ShellCut.Open(src, code, toRoot, band, window, out string report);
                if (b == null) Core.Log.Msg("[Interior] " + code + " " + src.name + ": " + report + ".");
                if (open == null) continue;
                opened++;
                if (b == null) continue;
                b.Opened.Add(mf);
                b.Closed.Add(src);
                mf.sharedMesh = open;
            }
            return opened;
        }

        /// <summary>
        /// Puts the tinted glass into every window slot of the car's renderers. The kit and the lining only exist in the
        /// first LOD, so the renderers that belong to the lower LODs only get an opaque pane in the glass colour instead;
        /// seen through a clear one, the car would be hollow.
        /// </summary>
        private static int Glaze(LandVehicle lv, GlassProfile glass, Built b)
        {
            int slots = 0;
            Color tint = Chassis.Tune.Apply.TintOf(lv) ?? glass.Tint;
            Material tinted = Glass(tint), solid = null;
            var far = HigherLods(lv);
            foreach (var r in lv.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r == null || r.gameObject.name == LiningName) continue;
                var mats = r.sharedMaterials;
                Material[] copy = null;
                bool isFar = far.Contains(r.GetInstanceID());
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!IsWindow(mats[i], glass)) continue;
                    if (copy == null) { copy = new Material[mats.Length]; for (int k = 0; k < mats.Length; k++) copy[k] = mats[k]; }
                    if (isFar && solid == null) solid = FarGlass(tint, b.LiningColor);
                    copy[i] = isFar ? solid : tinted;
                    slots++;
                }
                if (copy == null) continue;
                var original = new Material[mats.Length];
                for (int k = 0; k < mats.Length; k++) original[k] = mats[k];
                b.Glazed.Add(r);
                b.Far.Add(isFar);
                b.Original.Add(original);
                r.sharedMaterials = copy;
                b.Shadows.Add(r.shadowCastingMode);
                // Clear panes cast no shadow, and the floor faces down, so it casts none by itself: the sun would come
                // in through a window and light the ground under the car. Both faces casting closes the floor.
                if (FloorCasts && !isFar && r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On)
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
            }
            return slots;
        }

        /// <summary>
        /// Draws the inside of each glazed body shell: a copy of its mesh with front faces culled, in the lining colour,
        /// and the glass in the window slots, so the windows also look tinted from inside.
        /// </summary>
        private static int Line(LandVehicle lv, InteriorProfile ip, Built b, List<Renderer> lodRenderers, LODGroup lod)
        {
            int lined = 0;
            Material lining = Lining(ip.LiningColor);
            Material glassInside = ip.Glass != null ? Glass(Chassis.Tune.Apply.TintOf(lv) ?? ip.Glass.Tint, true) : null;
            var lod0 = Lod0(lod);
            for (int i = 0; i < b.Glazed.Count; i++)
            {
                var r = b.Glazed[i];
                if (r == null) continue;
                if (lod0 != null && !lod0.Contains(r.GetInstanceID())) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var orig = b.Original[i];
                var mats = new Material[orig.Length];
                var window = new bool[orig.Length];
                for (int k = 0; k < orig.Length; k++) mats[k] = (window[k] = IsWindow(orig[k], ip.Glass)) ? (glassInside ?? lining) : lining;
                var inside = ShellCut.Inside(mf.sharedMesh, lv.transform.worldToLocalMatrix * r.transform.localToWorldMatrix, window, out string why);
                if (inside == null) Core.Log.Warning("[Interior] " + Registry.Name(lv) + ": the lining of " + mf.sharedMesh.name + " keeps its sloped side walls, which may show as bright bars inside (" + why + ").");
                var go = new GameObject(LiningName);
                go.transform.SetParent(r.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = inside ?? mf.sharedMesh;
                var lr = go.AddComponent<MeshRenderer>();
                lr.sharedMaterials = mats;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                b.Linings.Add(go);
                if (glassInside != null) b.LiningGlass.Add(new KeyValuePair<Renderer, bool[]>(lr, window));
                lodRenderers.Add(lr);
                lined++;
            }
            return lined;
        }

        internal static HashSet<int> Lod0(LODGroup lod)
        {
            if (lod == null) return null;
            try
            {
                var lods = lod.GetLODs();
                if (lods == null || lods.Length == 0) return null;
                var set = new HashSet<int>();
                foreach (var r in lods[0].renderers) if (r != null) set.Add(r.GetInstanceID());
                return set;
            }
            catch (Exception e) { Core.Log.Warning("[Interior] reading the LOD group failed - every shell is lined: " + e.Message); return null; }
        }

        /// <summary>The renderers that only the lower LODs use; one that is in the first LOD as well is not among them.</summary>
        private static HashSet<int> HigherLods(LandVehicle lv)
        {
            var set = new HashSet<int>();
            var lod = lv.GetComponentInChildren<LODGroup>(true);
            if (lod == null) return set;
            try
            {
                var lods = lod.GetLODs();
                for (int i = 1; i < lods.Length; i++)
                    foreach (var r in lods[i].renderers) if (r != null) set.Add(r.GetInstanceID());
                if (lods.Length > 0) foreach (var r in lods[0].renderers) if (r != null) set.Remove(r.GetInstanceID());
            }
            catch (Exception e) { Core.Log.Warning("[Interior] " + Registry.Name(lv) + ": reading the LOD group failed - the windows of the lower LODs stay clear: " + e.Message); }
            return set;
        }

        /// <summary>The kit fades out with the car's most detailed LOD.</summary>
        private static void AddToLod(LODGroup lod, List<Renderer> add, string who)
        {
            if (lod == null || add.Count == 0) return;
            try
            {
                var lods = lod.GetLODs();
                if (lods == null || lods.Length == 0) return;
                var first = lods[0];
                var list = new List<Renderer>();
                foreach (var r in first.renderers) if (r != null) list.Add(r);
                list.AddRange(add);
                first.renderers = list.ToArray();
                lods[0] = first;
                lod.SetLODs(lods);
            }
            catch (Exception e) { Core.Log.Warning("[Interior] " + who + ": the kit could not join the LOD group, it stays drawn at any distance: " + e.Message); }
        }

        // ---- removing ----------------------------------------------------------------------------------------------

        /// <summary>Takes every built interior out again and puts the original windows back.</summary>
        internal static int RemoveAll()
        {
            int n = 0;
            foreach (var b in _built.Values) if (Remove(b)) n++;
            _built.Clear();
            Core.Log.Msg("[Interior] removed " + n + " interior(s).");
            return n;
        }

        private static bool Remove(Built b)
        {
            try
            {
                for (int i = 0; i < b.Glazed.Count; i++)
                {
                    if (b.Glazed[i] == null) continue;
                    b.Glazed[i].sharedMaterials = b.Original[i];
                    b.Glazed[i].shadowCastingMode = b.Shadows[i];
                }
                for (int i = 0; i < b.Opened.Count; i++) if (b.Opened[i] != null) b.Opened[i].sharedMesh = b.Closed[i];
                foreach (var go in b.Linings) if (go != null) UnityEngine.Object.Destroy(go);
                Instruments.Gauges.Forget(b.V);
                Instruments.Controls.Forget(b.V);
                if (b.Root != null)
                {
                    b.Root.transform.SetParent(null, false);
                    UnityEngine.Object.Destroy(b.Root);
                }
                Vehicles.Parts.Forget(b.V);
                return true;
            }
            catch (Exception e) { Core.Log.Error("[Interior] removing the interior of " + Registry.Name(b.V) + " failed: " + e.Message); return false; }
        }

        internal static void Reset()
        {
            _next = 0f;
            _built.Clear();
            _fitFailed.Clear();
        }

        internal static string Describe() => "interior " + (Enabled ? "on" : "off") + ", " + _built.Count + " car(s) built, " + _kitMeshes.Count + " kit mesh(es)";

        // ---- materials ---------------------------------------------------------------------------------------------

        private static bool IsWindow(Material m, GlassProfile glass)
        {
            if (m == null || glass == null) return false;
            string name = m.name;
            foreach (string prefix in glass.Materials)
                if (!string.IsNullOrEmpty(prefix) && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static Material Lit(string key, Color c)
        {
            if (_materials.TryGetValue(key, out var mat) && mat != null) return mat;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) { Core.Log.Error("[Interior] URP/Lit shader not found - the kit uses the default shader."); shader = Shader.Find("Standard"); }
            mat = new Material(shader) { name = "Chassis_" + key };
            mat.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            mat.SetColor("_BaseColor", c);
            mat.SetFloat("_Smoothness", 0.15f);
            mat.SetFloat("_Metallic", 0f);
            _materials[key] = mat;
            return mat;
        }

        private static Material Flat(Color c) => Lit("kit_" + c, c);

        /// <summary>A kit colour that glows faintly, like a switch lit from behind.</summary>
        private static Material Backlit(Color c)
        {
            string key = "backlit_" + c;
            if (_materials.TryGetValue(key, out var mat) && mat != null) return mat;
            mat = new Material(Lit("kit_" + c, c)) { name = "Chassis_" + key };
            mat.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", c * 0.6f);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            _materials[key] = mat;
            return mat;
        }

        /// <summary>The second colour of a kit piece: dark vents on the dashboard, pale dials, a lighter horn pad.</summary>
        private static Color Accent(string kind, Color c)
        {
            switch (kind)
            {
                case "gauges": return new Color(0.78f, 0.8f, 0.74f);
                case "wheel": return new Color(c.r * 1.9f, c.g * 1.9f, c.b * 1.9f);
                case "rocker": return new Color(0.85f, 0.85f, 0.8f);
                case "button": return new Color(c.r * 1.6f, c.g * 1.6f, c.b * 1.6f);
                case "stalk": return new Color(0.5f, 0.5f, 0.52f);
                // The fob; a built car's base kit paints it in the body colour (FollowKeyTag).
                case "key": return new Color(0.85f, 0.12f, 0.08f);
                default: return new Color(c.r * 0.35f, c.g * 0.35f, c.b * 0.35f);
            }
        }

        /// <summary>The lining shows the back faces of the body shell.</summary>
        private static Material Lining(Color c)
        {
            string key = "lining_" + c;
            if (_materials.TryGetValue(key, out var mat) && mat != null) return mat;
            mat = Lit(key, c);
            mat.SetFloat("_Cull", 1f); // front
            return mat;
        }

        /// <summary>The vanilla glass the copies start from: the RV's windows, a transparent URP/Lit the game ships.</summary>
        private const string VanillaGlassName = "Rv glass mat";

        private static Material _vanillaGlass;
        private static bool _vanillaGlassSought;

        /// <summary>Smoothness and metallic of the tinted glass; the reflections are what make it read as glass.</summary>
        internal static float GlassSmoothness = 0.97f, GlassMetallic = 0.6f;

        /// <summary>
        /// The inside face is lit with the outward normal, so it catches the sky; it gets this share of the tint's alpha
        /// and a duller surface, so the view out stays clear.
        /// </summary>
        internal static float GlassInside = 0.3f;

        /// <summary>Premultiplied alpha, as the vanilla Car_Glass: reflections stay at full strength however clear the tint.</summary>
        internal static bool GlassPremultiply = true;

        /// <summary>
        /// Tinted glass: a copy of the vanilla RV glass, so the shader variant for transparency is one the game already
        /// uses, recoloured. Without it, URP/Lit set to Transparent / Alpha as the material inspector writes it.
        /// </summary>
        private static Material Glass(Color tint, bool inside = false)
        {
            string key = "glass_" + tint + (inside ? "_in" : "");
            if (_materials.TryGetValue(key, out var mat) && mat != null) return mat;
            Material vanilla = VanillaGlass();
            if (vanilla != null)
            {
                mat = new Material(vanilla) { name = "Chassis_" + key };
                mat.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                _materials[key] = mat;
            }
            else
            {
                mat = Lit(key, tint);
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", 5f);   // SrcAlpha
                mat.SetFloat("_DstBlend", 10f);  // OneMinusSrcAlpha
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.renderQueue = 3000;
            }
            mat.SetShaderPassEnabled("ShadowCaster", false);
            Tune(mat, tint, inside);
            if (inside) mat.SetFloat("_Cull", 1f);
            return mat;
        }

        /// <summary>The tint laid over the lining colour as one opaque colour, for the panes of the lower LODs.</summary>
        private static Material FarGlass(Color tint, Color lining)
        {
            Color c = Color.Lerp(lining, new Color(tint.r, tint.g, tint.b, 1f), tint.a);
            c.a = 1f;
            return Lit("far_glass_" + c, c);
        }

        private static void Tune(Material mat, Color tint, bool inside)
        {
            if (inside) tint.a *= GlassInside;
            mat.SetColor("_BaseColor", tint);
            mat.SetFloat("_Smoothness", inside ? GlassSmoothness * 0.5f : GlassSmoothness);
            mat.SetFloat("_Metallic", GlassMetallic);
            mat.SetFloat("_Blend", GlassPremultiply ? 1f : 0f);
            mat.SetFloat("_SrcBlend", GlassPremultiply ? 1f : 5f); // One : SrcAlpha
            mat.SetFloat("_DstBlend", 10f);                        // OneMinusSrcAlpha
            if (GlassPremultiply) mat.EnableKeyword("_ALPHAPREMULTIPLY_ON"); else mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.SetFloat("_EnvironmentReflections", 1f);
            mat.SetFloat("_SpecularHighlights", 1f);
            mat.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            mat.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
            // The game's screen fog runs after the transparent queue and reads the depth texture. A pane that writes no
            // depth gets the fog of the street behind it, which washes even a black tint out to grey. The outside glass
            // therefore writes depth in the transparent queue, so the fog sees the pane. The opaque queue is no option:
            // the game renders deferred, and there the glass would lose its blending and turn solid. The inside glass is
            // looked through from the cabin, where the fog of the street behind is right, and writes no depth.
            bool depth = !inside && GlassDepth > 0;
            mat.renderQueue = 3000;
            mat.SetFloat("_ZWrite", depth ? 1f : 0f);
        }

        /// <summary>0: the outside glass writes no depth. 1: it writes depth in the transparent queue.</summary>
        internal static int GlassDepth = 1;

        private static Material VanillaGlass()
        {
            if (_vanillaGlass != null) return _vanillaGlass;
            if (_vanillaGlassSought) return null;
            _vanillaGlassSought = true;
            try
            {
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                    if (m != null && m.name == VanillaGlassName) { _vanillaGlass = m; break; }
            }
            catch (Exception e) { Core.Log.Warning("[Interior] looking for the vanilla glass failed: " + e.Message); }
            if (_vanillaGlass != null) Core.Log.Msg("[Interior] tinted glass copies '" + VanillaGlassName + "' (" + _vanillaGlass.shader.name + ").");
            else Core.Log.Warning("[Interior] '" + VanillaGlassName + "' is not loaded - the tinted glass is a transparent URP/Lit of its own.");
            return _vanillaGlass;
        }

        /// <summary>Sets every tinted glass already made to these values (debug console).</summary>
        internal static int Retint(Color? tint, float smoothness, float metallic, bool premultiply, float inside)
        {
            GlassSmoothness = smoothness;
            GlassMetallic = metallic;
            GlassPremultiply = premultiply;
            GlassInside = inside;
            int n = 0;
            foreach (var kv in _materials)
            {
                if (!kv.Key.StartsWith("glass_") || kv.Value == null) continue;
                bool inner = kv.Key.EndsWith("_in");
                Color c = tint ?? kv.Value.GetColor("_BaseColor");
                if (!tint.HasValue && inner && GlassInside > 0f) c.a /= GlassInside;
                Tune(kv.Value, c, inner);
                n++;
            }
            return n;
        }

        private static IEnumerable<Vector3> Corners(Bounds b)
        {
            Vector3 mn = b.min, mx = b.max;
            yield return new Vector3(mn.x, mn.y, mn.z); yield return new Vector3(mx.x, mn.y, mn.z);
            yield return new Vector3(mn.x, mx.y, mn.z); yield return new Vector3(mx.x, mx.y, mn.z);
            yield return new Vector3(mn.x, mn.y, mx.z); yield return new Vector3(mx.x, mn.y, mx.z);
            yield return new Vector3(mn.x, mx.y, mx.z); yield return new Vector3(mx.x, mx.y, mx.z);
        }
    }
}
