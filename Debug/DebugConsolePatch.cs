using Chassis.Compat;
using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using Chassis.Seating;

namespace Chassis.Debugging
{
    /// <summary>
    /// Console commands under one word: <c>chassis &lt;subcommand&gt;</c>. <c>telemetry</c> and <c>zones</c> are there
    /// in every build, for authors of interiors; everything else is a DEBUG dev command. Console, not hotkeys, so
    /// every check can be scripted through the bridge.
    ///
    /// Both Console.SubmitCommand overloads are patched (string + List&lt;string&gt;): depending on the caller either
    /// one fires, and dispatch dedupes per frame and signature so a command never runs twice.
    /// </summary>
    internal static class DebugConsolePatch
    {
        internal const string Word = "chassis";

#if DEBUG
        internal const string Usage = "chassis help, chassis telemetry, chassis zones, chassis status, chassis drive 1 0";
#else
        internal const string Usage = "chassis help, chassis telemetry, chassis zones, chassis zones off";
#endif

        private static readonly List<string> _pending = new List<string>();

        internal static bool TryHandle(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return false;
            return Dispatch(raw.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries));
        }

        internal static bool TryHandle(GameStringList args)
        {
            if (args == null || args.Count == 0) return false;
            string[] parts = new string[args.Count];
            for (int i = 0; i < args.Count; i++) parts[i] = args[i];
            return Dispatch(parts);
        }

        private static int _lastFrame = -1;
        private static string _lastSig = "";

