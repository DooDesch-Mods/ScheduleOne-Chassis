using System;
using System.Collections.Generic;
using HarmonyLib;

namespace Chassis.Seating
{
    /// <summary>
    /// First-person view from a Chassis seat, toggled with V. The camera sits at the seat profile's eye point and
    /// the mouse looks around; the seated body stays visible below it. Only this peer's copy of the head is hidden
    /// (vanilla DisableHead scales the neck away, face parts shadow-only), so the camera does not look out of the inside of the head.
    ///
    /// VehicleCamera owns the camera while the player sits in a vehicle, so the view is written in a postfix to
    /// VehicleCamera.LateUpdate: same frame, after the chase camera, nothing later moves it again.
    /// </summary>
    [HarmonyPatch(typeof(VehicleCamera), "LateUpdate")]
    internal static class FirstPersonView
    {
        internal static KeyCode Key => Vehicles.Bindings.FirstPerson.Key;
        private const float MaxYaw = 135f, MinPitch = -70f, MaxPitch = 60f, NearClip = 0.03f;

        internal static bool Active { get; private set; }

        private static float _yaw, _pitch;
        /// <summary>Degrees the player looks away from straight ahead.</summary>
        internal static float LookOff => Quaternion.Angle(Quaternion.identity, Quaternion.Euler(_pitch, _yaw, 0f));
        private static float _savedNearClip = -1f;
        private static Transform _head;
        private static AvatarEffects _effects;
        private static bool _disableHeadBefore;
        private static readonly List<KeyValuePair<Renderer, UnityEngine.Rendering.ShadowCastingMode>> _hidden = new List<KeyValuePair<Renderer, UnityEngine.Rendering.ShadowCastingMode>>();
        private static bool _announced, _aimFailed;

        /// <summary>Preference StartInFirstPerson: every seat starts in first person.</summary>
        internal static bool StartInFirstPerson;

        // The view the local player had when they last left a seat; a new seat starts in it when StartInFirstPerson is
        // off. Kept for the whole game session, also across save loads.
        private static bool _lastWasFirstPerson;
        // Set when the local player took a seat; the next Tick applies the start view, once the rig is in place.
        private static bool _pendingStart;

        internal static void LoadSetting()
        {
            try
            {
                var cat = MelonLoader.MelonPreferences.CreateCategory("Chassis");
                var entry = cat.CreateEntry("StartInFirstPerson", false, L10n.T("Start in first person"),
                    L10n.T("Entering a vehicle starts in first person. Off: the view you had when you last left a vehicle."));
                StartInFirstPerson = entry.Value;
                Core.Log.Msg("[View] start in first person " + (StartInFirstPerson ? "on" : "off") + " (preference StartInFirstPerson).");
            }
            catch (Exception e)
            {
                StartInFirstPerson = false;
                Core.Log.Warning("[View] reading the StartInFirstPerson preference failed - seats start in the last view: " + e.Message);
            }
        }

        /// <summary>The local player took a seat.</summary>
        internal static void Entered() => _pendingStart = true;

        /// <summary>The local player leaves a seat: remember the view for the next one.</summary>
        internal static void Leaving()
        {
            _pendingStart = false;
            _lastWasFirstPerson = Active;
        }

        internal static void Tick()
        {
            var rig = Occupants.Of(Player.Local);
            if (Active && (rig == null || rig.IsPusher)) { Set(false, "not seated"); return; }
            if (_pendingStart && rig != null)
            {
                _pendingStart = false;
                if (!rig.IsPusher && !Active && (StartInFirstPerson || _lastWasFirstPerson))
                    Set(true, StartInFirstPerson ? "start in first person" : "first person was the last view");
            }
            if (rig == null || rig.IsPusher || GameInput.IsTyping) return;
            if (Vehicles.Bindings.FirstPerson.Down()) Set(!Active, Vehicles.Bindings.FirstPerson + " pressed");
        }

        internal static void Reset()
        {
            _pendingStart = false;
            if (Active) Set(false, "world unloaded");
        }

