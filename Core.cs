using MelonLoader;

[assembly: MelonInfo(typeof(Chassis.Core), "Chassis", DooDesch.ModVersion.Current, "DooDesch", "https://github.com/DooDesch-Mods/ScheduleOne-Chassis")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace Chassis
{
    /// <summary>
    /// MelonLoader entry point for Chassis - the vehicle framework: visible occupants with their hands on the wheel,
    /// first-person cabins and new rideables, for vanilla vehicles and for mods that bring their own.
    /// </summary>
    public sealed class Core : MelonMod
    {
        public static Core Instance { get; private set; }
        public static MelonLogger.Instance Log { get; private set; }

        private bool _inWorld;

        public override void OnInitializeMelon()
        {
            Instance = this;
            Log = LoggerInstance;

            // No PatchAll here: MelonLoader applies the [HarmonyPatch] classes of a MelonMod itself, and a second
            // PatchAll runs every prefix and postfix twice per call.
            int patched = 0;
            foreach (var _ in HarmonyInstance.GetPatchedMethods()) patched++;
            Log.Msg("[Core] Harmony patches applied by MelonLoader on " + patched + " method(s).");
            Net.ChassisNet.Apply(HarmonyInstance);
            Net.ChassisSync.Init();
            Tune.RepaintPatch.Apply(HarmonyInstance);
            Seating.NpcRiders.ApplyUmbrellaPatch(HarmonyInstance);
            Seating.HandItems.ApplyInputPatches(HarmonyInstance);
            Interior.BaseInterior.LoadSetting();
            Instruments.Sources.LoadSetting();
            Vehicles.Steering.LoadSetting();
            Seating.FirstPersonView.LoadSetting();
            Seating.HeadLook.LoadSetting();
            Seating.HandReach.LoadSetting();
            Tune.Reflections.LoadSetting();
            Interior.Mirrors.LoadSetting();
            Tune.MirrorMode.LoadSetting();
            Vehicles.Glovebox.LoadSetting();
            Vehicles.Bindings.Load();
            // A profile edited in place: gauges and switches look up their transforms again.
            Api.ChassisApi.Changed += code => { Instruments.Gauges.ForgetAll(); Instruments.Controls.ForgetAll(); Vehicles.Transmission.Changed(code); };

#if DEBUG
            Log.Msg("Chassis (DEBUG) loaded. Type 'chassis help' in the console.");
#else
            Log.Msg("Chassis loaded.");
#endif
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            _inWorld = sceneName == "Main";
            if (!_inWorld) ResetWorld();
        }

        public override void OnSceneWasUnloaded(int buildIndex, string sceneName)
        {
            _inWorld = false;
            ResetWorld();
        }

        private static void ResetWorld()
        {
            Seating.FirstPersonView.Reset();
            Seating.HandItems.Reset();
            Seating.Occupants.Reset();
            Seating.HeadLook.Reset();
            Seating.HandReach.Reset();
            Rideables.Showroom.Reset();
            Vehicles.Registry.Reset();
            Vehicles.Fleet.Reset();
            Net.Peers.Reset();
            Vehicles.Indicators.Reset();
            Vehicles.KeyHints.Reset();
            Vehicles.Parts.Reset();
            Vehicles.AutoLights.Reset();
            Vehicles.CabinLight.Reset();
            Vehicles.Glovebox.Reset();
            Interior.BaseInterior.Reset();
            Interior.Mirrors.Reset();
            Seating.NpcRiders.Reset();
            Seating.SeatedTargets.Reset();
            Instruments.Store.Reset();
            Instruments.Odometer.Reset();
            Instruments.Pedals.Reset();
            Instruments.Sources.Reset();
            Instruments.Gauges.Reset();
            Instruments.Controls.Reset();
            Vehicles.Ignition.Reset();
            Vehicles.Transmission.Reset();
            Instruments.Cockpit.Reset();
            Instruments.Watch.Reset();
            Tune.State.Reset();
            Tune.Apply.Reset();
        }

        public override void OnFixedUpdate()
        {
            if (!_inWorld) return;
            Guard("held item colliders", Seating.HandItems.FixedTick);
        }

        public override void OnLateUpdate()
        {
            if (!_inWorld) return;
            Guard("parts", Vehicles.Parts.LateTick);
            Guard("grips", Seating.SeatRig.LateTick);
            Guard("item input", Seating.HandItems.LateTick);
            Guard("mirrors", Interior.Mirrors.LateTick);
#if DEBUG
            Guard("look cam", Debugging.LookCam.LateTick);
#endif
        }

        public override void OnUpdate()
        {
            if (!_inWorld) return;
            Guard("vehicles", Vehicles.Registry.Tick);
            Guard("interior", Interior.BaseInterior.Tick);
            Guard("npc riders", Seating.NpcRiders.Tick);
            Guard("seated targets", Seating.SeatedTargets.Tick);
            Guard("owners", Vehicles.Fleet.Tick);
            Guard("co-op peers", Net.Peers.Tick);
            Guard("horn", Vehicles.Horn.Tick);
            Guard("checkpoint horn", Vehicles.CheckpointHorn.Tick);
            Guard("indicators", Vehicles.Indicators.Tick);
            Guard("ignition", Vehicles.Ignition.Tick);
            Guard("gears", Vehicles.Transmission.Tick);
            Guard("auto lights", Vehicles.AutoLights.Tick);
            Guard("cabin light", Vehicles.CabinLight.Tick);
            Guard("glovebox", Vehicles.Glovebox.Tick);
            Guard("showroom", Rideables.Showroom.Tick);
            Guard("view", Seating.FirstPersonView.Tick);
            Guard("head look", Seating.HeadLook.Tick);
            Guard("hand items", Seating.HandItems.Tick);
            Guard("key hints", Vehicles.KeyHints.Tick);
            Guard("pedals", Instruments.Pedals.Tick);
            Guard("odometer", Instruments.Odometer.Tick);
            Guard("gauges", Instruments.Gauges.Tick);
            Guard("hand reach", Seating.HandReach.Tick);
            Guard("switches", Instruments.Controls.Tick);
            Guard("cockpit", Instruments.Cockpit.Tick);
            Guard("driving events", Instruments.Watch.Tick);
            Guard("tuning state", Tune.State.Tick);
            Guard("tuning", Tune.Apply.Tick);
            Guard("sweep", Seating.Occupants.Sweep);
            Debugging.ConsoleRegistration.EnsureRegistered();
            Debugging.DebugConsolePatch.FlushToConsole();
        }

        /// <summary>One failing subsystem logs its error and the others still run this frame.</summary>
        private static readonly System.Collections.Generic.Dictionary<string, float> _lastError = new System.Collections.Generic.Dictionary<string, float>();
        private static readonly System.Collections.Generic.Dictionary<string, int> _muted = new System.Collections.Generic.Dictionary<string, int>();

#if SNITCH
        // One Snitch section per subsystem ("Chassis.cabin light"), so the profiler shows which tick costs the frame.
        private static readonly System.Collections.Generic.Dictionary<string, string> _labels = new System.Collections.Generic.Dictionary<string, string>();
#endif

        private static void Guard(string what, System.Action a)
        {
#if SNITCH
            if (!_labels.TryGetValue(what, out string label)) _labels[what] = label = "Chassis." + what;
            using (global::Snitch.Api.Profiler.Sample(label))
#endif
            try { a(); }
            catch (System.Exception e)
            {
                // At most one log per subsystem per 5 s, so a broken frame loop does not flood the log.
                if (_lastError.TryGetValue(what, out float t) && UnityEngine.Time.time - t < 5f)
                {
                    _muted.TryGetValue(what, out int n); _muted[what] = n + 1;
                    return;
                }
                _lastError[what] = UnityEngine.Time.time;
                _muted.TryGetValue(what, out int muted); _muted[what] = 0;
                Log.Error("[Core] " + what + " failed this frame" + (muted > 0 ? " (and " + muted + " more time(s) in the last 5 s)" : "") + ": " + e);
            }
        }
    }
}