        private static bool Dispatch(string[] parts)
        {
            if (parts.Length == 0) return false;
            if (!string.Equals(parts[0], Word, StringComparison.OrdinalIgnoreCase)) return false;

            string sig = string.Join(" ", parts);
            int frame = Time.frameCount;
            if (frame == _lastFrame && sig == _lastSig) return true;
            _lastFrame = frame; _lastSig = sig;

            string sub = parts.Length > 1 ? parts[1].ToLower() : "help";
            try
            {
                switch (sub)
                {
                    case "help":
                        Say("telemetry [net id]           - instrument sources with validity, gauges and switches of your car or the nearest one");
                        Say("zones [off]                  - hit zones of the dash switches (green) and the reach (yellow rings)");
#if DEBUG
                        Say("aim <switch>                 - turn the first-person view to a switch of your car");
                        Say("click | scroll <n>           - click or turn the switch in view, as the mouse would");
                        Say("label                        - the text under the dot right now");
                        Say("outline                      - where the highlight copies of the switch in view sit");
                        Say("ctl <switch> [value]         - use a switch of your car through the API");
                        Say("ign [key|auto]               - ignition state; turn the key or press auto ignition as the player");
                        Say("gear [on|off|manual|auto|<n>]  - gears of your car or the nearest one; on/off gives its code a five-speed (this session)");
                        Say("cabin [open|close|put|take|mode own|trunk] - cabin light and glovebox of your car or the nearest one");
                        Say("coast [km/h] [s]             - hold your car at that speed along its facing (default 40 km/h, 5 s)");
                        Say("creator                      - finish an open character creator with the default looks (test clients)");
                        Say("notice                       - close the offense notice after an arrest");
                        Say("hints [format]               - vehicle key hints; a format with {0} relabels the arrow keys");
                        Say("status                       - seated bodies and pushers, view, key hints, current vehicle");
                        Say("showroom [tp|enter|hover|press <i>] [m] - showroom cars; tp to car i's door (m metres out, facing it), enter gets in, hover/press fire its prompt events");
                        Say("showroom ghost on|off        - draw the hidden display props over their cars (alignment check)");
                        Say("view [pitch] [yaw]           - first person on/off while seated (key V); a pitch (and yaw, + = right) turns it on looking that way");
                        Say("view sweep [step]            - logs which cockpit control the view lands on over a pitch and yaw grid (default 20 deg)");
                        Say("head [on|off]                - seated heads following the view (preference HeadFollowsView, this session); without an argument the look state");
                        Say("reach [on|off|hold <s>|use <switch>] - hand reaching for switches (preference HandReachesForSwitches, this session); hold keeps hands longer on a switch, use clicks one in any view");
                        Say("view start on|off            - start every seat in first person (preference StartInFirstPerson, this session)");
                        Say("bind [<name> key <KeyCode>|<name> button <path|none>|pad <control>] - indicator and first-person keys; pad presses a virtual gamepad control");
                        Say("exit                         - leave the vehicle (as the Interact key)");
                        Say("drive <fwd> <steer> [s]       - driver input for s seconds (default 3)");
                        Say("despawn car                  - remove the nearest car within 30 m");
                        Say("cam <dist> <yaw> <height>|off - orbit camera around your vehicle or the nearest seated body");
                        Say("cam hands|handl|handr <dist> <yaw> <height> - the same, aimed at both hands or one");
                        Say("grip [markers on|off] [wrap palm f1 f2 f3 t1 t2 t3 roll at] - steering wheel grip: colour markers, live angles");
                        Say("seatanim snap on|off|trace <n> - snap into the seated pose; log n animator frames per seating");
                        Say("feet                         - ankle axes of every seated body (side x near -1 = sole down)");
                        Say("profile list|show|save|reload|set <field> <values> [code] [seat] - seat profiles (see 'chassis profile')");
                        Say("target seat|patrol|near|gun|shoot|keep|list - shots into cars (see 'chassis target')");
                        Say("items status|press|scroll|slot|solids|aim - hotbar items while seated (see 'chassis items')");
                        Say("car [enter|honk|blink|arrow|lock|part|side|rain|assign|owners] - horn, indicators, lock, lids (see 'chassis car help')");
                        Say("checkpoint on|warp|park|state - a police checkpoint for the horn test (see 'chassis checkpoint help')");
                        Say("stop start|state - a police traffic stop on you (see 'chassis stop help')");
                        Say("tune [part|remove|set|clear|stats|demo] - paint, parts, lights and driving of a car (see 'chassis tune help')");
                        Say("interior on|off|rebuild      - base interior and tinted glass in the vanilla cars");
                        Say("mirror [on|off|look [left|right]|own on|off|level -1..3] - live mirrors of the car you sit in");
                        Say("interior fit on|off          - the kit gives way where it reaches out of the body (off = formula sizes)");
                        Say("interior cabinfit on|off     - the cabin light and the rear-view mirror move back under the roof (off = formula places)");
                        Say("interior shell               - write the shell the mirror search reads of the car you sit in to UserData/Chassis/shell-<code>.obj");
                        Say("interior probe [off]         - red cubes on kit corners outside the body of the car you sit in or the nearest");
                        Say("interior lift <m>            - lowest cushion top above the car's underside, fits the vanilla cars again");
                        Say("interior glass [r g b a] [smooth] [metal] [premul 0|1] [inside] - retint the glass live");
#endif
                        break;

                    case "telemetry":
                        Telemetry(parts);
                        break;

                    case "zones":
                        Say(Instruments.Cockpit.SetZones(!(parts.Length > 2 && parts[2].ToLowerInvariant() == "off")));
                        break;

#if DEBUG
                    case "aim":
                    {
                        var lv = Target(null);
                        if (lv == null || parts.Length < 3) { Say("aim: sit in a car and name a switch"); break; }
                        Instruments.Controls.Bound hit = null;
                        foreach (var b in Instruments.Controls.Of(lv))
                            if (string.Equals(b.P.Name, parts[2], StringComparison.OrdinalIgnoreCase)) hit = b;
                        if (hit == null) { Say("aim: no switch '" + parts[2] + "' bound on " + lv.vehicleCode); break; }
                        Say("aim: " + Seating.FirstPersonView.LookAt(hit.T.TransformPoint(hit.BoxCenter)));
                        break;
                    }
                    case "creator":
                    {
                        // A joining test client without saved looks starts in the character creator; finish it with the defaults.
#if IL2CPP
                        var cc = Singleton<Il2CppScheduleOne.CharacterCreator.CharacterCreator>.Instance;
#else
                        var cc = Singleton<ScheduleOne.CharacterCreator.CharacterCreator>.Instance;
#endif
                        if (cc == null || !cc.IsOpen) Say("creator: not open");
                        else { cc.Done(); Say("creator: done with the default looks"); }
                        break;
                    }
                    case "notice":
                    {
                        // The offense notice after an arrest holds the player until its Close button; tests close it here.
#if IL2CPP
                        var ns = Singleton<Il2CppScheduleOne.UI.ArrestNoticeScreen>.Instance;
#else
                        var ns = Singleton<ScheduleOne.UI.ArrestNoticeScreen>.Instance;
#endif
                        if (ns == null) Say("notice: no offense notice screen");
                        else { ns.Exit(); Say("notice: closed"); }
                        break;
                    }
                    case "coast":
                    {
                        // coast <km/h> [s]: holds the car at that speed along its facing, for the speedometer and the odometer.
                        var lv = Target(null);
                        if (lv == null) { Say("coast: no vehicle"); break; }
                        float kmh = F(parts, 2, 40f), sec = F(parts, 3, 5f);
                        MelonLoader.MelonCoroutines.Start(Coast(lv, kmh / 3.6f, sec));
                        Say("coast: " + Vehicles.Registry.Name(lv) + " held at " + kmh.ToString("0", CultureInfo.InvariantCulture) + " km/h for " + sec.ToString("0.#", CultureInfo.InvariantCulture) + " s");
                        break;
                    }
                    case "label":
                        Say("label: " + Instruments.Cockpit.LabelShown);
                        break;
                    case "click":
                    {
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        string done = Instruments.Cockpit.ClickHovered();
                        Say("click: " + done + " in " + sw.Elapsed.TotalMilliseconds.ToString("0.00", CultureInfo.InvariantCulture) + " ms");
                        break;
                    }
                    case "outline":
                    {
                        // The outline copies of the switch in view: where they sit against the switch and its parent.
                        var hb = Instruments.Cockpit.Hovered;
                        if (hb == null) { Say("outline: no switch in view"); break; }
                        Say("outline: '" + hb.P.Name + "' parent " + (hb.T.parent != null ? hb.T.parent.name : "none") + ", " + hb.Outline.Count + " copy(ies), switch scale " + hb.T.lossyScale.ToString("F3"));
                        for (int i = 0; i < hb.Outline.Count; i++)
                        {
                            var go = hb.Outline[i];
                            if (go == null) continue;
                            var mf = go.GetComponent<MeshFilter>();
                            Bounds mb = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : default;
                            Transform up = hb.T.parent != null ? hb.T.parent : hb.T;
                            Vector3 mn = up.InverseTransformPoint(go.transform.TransformPoint(mb.min)), mx = up.InverseTransformPoint(go.transform.TransformPoint(mb.max));
                            Vector3 smn = up.InverseTransformPoint(hb.T.TransformPoint(mb.min)), smx = up.InverseTransformPoint(hb.T.TransformPoint(mb.max));
                            Say("outline " + i + ": active " + go.activeInHierarchy + " local " + go.transform.localPosition.ToString("F4") + " scale " + go.transform.localScale.ToString("F3")
                                + ", copy " + mn.ToString("F4") + ".." + mx.ToString("F4") + ", switch " + smn.ToString("F4") + ".." + smx.ToString("F4") + " in the parent's space");
                        }
                        break;
                    }
                    case "scroll":
                        Say("scroll: " + Instruments.Cockpit.ScrollHovered(parts.Length > 2 && int.TryParse(parts[2], out int notches) ? notches : 1));
                        break;
                    case "ctl":
                    {
                        var lv = Target(null);
                        if (lv == null || parts.Length < 3) { Say("ctl: sit in a car and name a switch"); break; }
                        float? val = parts.Length > 3 ? F(parts, 3, 0f) : (float?)null;
                        Api.ChassisApi.UseControl(lv, parts[2], val);
                        Say("ctl: used '" + parts[2] + "'" + (val.HasValue ? " with " + val.Value.ToString(CultureInfo.InvariantCulture) : "") + ", value now " + Api.ChassisApi.ControlValue(lv, parts[2]).ToString("0.##", CultureInfo.InvariantCulture));
                        break;
                    }

                    case "ign":
                    {
                        // ign: state; ign key: the ignition key as the driver's key binding turns it; ign auto: a click on
                        // the auto ignition button. Both go through the host like a click.
                        var lv = Target(null);
                        if (lv == null) { Say("ign: no vehicle"); break; }
                        string act = parts.Length > 2 ? parts[2].ToLowerInvariant() : "";
                        if (act == "key") Vehicles.Ignition.KeyPressed(lv);
                        else if (act == "auto") Instruments.Controls.UseLocal(lv, Vehicles.Ignition.AutoName, Vehicles.Ignition.Auto(lv) ? 0f : 1f);
                        else if (act == "tag") { Say("ign tag: " + Interior.BaseInterior.DescribeKeyTag(lv)); break; }
                        Say("ign: " + Vehicles.Ignition.Describe(lv));
                        break;
                    }

                    case "cabin":
                    {
                        var lv = Target(null);
                        if (lv == null) { Say("cabin: no vehicle"); break; }
                        string act = parts.Length > 2 ? parts[2].ToLowerInvariant() : "";
                        if (act == "open") Say("cabin: " + Vehicles.Glovebox.Open(lv));
                        else if (act == "close") Say("cabin: " + Vehicles.Glovebox.Close());
                        else if (act == "put") Say("cabin: " + Vehicles.Glovebox.DebugPut(lv));
                        else if (act == "take") Say("cabin: " + Vehicles.Glovebox.DebugTake());
                        else if (act == "mode" && parts.Length > 3) Say("cabin: " + Vehicles.Glovebox.SetMode(parts[3].ToLowerInvariant() != "trunk"));
                        Say("cabin: " + Vehicles.Registry.Name(lv) + " - " + Vehicles.CabinLight.Describe(lv));
                        Say("cabin: " + Vehicles.Glovebox.Describe(lv));
                        break;
                    }

                    case "showroom":
                        {
                            // showroom [tp|enter <i>]: the display cars; tp stands at car i's door, enter also gets in.
                            string act = parts.Length > 2 ? parts[2].ToLower() : "";
                            if (act == "tp" || act == "enter")
                            {
                                int si = parts.Length > 3 && int.TryParse(parts[3], out int n) ? n : -1;
                                var car = Rideables.Showroom.CarAt(si, out string dn);
                                if (car == null) { Say("showroom " + act + ": no car at index " + si + (dn != null ? " (" + dn + ")" : "") + ", 0-" + (Rideables.Showroom.Count - 1)); break; }
                                // tp <i> [m]: stand m metres out from the driver's door, facing the car, so the
                                // interaction raycast hits it and the real hover prompt shows.
                                Vector3 door = car.GetExitPoint(0).position;
                                Vector3 outward = Vector3.ProjectOnPlane(door - car.transform.position, Vector3.up).normalized;
                                float back = parts.Length > 4 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float bm) ? bm : 0f;
                                PlayerSingleton<PlayerMovement>.Instance.Teleport(door + outward * back + Vector3.up * 0.1f, true);
                                if (act == "tp") PlayerSingleton<PlayerCamera>.Instance.LookAt(car.transform.position + Vector3.up * 1.1f, 0.3f);
                                if (act == "enter") car.EnterVehicle();
                                Say("showroom " + act + ": " + dn + " " + Vehicles.Registry.Name(car));
                                break;
                            }
                            if (act == "ghost") { Say(Rideables.Showroom.Ghost(parts.Length > 3 && parts[3] == "on")); break; }
                            if (act == "hover" || act == "press")
                            {
                                Say(Rideables.Showroom.Press(parts.Length > 3 && int.TryParse(parts[3], out int pi) ? pi : -1, act == "press"));
                                break;
                            }
                            Say(Rideables.Showroom.Describe());
                        }
                        break;

                    case "status":
                        Say(Seating.Occupants.Describe());
                        Say(Seating.FirstPersonView.Describe());
                        Say(Vehicles.KeyHints.Describe());
                        {
                            var lp = Player.Local;
                            var cur = lp != null && lp.CurrentVehicle != null ? lp.CurrentVehicle.GetComponent<LandVehicle>() : null;
                            if (cur != null) Say("vehicle " + cur.vehicleCode + " net " + Net.Ids.Of(cur) + " speed " + cur.Speed_Kmh.ToString("F1") + " km/h throttle " + cur.currentThrottle.ToString("F2") + " steer " + cur.CurrentSteerAngle.ToString("F0"));
                        }
                        break;
                    case "seatanim":
                        {
                            string what = parts.Length > 2 ? parts[2].ToLower() : "";
                            if (what == "snap" && parts.Length > 3)
                            {
                                Seating.SeatRig.DebugNoSnap = parts[3].ToLower() == "off";
                                Say("seatanim: snap into the seated pose " + (Seating.SeatRig.DebugNoSnap ? "off (vanilla transition)" : "on"));
                            }
                            else if (what == "trace" && parts.Length > 3 && int.TryParse(parts[3], out int frames))
                            {
                                Seating.SeatRig.DebugAnimFrames = frames;
                                Say("seatanim: logging " + frames + " animator frames of each new seating");
                            }
                            else Say("seatanim snap on|off | trace <frames>");
                        }
                        break;

                    case "feet":
                        {
                            int n = 0;
                            foreach (var rig in Seating.Occupants.All) { Say(rig.DescribeFeet()); n++; }
                            foreach (var rig in Seating.NpcRiders.All) { Say(rig.DescribeFeet()); n++; }
                            if (n == 0) Say("feet: nobody is seated");
                        }
                        break;
                    case "exit":
                        {
                            // The same call the Interact key makes in LandVehicle.Update.
                            var veh = Player.Local != null ? Player.Local.CurrentVehicle : null;
                            if (veh == null) { Say("exit: not in a vehicle"); break; }
                            var lv = veh.GetComponent<LandVehicle>();
                            if (lv == null) { Say("exit: current vehicle has no LandVehicle"); break; }
                            lv.ExitVehicle();
                            Say("exit: left net " + Net.Ids.Of(lv));
                        }
                        break;
                    case "crouch":
                        {
                            // crouch [on|off]: the crouch key, without the headroom check of PlayerMovement.TryToggleCrouch.
                            // crouch keep|fix: a seated body stays crouched as in vanilla, or sits upright.
                            if (parts.Length > 2 && (parts[2] == "keep" || parts[2] == "fix"))
                            {
                                Seating.SeatRig.DebugKeepCrouch = parts[2] == "keep";
                                Say("crouch: seated bodies " + (Seating.SeatRig.DebugKeepCrouch ? "stay crouched" : "sit upright"));
                                break;
                            }
                            var pm = PlayerSingleton<PlayerMovement>.Instance;
                            if (pm == null) { Say("crouch: no PlayerMovement"); break; }
                            bool on = parts.Length > 2 ? parts[2] != "off" : !pm.IsCrouched;
                            pm.SetCrouched(on);
                            Say("crouch: player crouched " + pm.IsCrouched + ", avatar crouched " + (Player.Local != null && Player.Local.Avatar != null && Player.Local.Avatar.Animation != null && Player.Local.Avatar.Animation.IsCrouched));
                        }
                        break;
                    case "cam":
                        Say(LookCam.Set(parts));
                        break;
                    case "grip":
                        Say(Seating.SeatRig.Tune(parts));
                        break;
                    case "drive":
                        {
                            // drive <forward> <steer> [seconds]: stands in for the driver's keys.
                            float f = parts.Length > 2 ? float.Parse(parts[2], CultureInfo.InvariantCulture) : 1f;
                            float st = parts.Length > 3 ? float.Parse(parts[3], CultureInfo.InvariantCulture) : 0f;
                            float sec = parts.Length > 4 ? float.Parse(parts[4], CultureInfo.InvariantCulture) : 3f;
                            Seating.DriveInput.DebugDrive = new Vector2(f, st);
                            Seating.DriveInput.DebugUntil = Time.time + sec;
                            Say("drive: forward " + f + " steer " + st + " for " + sec + " s");
                        }
                        break;
                    case "view":
                        if (parts.Length > 3 && parts[2] == "start")
                        {
                            // view start on|off: the StartInFirstPerson preference for this game session.
                            Seating.FirstPersonView.StartInFirstPerson = parts[3] == "on";
                            Say("view start: first person on entering " + (Seating.FirstPersonView.StartInFirstPerson ? "on" : "off"));
                            break;
                        }
                        if (parts.Length > 2 && parts[2] == "sweep")
                        {
                            Seating.FirstPersonView.Set(true, "console");
                            if (!Seating.FirstPersonView.Active) { Say("view sweep: first person did not turn on (sit in a car first)"); break; }
                            int step = Mathf.Clamp((int)F(parts, 3, 20f), 2, 30);
                            int cells = (60 / step + 1) * (120 / step + 1);
                            MelonLoader.MelonCoroutines.Start(HoverSweep(step));
                            Say("view sweep: started, " + cells + " cells in " + step + " deg steps");
                            break;
                        }
                        if (parts.Length > 2 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float vp))
                        {
                            Seating.FirstPersonView.Set(true, "console");
                            if (parts.Length > 3 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float vy))
                                Seating.FirstPersonView.Look(vp, vy);
                            else Seating.FirstPersonView.Look(vp);
                        }
                        else Seating.FirstPersonView.Set(!Seating.FirstPersonView.Active, "console");
                        Say(Seating.FirstPersonView.Describe());
                        break;
                    case "head":
                        if (parts.Length > 2 && (parts[2] == "on" || parts[2] == "off"))
                        {
                            Seating.HeadLook.Enabled = parts[2] == "on";
                            Core.Log.Msg("[Head] seated heads follow the view " + parts[2] + " (console, this session).");
                        }
                        Say(Seating.HeadLook.Describe());
                        break;
                    case "reach":
                    {
                        // reach [on|off] | hold <s> | use <switch>: the hand reach for switches; use clicks a switch as the mouse would, in any view.
                        string act = parts.Length > 2 ? parts[2].ToLowerInvariant() : "";
                        if (act == "on" || act == "off")
                        {
                            Seating.HandReach.Enabled = act == "on";
                            Core.Log.Msg("[Reach] hand reaches for switches " + act + " (console, this session).");
                        }
                        else if (act == "hold")
                        {
                            Seating.SeatRig.DebugHold = Mathf.Max(0f, F(parts, 3, 0f));
                            Say("reach: hands stay " + Seating.SeatRig.DebugHold.ToString("0.##", CultureInfo.InvariantCulture) + " s longer on a switch");
                        }
                        else if (act == "use")
                        {
                            var lv = Target(null);
                            if (lv == null || parts.Length < 4) { Say("reach use: sit in a car and name a switch"); break; }
                            Instruments.Controls.Bound hit = null;
                            foreach (var b in Instruments.Controls.Of(lv))
                                if (string.Equals(b.P.Name, parts[3], StringComparison.OrdinalIgnoreCase)) hit = b;
                            if (hit == null) { Say("reach use: no switch '" + parts[3] + "' bound on " + lv.vehicleCode); break; }
                            Instruments.Controls.Click(hit);
                            Say("reach use: clicked '" + hit.P.Name + "'");
                        }
                        Say(Seating.HandReach.Describe());
                        break;
                    }
                    case "gear":
                    {
                        var lv = Target(null);
                        string act = parts.Length > 2 ? parts[2].ToLowerInvariant() : "";
                        if (lv != null && (act == "on" || act == "off")) Api.ChassisApi.SetTransmission(Api.ChassisApi.CodeOf(lv), act == "on" ? new Api.TransmissionProfile() : null);
                        else if (act == "manual" || act == "auto") Say("gear " + act + ": " + Api.ChassisApi.SetManual(lv, act == "manual"));
                        else if (int.TryParse(act, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) Say("gear " + n + ": " + Api.ChassisApi.ShiftTo(lv, n));
                        Say(Vehicles.Transmission.Describe(lv));
                        break;
                    }
                    case "hints":
                        // hints [arrow format]: the current key hints; a format ({0} = arrow glyph) relabels the arrow keys.
                        if (parts.Length > 2)
                        {
                            Vehicles.KeyHints.ArrowFormat = string.Join(" ", parts, 2, parts.Length - 2);
                            Vehicles.KeyHints.Rebuild();
                        }
                        Say(Vehicles.KeyHints.Describe() + ", arrows '" + Vehicles.KeyHints.ArrowFormat + "'");
                        break;
                    case "bind":
                        // bind | bind <name> key <KeyCode> | bind <name> button <path|none> | bind pad <control>
                        if (parts.Length > 3 && parts[2].ToLower() == "pad") Say(Vehicles.Bindings.Pad(parts[3]));
                        else if (parts.Length > 4)
                        {
                            var b = Vehicles.Bindings.Find(parts[2]);
                            Say(b == null ? "bind: no binding '" + parts[2] + "' (IndicatorLeft, IndicatorRight, FirstPerson)" : Vehicles.Bindings.Set(b, parts[3].ToLower(), parts[4]));
                        }
                        else Say(Vehicles.Bindings.Describe());
                        break;
                    case "profile":
                        ProfileCommands.Run(parts);
                        break;

                    case "car":
                        VehicleCommands.Run(parts);
                        break;

                    case "checkpoint":
                        CheckpointCommands.Run(parts);
                        break;

                    case "stop":
                        StopCommands.Run(parts);
                        break;

                    case "items":
                        ItemCommands.Run(parts);
                        break;

                    case "target":
                        TargetCommands.Run(parts);
                        break;

                    case "tune":
                        TuneCommands.Run(parts);
                        break;

                    case "mirror":
                    {
                        // mirror [on|off|look [left|right]|own on|off|level n|mode n]: the live mirrors of the car you sit in.
                        string op = parts.Length > 2 ? parts[2].ToLowerInvariant() : "";
                        if (op == "on") Interior.Mirrors.Enabled = true;
                        else if (op == "off") Interior.Mirrors.Enabled = false;
                        else if (op == "look")
                        {
                            string which = parts.Length > 3 ? parts[3].ToLowerInvariant() : "rear";
                            var c = Interior.Mirrors.GlassCentre(which);
                            Say(c.HasValue ? Seating.FirstPersonView.LookAt(c.Value) : "no " + which + " mirror in this car");
                        }
                        else if (op == "own" && parts.Length > 3) Interior.Mirrors.SetShowOwnCar(parts[3] == "on" || parts[3] == "1");
                        else if (op == "level" && parts.Length > 3 && int.TryParse(parts[3], out int ml)) Tune.Reflections.Set(ml);
                        else if (op == "mode" && parts.Length > 3 && int.TryParse(parts[3], out int mm)) Tune.MirrorMode.Set(mm);
                        else if (op != "" && op != "info") Say("mirror [on|off|look [left|right]|own on|off|level -1..3|mode 0-3]");
                        Say(Interior.Mirrors.Describe());
                        break;
                    }

                    case "interior":
                    {
                        string op = parts.Length > 2 ? parts[2].ToLowerInvariant() : "";
                        if (op == "on") { Interior.BaseInterior.Enabled = true; Say("interior on - vanilla cars get the base interior within a second"); }
                        else if (op == "off") { Interior.BaseInterior.Enabled = false; Say("interior off, " + Interior.BaseInterior.RemoveAll() + " removed"); }
                        else if (op == "lift" && parts.Length > 3)
                        {
                            Interior.BaseInterior.CushionAboveUnderside = float.Parse(parts[3], System.Globalization.CultureInfo.InvariantCulture);
                            Say("interior lift: cushions at least " + Interior.BaseInterior.CushionAboveUnderside + " m above the underside, " + Interior.BaseInterior.Refit() + " code(s) fitted again");
                        }
                        else if (op == "fit" && parts.Length > 3)
                        {
                            Interior.BaseInterior.FitToShell = parts[3] != "off";
                            int n = Interior.BaseInterior.RemoveAll();
                            Say("interior fit " + (Interior.BaseInterior.FitToShell ? "on" : "off") + ": " + n + " removed, " + Interior.BaseInterior.Refit() + " code(s) fitted again");
                        }
                        else if (op == "cabinfit" && parts.Length > 3)
                        {
                            Interior.BaseInterior.FitCabinParts = parts[3] != "off";
                            int n = Interior.BaseInterior.RemoveAll();
                            Say("interior cabinfit " + (Interior.BaseInterior.FitCabinParts ? "on" : "off") + ": " + n + " removed, " + Interior.BaseInterior.Refit() + " code(s) fitted again");
                        }
                        else if (op == "floorshadow" && parts.Length > 3)
                        {
                            Interior.BaseInterior.FloorCasts = parts[3] != "off";
                            int n = Interior.BaseInterior.RemoveAll();
                            Say("interior floorshadow " + (Interior.BaseInterior.FloorCasts ? "on" : "off") + ": " + n + " removed, rebuilding");
                        }
                        else if (op == "shell")
                        {
                            // shell: writes the body shell of the car the player sits in to UserData/Chassis/shell-<code>.obj.
                            var lp = Player.Local;
                            LandVehicle car = lp != null && lp.CurrentVehicle != null ? lp.CurrentVehicle.GetComponent<LandVehicle>() : null;
                            Say("interior shell: " + Interior.BaseInterior.WriteShell(car));
                        }
                        else if (op == "probe")
                        {
                            // probe [off]: the car the player sits in, else the nearest one within 30 m.
                            var lp = Player.Local;
                            LandVehicle car = lp != null && lp.CurrentVehicle != null ? lp.CurrentVehicle.GetComponent<LandVehicle>() : null;
                            if (car == null && lp != null)
                            {
                                float best = 30f;
                                foreach (var v in UnityEngine.Object.FindObjectsOfType<LandVehicle>())
                                {
                                    float dist = Vector3.Distance(v.transform.position, lp.transform.position);
                                    if (dist < best) { best = dist; car = v; }
                                }
                            }
                            Say("interior probe: " + Interior.BaseInterior.Probe(car, !(parts.Length > 3 && parts[3] == "off")));
                        }
                        else if (op == "rebuild") { int n = Interior.BaseInterior.RemoveAll(); Interior.BaseInterior.Reset(); Say("interior: " + n + " removed, rebuilding from the current profiles"); }
                        else if (op == "glassdepth" && parts.Length > 3)
                        {
                            Interior.BaseInterior.GlassDepth = int.Parse(parts[3]);
                            int n = Interior.BaseInterior.Retint(null, Interior.BaseInterior.GlassSmoothness, Interior.BaseInterior.GlassMetallic, Interior.BaseInterior.GlassPremultiply, Interior.BaseInterior.GlassInside);
                            Say("interior glassdepth " + Interior.BaseInterior.GlassDepth + ": " + n + " material(s)");
                        }
                        else if (op == "glass")
                        {
                            // glass [r g b a] [smoothness] [metallic]: retints every tinted window already made.
                            var ci = System.Globalization.CultureInfo.InvariantCulture;
                            Color? tint = null;
                            float sm = Interior.BaseInterior.GlassSmoothness, me = Interior.BaseInterior.GlassMetallic;
                            if (parts.Length >= 7) tint = new Color(float.Parse(parts[3], ci), float.Parse(parts[4], ci), float.Parse(parts[5], ci), float.Parse(parts[6], ci));
                            if (parts.Length >= 8) sm = float.Parse(parts[7], ci);
                            if (parts.Length >= 9) me = float.Parse(parts[8], ci);
                            bool pre = parts.Length >= 10 ? parts[9] != "0" : Interior.BaseInterior.GlassPremultiply;
                            float inn = parts.Length >= 11 ? float.Parse(parts[10], ci) : Interior.BaseInterior.GlassInside;
                            int n = Interior.BaseInterior.Retint(tint, sm, me, pre, inn);
                            Say("interior glass: " + n + " material(s), tint " + (tint.HasValue ? tint.Value.ToString() : "kept") + ", smoothness " + sm + ", metallic " + me + ", premultiply " + pre + ", inside " + inn);
                        }
                        else Say(Interior.BaseInterior.Describe() + " - use on|off|rebuild|glass [r g b a] [smooth] [metal]");
                        break;
                    }

                    case "despawn":
                    {
                        // despawn car: the nearest car within 30 m, so test runs do not pile cars up at one spot.
                        if (parts.Length < 3 || parts[2].ToLower() != "car") { Say("despawn: use 'despawn car'"); break; }
                        var car = Target(null);
                        if (car == null) { Say("despawn car: no car within 30 m"); break; }
                        Say("despawning " + Vehicles.Registry.Name(car));
                        Compat.Interop.Despawn(car.gameObject);
                        break;
                    }

                    case "lights":
                        // Lamp meshes of a car (VehicleLights) and every renderer with its materials, in the car's root space.
                        Lights(Target(parts.Length > 2 ? parts[2] : null));
                        break;
#endif
                    default:
                        Say("unknown subcommand '" + sub + "', try 'chassis help'");
                        break;
                }
            }
            catch (Exception e)
            {
                Core.Log.Error("[Console] '" + sig + "' failed: " + e);
                Say("failed: " + e.Message);
            }
            return true;
        }

        /// <summary>The car the local player sits in; else the one with that net id; else the nearest within 30 m.</summary>
        internal static LandVehicle Target(string id)
        {
            if (!string.IsNullOrEmpty(id))
            {
                if (!int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) { Say("not a net id: '" + id + "'"); return null; }
                return Net.Ids.Find<LandVehicle>(n);
            }
            var lp = Player.Local;
            if (lp == null) return null;
            if (lp.CurrentVehicle != null)
            {
                var cur = lp.CurrentVehicle.GetComponent<LandVehicle>();
                if (cur != null) return cur;
            }
            LandVehicle best = null; float bd = 30f;
            foreach (var v in UnityEngine.Object.FindObjectsOfType<LandVehicle>())
            {
                float d = Vector3.Distance(v.transform.position, lp.transform.position);
                if (d < bd) { bd = d; best = v; }
            }
            return best;
        }

        private static void Telemetry(string[] p)
        {
            var v = Target(p.Length > 2 ? p[2] : null);
            if (v == null) { Say("telemetry: no vehicle (sit in one, stand within 30 m, or give a net id)"); return; }
            Say("telemetry of " + Vehicles.Registry.Name(v) + ", units " + (Instruments.Sources.Mph ? "mph" : "km/h")
                + (Api.ChassisApi.Get(v.vehicleCode) == null ? ", no Chassis profile" : ""));
            foreach (var d in Instruments.Sources.All)
            {
                var r = Instruments.Sources.Read(v, d.Name);
                Say("  " + d.Name.PadRight(16) + (r.Valid ? r.Value.ToString("0.###", CultureInfo.InvariantCulture) : "invalid").PadRight(9) + d.Unit + (d.Custom ? " (mod)" : ""));
            }
            foreach (var line in Instruments.Gauges.Describe(v)) Say(line);
            foreach (var line in Instruments.Controls.Describe(v)) Say(line);
        }