        internal static void Set(bool on, string why)
        {
            if (on == Active) return;
            var rig = Occupants.Of(Player.Local);
            if (on && rig == null) { Core.Log.Warning("[View] first person asked without a seat (" + why + ")."); return; }
            Active = on;
            _yaw = 0f; _pitch = 0f; _announced = false;
            var cam = PlayerSingleton<PlayerCamera>.InstanceExists ? PlayerSingleton<PlayerCamera>.Instance.Camera : null;
            if (cam != null)
            {
                if (on) { _savedNearClip = cam.nearClipPlane; cam.nearClipPlane = Mathf.Min(cam.nearClipPlane, NearClip); }
                else if (_savedNearClip > 0f) cam.nearClipPlane = _savedNearClip;
            }
            else Core.Log.Warning("[View] no player camera - the near clip plane stays as it is.");

            if (on) HideHead(rig);
            else ShowHead();
            Core.Log.Msg("[View] first person " + (on ? "on" : "off") + " (" + why + ").");
            Api.ChassisApi.RaiseFirstPerson(on);
        }

        private static void HideHead(SeatRig rig)
        {
            // AvatarEffects.Update writes the head bone's scale every frame; its DisableHead flag scales the neck to
            // zero instead and is this peer's own field, so other players still see the head.
            _effects = rig.Avatar.Effects;
            if (_effects != null) { _disableHeadBefore = _effects.DisableHead; _effects.DisableHead = true; }
            else Core.Log.Warning("[View] avatar has no AvatarEffects - the camera may look out of the head.");
            _head = rig.Head;
            // Glasses, eyes and other face parts are not children of the head bone; they cast only their shadow.
            Vector3 eyes = _head != null ? _head.position : rig.Frame.TransformPoint(rig.Profile.Eyes);
            foreach (var r in rig.Avatar.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                Bounds b = r.bounds;
                if (Vector3.Distance(b.center, eyes) > 0.25f || b.extents.magnitude > 0.35f) continue;
                _hidden.Add(new KeyValuePair<Renderer, UnityEngine.Rendering.ShadowCastingMode>(r, r.shadowCastingMode));
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
            Core.Log.Msg("[View] head hidden locally: neck " + (_effects != null ? "scaled away" : "kept") + ", " + _hidden.Count + " face part(s) shadow-only.");
        }

        private static void ShowHead()
        {
            if (_effects != null) _effects.DisableHead = _disableHeadBefore;
            _effects = null;
            _head = null;
            foreach (var kv in _hidden) if (kv.Key != null) kv.Key.shadowCastingMode = kv.Value;
            _hidden.Clear();
        }

        private static void Postfix(VehicleCamera __instance)
        {
            if (!Active) return;
            try
            {
                var rig = Occupants.Of(Player.Local);
                if (rig == null || __instance.vehicle == null || __instance.vehicle.transform != rig.Vehicle) return;
                var lv = __instance.vehicle;
                if (lv.State != null && lv.State.IsAcceptingInput)
                {
                    float sens = Singleton<Settings>.InstanceExists ? Singleton<Settings>.Instance.LookSensitivity : 1f;
                    Vector2 mouse = GameInput.MouseDelta;
                    _yaw = Mathf.Clamp(_yaw + mouse.x * 0.6f * sens, -MaxYaw, MaxYaw);
                    _pitch = Mathf.Clamp(_pitch - mouse.y * 0.6f * sens, MinPitch, MaxPitch);
                }
                var pc = PlayerSingleton<PlayerCamera>.Instance;
                Transform cam = pc.transform;
                var frame = rig.Frame;
                Vector3 eyePos = frame.TransformPoint(rig.Profile.Eyes + rig.ViewLean);
                Quaternion eyeRot = frame.rotation * Quaternion.Euler(0f, rig.Profile.Yaw, 0f) * Quaternion.Euler(_pitch, _yaw, 0f);
                cam.position = eyePos;
                cam.rotation = eyeRot;
                // The rendering camera can sit below the PlayerCamera transform with an offset of its own; move the
                // parent so the camera that draws the picture ends up on the eye point.
                Transform view = pc.Camera != null ? pc.Camera.transform : cam;
                if (view != cam)
                {
                    cam.rotation = eyeRot * Quaternion.Inverse(view.rotation) * cam.rotation;
                    cam.position += eyePos - view.position;
                }
                if (!_announced)
                {
                    _announced = true;
                    var head = rig.Head;
                    Core.Log.Msg("[View] camera at eyes " + Api.ProfileJson.F(rig.Profile.Eyes) + " = " + view.position.ToString("F2")
                        + ", looking " + view.rotation.eulerAngles.ToString("F0") + " (frame " + frame.rotation.eulerAngles.ToString("F0")
                        + ", render camera " + (view == cam ? "is" : "under") + " PlayerCamera, parent " + (cam.parent != null ? cam.parent.name : "none") + ")"
                        + (head != null ? ", head bone at " + Api.ProfileJson.F(frame.InverseTransformPoint(head.position)) + " in frame space, scale " + head.lossyScale.x.ToString("F3") : "") + ".");
                }
                try { Instruments.Cockpit.Aim(rig, lv, view); _aimFailed = false; }
                catch (Exception e)
                {
                    if (!_aimFailed) Core.Log.Error("[View] finding the switch in view failed, logged once until it works again: " + e);
                    _aimFailed = true;
                }
            }
            catch (Exception e)
            {
                Core.Log.Error("[View] could not place the camera, back to the chase camera: " + e);
                Set(false, "camera error");
            }
        }

        /// <summary>Sets the look-down angle of the active first-person view; the mouse moves on from there.</summary>
        internal static void Look(float pitch)
        {
            if (!Active) { Core.Log.Warning("[View] pitch " + pitch + " ignored, first person is off."); return; }
            _pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
        }

        /// <summary>Sets pitch and yaw (+ = right of the seat's facing) of the active first-person view.</summary>
        internal static void Look(float pitch, float yaw)
        {
            if (!Active) { Core.Log.Warning("[View] pitch " + pitch + " yaw " + yaw + " ignored, first person is off."); return; }
            _pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
            _yaw = Mathf.Clamp(yaw, -MaxYaw, MaxYaw);
        }

        /// <summary>Turns the active first-person view towards a world point, within the yaw and pitch limits.</summary>
        internal static string LookAt(Vector3 world)
        {
            if (!Active) return "first person is off";
            var rig = Occupants.Of(Player.Local);
            if (rig == null) return "not seated";
            var frame = rig.Frame;
            Vector3 d = Quaternion.Inverse(frame.rotation * Quaternion.Euler(0f, rig.Profile.Yaw, 0f)) * (world - frame.TransformPoint(rig.Profile.Eyes));
            _yaw = Mathf.Clamp(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -MaxYaw, MaxYaw);
            _pitch = Mathf.Clamp(-Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, MinPitch, MaxPitch);
            return "looking at " + world.ToString("F2") + ", yaw " + _yaw.ToString("F0") + " pitch " + _pitch.ToString("F0");
        }

        /// <summary>Turns the active first-person view by the angle between the rendered camera's forward and a world
        /// point; the camera follows on the next frame, so repeated calls close the remaining error.</summary>
        internal static string Nudge(Vector3 world)
        {
            if (!Active) return "first person is off";
            if (!PlayerSingleton<PlayerCamera>.InstanceExists) return "no player camera";
            var pc = PlayerSingleton<PlayerCamera>.Instance;
            Transform view = pc.Camera != null ? pc.Camera.transform : pc.transform;
            Vector3 d = view.InverseTransformDirection(world - view.position);
            float dyaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float dpitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            _yaw = Mathf.Clamp(_yaw + dyaw, -MaxYaw, MaxYaw);
            _pitch = Mathf.Clamp(_pitch + dpitch, MinPitch, MaxPitch);
            return "camera was off by yaw " + dyaw.ToString("F1") + " pitch " + dpitch.ToString("F1") + ", now yaw " + _yaw.ToString("F0") + " pitch " + _pitch.ToString("F0");
        }

        internal static string Describe()
        {
            string s = "view="+ (Active ? "first person" : "chase") + " yaw " + _yaw.ToString("F0") + " pitch " + _pitch.ToString("F0");
            if (!PlayerSingleton<PlayerCamera>.InstanceExists) return s;
            var pc = PlayerSingleton<PlayerCamera>.Instance;
            Transform view = pc.Camera != null ? pc.Camera.transform : pc.transform;
            return s + ", render camera at " + view.position.ToString("F2") + " looking " + view.rotation.eulerAngles.ToString("F0");
        }
    }
}