#if DEBUG
        private static void Lights(LandVehicle v)
        {
            if (v == null) { Say("lights: no vehicle (sit in one, stand within 30 m, or give a net id)"); return; }
            Transform root = v.transform;
            Say("lights of " + Vehicles.Registry.Name(v));
            var vl = v.GetComponent<VehicleLights>();
            if (vl == null) Say("  no VehicleLights");
            else
            {
                LightGroup("head", vl.headLightMeshes, root);
                LightGroup("brake", vl.brakeLightMeshes, root);
                LightGroup("reverse", vl.reverseLightMeshes, root);
            }
            foreach (var line in Vehicles.VanillaLamps.Describe(v)) Say(line);
            foreach (var r in v.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                var names = new List<string>();
                foreach (var m in mats)
                {
                    if (m == null) { names.Add("null"); continue; }
                    Texture t = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                    names.Add(m.name + (t != null ? "[" + t.name + " " + t.width + "x" + t.height + "]" : ""));
                }
                Say("  r " + r.name + " on=" + r.enabled + " " + RootBounds(r, root) + " mats " + string.Join(", ", names));
            }
        }

        private static void LightGroup(string what, MeshRenderer[] rs, Transform root)
        {
            if (rs == null) { Say("  " + what + ": none"); return; }
            foreach (var r in rs)
                if (r != null) Say("  " + what + " " + r.name + " " + RootBounds(r, root) + " mat " + (r.sharedMaterial != null ? r.sharedMaterial.name : "null"));
        }

        /// <summary>The mesh bounds of a renderer, as min .. max in the root's space.</summary>
        private static string RootBounds(Renderer r, Transform root)
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return "(no mesh)";
            Bounds b = mf.sharedMesh.bounds;
            Matrix4x4 m = root.worldToLocalMatrix * r.transform.localToWorldMatrix;
            Vector3 min = Vector3.one * float.MaxValue, max = Vector3.one * float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = m.MultiplyPoint3x4(c);
                min = Vector3.Min(min, p); max = Vector3.Max(max, p);
            }
            return min.ToString("F2") + " .. " + max.ToString("F2");
        }

        private static System.Collections.IEnumerator Coast(LandVehicle lv, float metresPerSecond, float seconds)
        {
            float until = Time.time + seconds;
            Vector3 start = lv.transform.position;
            while (lv != null && Time.time < until)
            {
                var rb = lv.GetComponent<Rigidbody>();
                if (rb == null) { Core.Log.Warning("[Console] coast stopped: the vehicle has no Rigidbody."); yield break; }
                Vector3 v = lv.transform.forward * metresPerSecond;
                rb.velocity = new Vector3(v.x, rb.velocity.y, v.z);
                yield return null;
            }
            if (lv == null) { Core.Log.Warning("[Console] coast ended: the vehicle is gone."); yield break; }
            Core.Log.Msg("[Console] coast ended after " + Vector3.Distance(start, lv.transform.position).ToString("F1", CultureInfo.InvariantCulture) + " m.");
        }

        /// <summary>
        /// Walks the first-person view over a pitch and yaw grid and logs, per cell, which cockpit control the view
        /// lands on: how much of the normal view a click would give to a switch instead of the item in the hand.
        /// </summary>
        private static System.Collections.IEnumerator HoverSweep(int step)
        {
            var pitches = new List<int>();
            for (int v = -10; v <= 50; v += step) pitches.Add(v);
            var yaws = new List<int>();
            for (int v = -60; v <= 60; v += step) yaws.Add(v);
            var letters = new Dictionary<string, char>();
            var rows = new List<string>();
            int hits = 0;
            foreach (int p in pitches)
            {
                var row = new System.Text.StringBuilder();
                foreach (int y in yaws)
                {
                    if (!Seating.FirstPersonView.Active) { Core.Log.Warning("[Console] view sweep stopped: first person is off."); yield break; }
                    Seating.FirstPersonView.Look(p, y);
                    // The camera takes the new look next frame, the aim one frame after it.
                    yield return null; yield return null; yield return null;
                    var b = Instruments.Cockpit.Hovered;
                    char c = '.';
                    if (b != null)
                    {
                        string name = b.P.Name ?? "?";
                        if (!letters.TryGetValue(name, out c)) { c = (char)('A' + letters.Count); letters[name] = c; }
                        hits++;
                    }
                    row.Append(' ').Append(c);
                }
                rows.Add("[Console] view sweep pitch " + p.ToString().PadLeft(3) + " |" + row);
            }
            Seating.FirstPersonView.Look(0f, 0f);
            Core.Log.Msg("[Console] view sweep: " + hits + " of " + (pitches.Count * yaws.Count) + " cells on a control, pitch -10.." + pitches[pitches.Count - 1]
                + " and yaw -60.." + yaws[yaws.Count - 1] + " in " + step + "s.");
            foreach (var r in rows) Core.Log.Msg(r);
            foreach (var kv in letters) Core.Log.Msg("[Console] view sweep   " + kv.Value + " = " + kv.Key);
        }

        private static float F(string[] p, int i, float fallback)
        {
            if (p.Length <= i) return fallback;
            if (float.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) return v;
            Say("not a number: '" + p[i] + "', kept " + fallback.ToString(CultureInfo.InvariantCulture));
            return fallback;
        }
#endif

        internal static void Say(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            Core.Log.Msg(line);
            _pending.Add("[Chassis] " + line);
        }

        internal static void FlushToConsole()
        {
            if (_pending.Count == 0) return;
            for (int i = 0; i < _pending.Count; i++)
            {
                try { GameConsole.Log(_pending[i]); }
                catch (Exception e) { Core.Log.Warning("[Console] could not echo into the game console: " + e.Message); }
            }
            _pending.Clear();
        }
    }

    [HarmonyPatch(typeof(GameConsole), nameof(GameConsole.SubmitCommand), new Type[] { typeof(string) })]
    internal static class Chassis_Console_SubmitCommand_String_Patch
    {
        private static bool Prefix(string args)
        {
            try { return !DebugConsolePatch.TryHandle(args); }
            catch (Exception e) { Core.Log.Error("[Console] dispatch failed: " + e); return true; }
        }
    }

    [HarmonyPatch(typeof(GameConsole), nameof(GameConsole.SubmitCommand), new Type[] { typeof(GameStringList) })]
    internal static class Chassis_Console_SubmitCommand_List_Patch
    {
        private static bool Prefix(GameStringList args)
        {
            try { return !DebugConsolePatch.TryHandle(args); }
            catch (Exception e) { Core.Log.Error("[Console] dispatch failed: " + e); return true; }
        }
    }
}
