using System;
using System.Collections.Generic;
using Chassis.Api;

namespace Chassis.Seating
{
    /// <summary>
    /// One seated body: a player's avatar hanging under an anchor on a seat, its hands and feet held by BipedIK.
    /// The same rig runs on every peer for every seated player, local or remote; nothing in it is networked except
    /// the pose bool the local player sends.
    ///
    /// Why the avatar hangs under the seat: AvatarLookController turns the avatar towards its parent's facing every
    /// LateUpdate. Under the player that parent faces the camera; under the anchor it faces the seat. The anchor
    /// cancels the frame's scale so the avatar keeps its own size.
    /// </summary>
    internal sealed partial class SeatRig
    {
        internal const float GlideSeconds = 0.35f;

        internal readonly Player Player;
        /// <summary>The NPC in this seat when the rig seats one instead of a player.</summary>
        internal readonly NPC Npc;
        internal readonly Transform Vehicle;
        private readonly LandVehicle _lv;
        internal readonly string Code;
        internal readonly int SeatIndex;

        private readonly Transform _frame;
        private readonly GameAvatar _avatar;
        private readonly AvatarIKController _ik;
        private Transform _anchor;
        private Transform _avatarParent0;
        private Vector3 _avatarPos0, _avatarScale0;
        private Quaternion _avatarRot0;

        private Transform _gripL, _gripR, _footL, _footR, _kneeL, _kneeR, _elbowL, _elbowR;
        private Transform _rimL, _rimR;
        private readonly Stroke _strokeL = new Stroke(), _strokeR = new Stroke();

        private readonly Dictionary<string, float> _weights = new Dictionary<string, float>();
        private readonly List<KeyValuePair<IKSolverLimb, (Transform goal, IKSolverLimb.BendModifier mod, float w, Transform target)>> _limbs =
            new List<KeyValuePair<IKSolverLimb, (Transform, IKSolverLimb.BendModifier, float, Transform)>>();
        private readonly List<Collider> _ignored = new List<Collider>();
        private readonly List<Collider> _bodyCollidersOff = new List<Collider>();

        private SeatProfile _seat;
        private Vector3 _glideFrom;
        private Quaternion _glideFromRot;
        private float _glideT;
        private bool _ikOn;
        private bool _shownLogged;
        private bool _uncrouchLogged;
        private bool _holdsItem;

        /// <summary>Dev console (`chassis crouch keep`): leaves a seated body crouched, as vanilla would.</summary>
        internal static bool DebugKeepCrouch;
        /// <summary>Debug: leave the animator's sit-down transition alone, as before the snap.</summary>
        internal static bool DebugNoSnap;
        /// <summary>Debug: frames of animator state to log after each seating, 0 = off.</summary>
        internal static int DebugAnimFrames;

        internal bool Alive => (Player != null || Npc != null) && Vehicle != null && _avatar != null && _anchor != null;

        /// <summary>Seat index used for the one who pushes from behind; that pose comes from the push profile.</summary>
        internal const int PushSeat = -1;

        internal bool IsPusher => SeatIndex == PushSeat;
        internal Transform Frame => _frame;
        internal GameAvatar Avatar => _avatar;
        internal SeatProfile Profile => _seat;
        internal Transform Head => _ik != null && _ik.BodyIK != null ? _ik.BodyIK.references.head : null;

        private SeatRig(Player player, NPC npc, LandVehicle lv, Transform frame, string code, int seat, GameAvatar avatar, AvatarIKController ik)
        {
            Player = player; Npc = npc; _lv = lv; Vehicle = lv.transform; _frame = frame; Code = code; SeatIndex = seat; _avatar = avatar; _ik = ik;
        }

        /// <summary>Builds the rig and seats the avatar, or returns null with the reason logged.</summary>
        internal static SeatRig Create(Player player, LandVehicle lv, string code, int seatIndex, bool glide) =>
            Create(player, null, player != null ? player.Avatar : null, Who(player), lv, code, seatIndex, glide);

        /// <summary>Seats an NPC that vanilla parked in the vehicle, or returns null with the reason logged.</summary>
        internal static SeatRig CreateNpc(NPC npc, LandVehicle lv, string code, int seatIndex) =>
            Create(null, npc, npc != null ? npc.Avatar : null, Who(npc), lv, code, seatIndex, false);

        private static SeatRig Create(Player player, NPC npc, GameAvatar avatar, string who, LandVehicle lv, string code, int seatIndex, bool glide)
        {
            var profile = ChassisApi.Get(code);
            var seat = seatIndex == PushSeat ? FromPush(profile?.Push) : profile?.Seat(seatIndex);
            if (seat == null) { Core.Log.Msg("[Seat] '" + code + "' seat " + seatIndex + " has no profile, vanilla keeps " + who + "'s body."); return null; }

            Transform frame = Vehicles.Frames.Resolve(lv.transform, profile.Frame);
            if (frame == null) { Core.Log.Error("[Seat] '" + code + "': frame '" + profile.Frame + "' not found under " + lv.name + ", body stays hidden."); return null; }

            if (avatar == null) { Core.Log.Error("[Seat] " + who + " has no avatar."); return null; }
            var ik = avatar.GetComponentInChildren<AvatarIKController>(true);
            if (ik == null || ik.BodyIK == null) { Core.Log.Error("[Seat] " + who + "'s avatar has no BipedIK, body sits without hand targets."); }

            var rig = new SeatRig(player, npc, lv, frame, code, seatIndex, avatar, ik);
            rig.Attach(seat, glide);
            return rig;
        }

        /// <summary>The pusher stands behind the vehicle with both hands on the handles; no feet, no lean.</summary>
        private static SeatProfile FromPush(PushProfile push)
        {
            if (push == null) return null;
            return new SeatProfile
            {
                Index = PushSeat,
                Root = push.Stand,
                Yaw = 0f,
                Pose = "Standing",
                Hands = new HandProfile { Mode = "fixed", GripStart = push.Handle, GripEnd = push.Handle, Elbow = push.Elbow, LeanStartWeight = 0f, LeanEndWeight = 0f },
                Feet = null,
            };
        }

        internal static string Who(Player p) => p == null ? "nobody" : (p.IsLocalPlayer ? "local " : "remote ") + p.PlayerName;
        internal static string Who(NPC n) => n == null ? "nobody" : "npc " + n.FirstName;

        /// <summary>Who sits here, for the log.</summary>
        internal string Name => Npc != null ? Who(Npc) : Who(Player);

        private void Attach(SeatProfile seat, bool glide)
        {
            _seat = seat;
            var root = _avatar.transform;
            _avatarParent0 = root.parent;
            _avatarPos0 = root.localPosition;
            _avatarRot0 = root.localRotation;
            _avatarScale0 = root.localScale;

            _anchor = new GameObject("ChassisSeatAnchor_" + SeatIndex).transform;
            _anchor.SetParent(_frame, false);
            PlaceAnchor();

            _glideFrom = _frame.InverseTransformPoint(root.position);
            _glideFromRot = Quaternion.Inverse(_frame.rotation) * root.rotation;
            _glideT = glide ? 0f : 1f;

            root.SetParent(_anchor, true);
            root.localScale = _avatarScale0;
            ApplyGlide();

            // The capsule rides inside the vehicle and must not push against it.
            _ignored.Clear();
            if (Player != null && Player.CapCol != null)
            {
                foreach (var c in Vehicle.GetComponentsInChildren<Collider>(true))
                {
                    if (c == null || c.isTrigger) continue;
                    Physics.IgnoreCollision(Player.CapCol, c, true);
                    _ignored.Add(c);
                }
            }
            if (Npc != null) NpcBodyColliders(false);

            _rimL = FindRim(seat.Hands?.LeftWheel);
            _rimR = FindRim(seat.Hands?.RightWheel);
            if (_ik != null && _ik.BodyIK != null) SetIK();
            Interior.Mirrors.Recollect(_lv);

            Core.Log.Msg("[Seat] " + Name + (IsPusher ? " pushing " + Code : " seated in " + Code + " seat " + SeatIndex) + " (" + Vehicle.name + "), glide " + (glide ? GlideSeconds + " s" : "off")
                + ", hands " + (seat.Hands != null ? seat.Hands.Mode : "none") + (seat.Hands?.Mode == "rim" ? (_rimL != null && _rimR != null ? " on both rims" : " but a rim is missing") : "")
                + (seat.Hands?.Mode == "wheel" ? (Vehicles.Parts.Wheel(_lv, out _, out _, out _) ? " on the steering wheel" : " but the profile's steering wheel is missing, hands stay at the grip") : "")
                + ", " + _ignored.Count + " vehicle collider(s) ignored by the capsule.");
        }

        /// <summary>
        /// A player's avatar has its colliders off, an NPC's keeps them on. Vanilla hides an NPC in a vehicle, which takes
        /// them out of the world; shown on the seat they ride along as part of the vehicle. The driving AI then finds the
        /// body under its own ground rays (VehicleAgent.GetAxleGroundHit skips nothing of the vehicle), and in a low car the
        /// legs reach the road: the nose lifts and the NPC never drives off. So the seated body gets no colliders, as in
        /// vanilla, and gets them back when it leaves the seat.
        /// </summary>
        private void NpcBodyColliders(bool on)
        {
            if (!on)
            {
                int before = _bodyCollidersOff.Count;
                foreach (var c in _avatar.GetComponentsInChildren<Collider>(true))
                {
                    if (c == null || c.isTrigger || !c.enabled) continue;
                    c.enabled = false;
                    _bodyCollidersOff.Add(c);
                }
                if (_bodyCollidersOff.Count > before)
                    Core.Log.Msg("[Seat] " + Name + "'s body: " + (_bodyCollidersOff.Count - before) + " collider(s) off while seated in " + Code + ".");
                else if (before == 0)
                    Core.Log.Warning("[Seat] " + Name + "'s body has no enabled collider to switch off in " + Code + ".");
                return;
            }
            int back = 0;
            foreach (var c in _bodyCollidersOff) if (c != null) { c.enabled = true; back++; }
            _bodyCollidersOff.Clear();
            Core.Log.Msg("[Seat] " + Name + "'s body: " + back + " collider(s) back on.");
        }

        /// <summary>
        /// Switches the seated NPC's body colliders on for the instant of a gunshot and off right after
        /// (<see cref="SeatedTargets"/>). Returns how many there are; a player's rig has none.
        /// The shot finds its target with <c>GetComponentInParent&lt;IDamageable&gt;</c>; under the seat anchor that is the
        /// car, so for the shot the body hangs under the NPC again, in the same world pose.
        /// </summary>
        internal int ArmHitbox(bool on)
        {
            int n = 0;
            foreach (var c in _bodyCollidersOff) if (c != null) { c.enabled = on; n++; }
            if (n == 0 || _avatar == null || _anchor == null || _avatarParent0 == null) return n;
            var root = _avatar.transform;
            if (on && !_armedOut)
            {
                _armedPos = root.localPosition; _armedRot = root.localRotation; _armedScale = root.localScale;
                root.SetParent(_avatarParent0, true);
                _armedOut = true;
            }
            else if (!on && _armedOut)
            {
                root.SetParent(_anchor, false);
                root.localPosition = _armedPos; root.localRotation = _armedRot; root.localScale = _armedScale;
                _armedOut = false;
            }
            return n;
        }

        private bool _armedOut;
        private Vector3 _armedPos, _armedScale;
        private Quaternion _armedRot;

        private bool _slumpLogged;

        /// <summary>
        /// A body kept in its seat after it went down (<see cref="ChassisApi.RegisterOccupantDown"/>): the hands leave the
        /// wheel and the chest sinks forward. The feet keep their places.
        /// </summary>
        private void Slump(BipedIKSolvers s)
        {
            s.leftHand.IKPositionWeight = 0f; s.rightHand.IKPositionWeight = 0f;
            s.leftHand.IKRotationWeight = 0f; s.rightHand.IKRotationWeight = 0f;
            Vector3 chest = _seat.Root + Quaternion.Euler(0f, _seat.Yaw, 0f) * new Vector3(0f, SlumpHeight, SlumpForward);
            _ik.BodyIK.SetSpinePosition(_frame.TransformPoint(chest));
            s.spine.IKPositionWeight = SlumpWeight;
            if (!_slumpLogged) { _slumpLogged = true; Core.Log.Msg("[Seat] " + Name + " is down in " + Code + ", slumped in the seat."); }
        }

        // Chest goal above and ahead of the seat root; DEBUG sets them live with `chassis target slump`.
        internal static float SlumpHeight = 1.5f, SlumpForward = 0.3f, SlumpWeight = 0.8f;

        private Transform FindRim(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var t in Vehicle.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            Core.Log.Warning("[Seat] '" + Code + "': rim '" + name + "' not found, that hand stays at the stroke start.");
            return null;
        }

        private static Vector3 Inverse(Vector3 v) =>
            new Vector3(Mathf.Approximately(v.x, 0f) ? 1f : 1f / v.x, Mathf.Approximately(v.y, 0f) ? 1f : 1f / v.y, Mathf.Approximately(v.z, 0f) ? 1f : 1f / v.z);

        private void PlaceAnchor()
        {
            _anchor.localPosition = BodyRoot();
            _anchor.localRotation = BodyRotation();
            _anchor.localScale = Inverse(_frame.lossyScale);
        }

        /// <summary>The sit clip's hips above the avatar root (<see cref="SeatProfile.Root"/>).</summary>
        private static readonly Vector3 SitHips = new Vector3(0f, 0.825f, 0f);

        /// <summary>The avatar's rotation in the frame: the seat's yaw, then its recline about the hips.</summary>
        private Quaternion BodyRotation() => Quaternion.Euler(0f, _seat.Yaw, 0f) * Quaternion.Euler(-_seat.Recline, 0f, 0f);

        /// <summary>The avatar root in the frame, moved so a reclined body keeps its hips where the upright one has them.</summary>
        private Vector3 BodyRoot()
        {
            if (Mathf.Approximately(_seat.Recline, 0f)) return _seat.Root;
            Quaternion yaw = Quaternion.Euler(0f, _seat.Yaw, 0f);
            return _seat.Root + yaw * (SitHips - Quaternion.Euler(-_seat.Recline, 0f, 0f) * SitHips);
        }

        private void ApplyGlide()
        {
            var root = _avatar.transform;
            if (_glideT >= 1f)
            {
                root.localPosition = Vector3.zero;
                root.localRotation = Quaternion.identity;
                return;
            }
            float k = Mathf.SmoothStep(0f, 1f, _glideT);
            root.position = _frame.TransformPoint(Vector3.Lerp(_glideFrom, BodyRoot(), k));
            root.rotation = _frame.rotation * Quaternion.Slerp(_glideFromRot, BodyRotation(), k);
        }

        /// <summary>Profile changed in place: re-read seat values.</summary>
        internal void Refresh()
        {
            var profile = ChassisApi.Get(Code);
            var seat = IsPusher ? FromPush(profile?.Push) : profile?.Seat(SeatIndex);
            if (seat == null) return;
            _seat = seat;
            PlaceAnchor();
        }

        // ---- IK ----------------------------------------------------------------------------------------------------

        private Transform Child(string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(_frame, false);
            return t;
        }

        private void SetIK()
        {
            var s = _ik.BodyIK.solvers;
            Save("lh.p", s.leftHand.IKPositionWeight); Save("lh.r", s.leftHand.IKRotationWeight);
            Save("rh.p", s.rightHand.IKPositionWeight); Save("rh.r", s.rightHand.IKRotationWeight);
            Save("lf.p", s.leftFoot.IKPositionWeight); Save("lf.r", s.leftFoot.IKRotationWeight);
            Save("rf.p", s.rightFoot.IKPositionWeight); Save("rf.r", s.rightFoot.IKRotationWeight);
            Save("spine", s.spine.IKPositionWeight); Save("look", s.lookAt.IKPositionWeight); Save("aim", s.aim.IKPositionWeight);
            Save("pelvis.p", s.pelvis.positionWeight); Save("pelvis.r", s.pelvis.rotationWeight);
            foreach (var limb in new IKSolverLimb[] { s.leftHand, s.rightHand, s.leftFoot, s.rightFoot })
                _limbs.Add(new KeyValuePair<IKSolverLimb, (Transform, IKSolverLimb.BendModifier, float, Transform)>(limb, (limb.bendGoal, limb.bendModifier, limb.bendModifierWeight, limb.target)));

            _gripL = Child("ChassisGrip_L"); _gripR = Child("ChassisGrip_R");
            _elbowL = Child("ChassisElbow_L"); _elbowR = Child("ChassisElbow_R");
            _footL = Child("ChassisFoot_L"); _footR = Child("ChassisFoot_R");
            _kneeL = Child("ChassisKnee_L"); _kneeR = Child("ChassisKnee_R");

            s.spine.IKPositionWeight = 0f;
            s.lookAt.IKPositionWeight = 0f;
            s.aim.IKPositionWeight = 0f;
            s.pelvis.positionWeight = 0f; s.pelvis.rotationWeight = 0f;
            if (_seat.Hands != null)
            {
                s.leftHand.target = _gripL; s.rightHand.target = _gripR;
                Bend(s.leftHand, _elbowL); Bend(s.rightHand, _elbowR);
            }
            if (_seat.Feet != null)
            {
                s.leftFoot.target = _footL; s.rightFoot.target = _footR;
                Bend(s.leftFoot, _kneeL); Bend(s.rightFoot, _kneeR);
            }
            _ik.SetIKActive(true);
            _ikOn = true;
            Pose(0f);
        }

        private static void Bend(IKSolverLimb limb, Transform goal)
        {
            limb.bendGoal = goal;
            limb.bendModifier = IKSolverLimb.BendModifier.Goal;
            limb.bendModifierWeight = 1f;
        }

        private void Save(string k, float v) => _weights[k] = v;
        private float Load(string k) => _weights.TryGetValue(k, out float v) ? v : 0f;

        /// <summary>
        /// Places a right-side point and its left mirror. The mirror plane is the seat's own centre plane (through
        /// <see cref="SeatProfile.Root"/>, turned by its yaw), shifted sideways by <paramref name="centre"/> metres:
        /// a car seat sits off the vehicle's centre line, and a steering wheel can sit off the seat's.
        /// </summary>
        private void Mirror(Transform left, Transform right, Vector3 v, float centre = 0f)
        {
            Quaternion yaw = Quaternion.Euler(0f, _seat.Yaw, 0f);
            Vector3 local = Quaternion.Inverse(yaw) * (v - _seat.Root);
            local.x = 2f * centre - local.x;
            left.position = _frame.TransformPoint(_seat.Root + yaw * local);
            right.position = _frame.TransformPoint(v);
        }

        /// <summary>Sideways offset of the steering column from the seat's centre plane, in seat space; 0 without one.</summary>
        private float WheelCentre()
        {
            if (!Vehicles.Parts.Wheel(_lv, out Transform pivot, out _, out _)) return 0f;
            Vector3 local = Quaternion.Inverse(Quaternion.Euler(0f, _seat.Yaw, 0f)) * (_frame.InverseTransformPoint(pivot.position) - _seat.Root);
            return local.x;
        }

        private int _poseHeld;
        private Animator _animator;
        private bool _animatorMissingLogged, _poseStateMissingLogged;
        private int _snaps;
#if DEBUG
        private int _animTraced;
#endif

        /// <summary>The avatar's animator (AvatarAnimation keeps it in a private field, so it is found on its object).</summary>
        private Animator BodyAnimator()
        {
            if (_animator != null) return _animator;
            _animator = _avatar.Animation != null ? _avatar.Animation.GetComponentInChildren<Animator>(true) : null;
            if (_animator == null && !_animatorMissingLogged)
            {
                _animatorMissingLogged = true;
                Core.Log.Warning("[Seat] " + Name + " has no animator under its avatar animation - the seated pose is not snapped.");
            }
            return _animator;
        }

        /// <summary>
        /// The pose bool starts a transition of a third of a second from standing into the pose state. A seated body
        /// sits from its first frame: while it is not fully in the pose state, after getting in or after the body was
        /// shown again, it jumps straight into the state.
        /// </summary>
        private void SnapPose()
        {
            if (IsPusher || DebugNoSnap || _seat == null || string.IsNullOrEmpty(_seat.Pose) || _seat.Pose == "Standing") return;
            var anim = BodyAnimator();
            if (anim == null || !anim.isActiveAndEnabled || anim.runtimeAnimatorController == null) return;
            int target = Animator.StringToHash("Base Layer." + _seat.Pose);
            if (anim.GetCurrentAnimatorStateInfo(0).fullPathHash == target && !anim.IsInTransition(0)) return;
            if (!anim.HasState(0, target))
            {
                if (!_poseStateMissingLogged)
                {
                    _poseStateMissingLogged = true;
                    Core.Log.Warning("[Seat] " + Name + " - the animator has no state Base Layer." + _seat.Pose + "; the seated pose is not snapped.");
                }
                return;
            }
            anim.Play(target, 0, 0f);
            // Play takes effect at the next animator update; evaluating now poses the bones before this frame renders.
            anim.Update(0f);
            _snaps++;
            if (_snaps <= 3) Core.Log.Msg("[Seat] " + Name + " jumped straight into the pose " + _seat.Pose + " (" + _snaps + ").");
        }

#if DEBUG
        private void TraceAnim()
        {
            if (_animTraced >= DebugAnimFrames) return;
            var anim = BodyAnimator();
            if (anim == null) return;
            _animTraced++;
            bool shown = _avatar.BodyContainer == null || _avatar.BodyContainer.gameObject.activeInHierarchy;
            int sit = Animator.StringToHash("Base Layer." + (_seat != null ? _seat.Pose : "Sitting"));
            var cur = anim.GetCurrentAnimatorStateInfo(0);
            string state = cur.fullPathHash == sit ? "pose" : "other";
            string trans = anim.IsInTransition(0) ? (anim.GetNextAnimatorStateInfo(0).fullPathHash == sit ? "to-pose" : "to-other") : "none";
            Core.Log.Msg("[SeatAnim] " + Name + " frame " + _animTraced + " shown " + shown + " active " + anim.isActiveAndEnabled
                + " state " + state + " transition " + trans + " t " + cur.normalizedTime.ToString("F2"));
        }
#endif

        /// <summary>
        /// Switching the animator's object off and on resets its parameters (keepAnimatorStateOnDisable is off), so a body
        /// shown again stands up unless the seat's pose bool is set again. Set locally: every peer shows the body itself.
        /// </summary>
        private void HoldPose()
        {
            if (IsPusher || _seat == null || string.IsNullOrEmpty(_seat.Pose)) return;
            if (_avatar.Animation == null) { Core.Log.Warning("[Seat] " + Name + " has no avatar animation, the pose " + _seat.Pose + " is not set."); return; }
            _avatar.Animation.SetBool(_seat.Pose, true);
            _poseHeld++;
            if (_poseHeld <= 3) Core.Log.Msg("[Seat] " + Name + "'s pose " + _seat.Pose + " set again after the body was shown (" + _poseHeld + ").");
        }

        /// <summary>
        /// Every frame, after the player's own update and before the animator and Final IK run: glide, grips, feet.
        /// </summary>
        internal void Pose(float dt)
        {
            if (!Alive) return;
            // Vanilla hides a body in a vehicle on every peer (Player.EnterVehicle, CurrentVehicleChanged and the
            // networked SetVisible); a seated body stays visible here.
            if (_avatar.BodyContainer != null && !_avatar.BodyContainer.gameObject.activeSelf)
            {
                _avatar.SetVisible(true);
                HoldPose();
                if (!_shownLogged) { _shownLogged = true; Core.Log.Msg("[Seat] " + Name + "'s body was hidden by vanilla, shown again."); }
            }
            // An NPC in a vehicle is hidden by switching off its whole avatar (NPC.SetVisible).
            if (Npc != null && !_avatar.gameObject.activeSelf)
            {
                _avatar.gameObject.SetActive(true);
                HoldPose();
                NpcBodyColliders(false);
                if (!_shownLogged) { _shownLogged = true; Core.Log.Msg("[Seat] " + Name + " was hidden in the vehicle by vanilla, shown again."); }
            }
            // A player who got in crouched stays crouched in vanilla (Player.ApplyMovementVisuals sets the animator from
            // Player.Crouched every frame); the hidden body never showed it. A seated body sits upright.
            if (!IsPusher && !DebugKeepCrouch && _avatar.Animation != null && _avatar.Animation.IsCrouched)
            {
                _avatar.Animation.SetCrouched(false);
                if (!_uncrouchLogged) { _uncrouchLogged = true; Core.Log.Msg("[Seat] " + Name + " got in crouched, seated upright."); }
            }
            SnapPose();
#if DEBUG
            TraceAnim();
#endif
            if (_glideT < 1f) { _glideT = Mathf.Min(1f, _glideT + dt / GlideSeconds); }
            ApplyGlide();
            ViewLean = Vector3.zero;
            if (!_ikOn) return;
#if DEBUG
            SeeHands();
#endif

            var s = _ik.BodyIK.solvers;
            var hands = _seat.Hands;
            bool rimGrip = false;
            if (Npc != null && !Npc.IsConscious) Slump(s);
            else if (hands != null)
            {
                _slumpLogged = false;
                float lean;
                if (hands.Mode == "rim")
                {
                    float fl = _strokeL.Step(this, _rimL, hands, dt);
                    float fr = _strokeR.Step(this, _rimR, hands, dt);
                    PlaceGrip(_gripL, _rimL, hands, -1f, _strokeL);
                    PlaceGrip(_gripR, _rimR, hands, 1f, _strokeR);
                    lean = (fl + fr) * 0.5f;
                }
                else if (hands.Mode == "wheel" && PlaceRimGrips(hands))
                {
                    rimGrip = true;
                    lean = 0f;
                }
                else
                {
                    Mirror(_gripL, _gripR, hands.GripStart, hands.Mode == "wheel" ? WheelCentre() : 0f);
                    lean = 0f;
                }
                if (!rimGrip)
                {
                    Quaternion seatRot = _frame.rotation * Quaternion.Euler(0f, _seat.Yaw, 0f);
                    _gripR.rotation = seatRot * Quaternion.Euler(0f, 0f, 90f);
                    _gripL.rotation = seatRot * Quaternion.Euler(0f, 0f, -90f);
                }
                if (hands.Mode == "wheel") TurnWithWheel(hands);
                Mirror(_elbowL, _elbowR, hands.Elbow);
                // Closer to the stroke end, the body leans further towards the rims.
                float w = Mathf.Lerp(hands.LeanStartWeight, hands.LeanEndWeight, lean);
                if (w > 0f)
                {
                    _ik.BodyIK.SetSpinePosition(_frame.TransformPoint(Vector3.Lerp(hands.LeanStart, hands.LeanEnd, lean)));
                    s.spine.IKPositionWeight = w;
                }
                else s.spine.IKPositionWeight = 0f;
                s.leftHand.IKPositionWeight = 1f; s.rightHand.IKPositionWeight = 1f;
                float rw = rimGrip ? 1f : hands.RotationWeight;
                s.leftHand.IKRotationWeight = rw; s.rightHand.IKRotationWeight = rw;
                // A held item: the right hand leaves the wheel and the animator's hold pose carries the item. In the
                // local first-person view the viewmodel shows the item, and the body's raised arm would cross it, so
                // the local hand stays on the wheel there; other peers still see it off the wheel.
                bool holds = Player != null && !IsPusher && _avatar.CurrentEquippable != null
                    && !(Player.IsLocalPlayer && FirstPersonView.Active);
                if (holds) { s.rightHand.IKPositionWeight = 0f; s.rightHand.IKRotationWeight = 0f; }
                if (holds != _holdsItem)
                {
                    _holdsItem = holds;
                    Core.Log.Msg("[Seat] " + Name + (holds ? " holds " + _avatar.CurrentEquippable.name + ", right hand off the grip." : " has the right hand back on the grip."));
                }
                ApplyReach(s, dt);
                ApplyShift(s, holds, dt);
                ApplyLean(s, dt);
            }
            if (rimGrip != _rimGrip)
            {
                Core.Log.Msg("[Seat] " + Name + (rimGrip ? " holds the rim of " + Code + "'s wheel (radius " + hands.RimRadius.ToString("F3") + " m, at " + hands.GripAngle.ToString("F0") + " deg)."
                    : hands != null && hands.Mode == "wheel" && hands.RimRadius > 0f ? " lets go of the rim (no wheel, no hand bones or slumped), hands on the plain grip." : " lets go of the rim."));
                _rimGrip = rimGrip;
            }
            var feet = _seat.Feet;
            if (feet != null)
            {
                Mirror(_footL, _footR, feet.Position);
                Mirror(_kneeL, _kneeR, feet.Knee);
                Quaternion seatRot = _frame.rotation * Quaternion.Euler(0f, _seat.Yaw, 0f);
                _footR.rotation = seatRot * Quaternion.Euler(feet.Rotation);
                _footL.rotation = seatRot * Quaternion.Euler(feet.Rotation.x, -feet.Rotation.y, -feet.Rotation.z);
                s.leftFoot.IKPositionWeight = 1f; s.rightFoot.IKPositionWeight = 1f;
                s.leftFoot.IKRotationWeight = feet.RotationWeight; s.rightFoot.IKRotationWeight = feet.RotationWeight;
            }
            else
            {
                // Without foot targets the legs follow the animator; the prefab's foot weights would pull them to a
                // stale IK position.
                s.leftFoot.IKPositionWeight = 0f; s.rightFoot.IKPositionWeight = 0f;
                s.leftFoot.IKRotationWeight = 0f; s.rightFoot.IKRotationWeight = 0f;
            }
        }

        // ---- push stroke on the rim --------------------------------------------------------------------------------

        /// <summary>
        /// One hand on one rim. The hand holds the rim and turns with it from the stroke start to the stroke end, lets
        /// go there and swings back to the start over <see cref="HandProfile.Recovery"/> seconds. Rolling backwards
        /// runs the same stroke the other way round. Coasting without input, the hand rests at the start.
        /// </summary>
        private sealed class Stroke
        {
            private float _lastSpin = float.NaN;
            internal float Fraction;     // 0 = start, 1 = end
            internal float Recovering;   // >0: seconds left swinging back
            private float _recoverFrom;
            internal float SpinDelta;

            /// <returns>Stroke fraction used for the lean.</returns>
            internal float Step(SeatRig rig, Transform rim, HandProfile h, float dt)
            {
                if (rim == null) { Fraction = 0f; return 0f; }
                // Spin of the rim around the frame's x axis, in degrees; forward rolling is positive.
                Vector3 up = rig._frame.InverseTransformDirection(rim.up);
                float spin = Mathf.Atan2(up.z, up.y) * Mathf.Rad2Deg;
                if (float.IsNaN(_lastSpin)) { _lastSpin = spin; SpinDelta = 0f; return Fraction; }
                SpinDelta = Mathf.DeltaAngle(_lastSpin, spin);
                _lastSpin = spin;

                float start = Angle(h.GripStart), end = Angle(h.GripEnd);
                float range = Mathf.DeltaAngle(start, end); // negative: the stroke runs forward/down the rim
                bool pushing = rig.Driving();

                if (Recovering > 0f)
                {
                    Recovering = Mathf.Max(0f, Recovering - dt);
                    float k = 1f - Recovering / Mathf.Max(0.05f, h.Recovery);
                    Fraction = Mathf.Lerp(_recoverFrom, _recoverTo, Mathf.SmoothStep(0f, 1f, k));
                    return Fraction;
                }
                if (!pushing || Mathf.Abs(range) < 1f)
                {
                    // Coasting: the hand does not hold the rim, it rests over the stroke start.
                    Fraction = Mathf.MoveTowards(Fraction, 0f, dt / Mathf.Max(0.05f, h.Recovery));
                    return Fraction;
                }
                // The grip point rides the rim. Rolling forward turns the rim's top towards the front, which lowers
                // the grip angle (measured from forward towards up) by the same amount; the stroke runs to a lower
                // angle too, so forward rolling moves the fraction from 0 towards 1.
                Fraction += -SpinDelta / range;
                if (Fraction >= 1f) Swing(1f, 0f, h);       // end of a forward stroke: back to the start
                else if (Fraction <= 0f && SpinDelta < 0f) Swing(0f, 1f, h); // rolling back: grab at the end again
                return Fraction;
            }

            private float _recoverTo;

            private void Swing(float from, float to, HandProfile h)
            {
                _recoverFrom = from; _recoverTo = to;
                Fraction = from;
                Recovering = Mathf.Max(0.05f, h.Recovery);
            }
        }

        /// <summary>Angle of a grip offset around the wheel axle, from forward towards up, in degrees.</summary>
        private static float Angle(Vector3 grip) => Mathf.Atan2(grip.y, grip.z) * Mathf.Rad2Deg;

        private void PlaceGrip(Transform grip, Transform rim, HandProfile h, float side, Stroke stroke)
        {
            float a0 = Angle(h.GripStart), a1 = Angle(h.GripEnd);
            float r0 = new Vector2(h.GripStart.y, h.GripStart.z).magnitude, r1 = new Vector2(h.GripEnd.y, h.GripEnd.z).magnitude;
            float f = stroke.Fraction;
            float a = (a0 + Mathf.DeltaAngle(a0, a1) * f) * Mathf.Deg2Rad;
            float r = Mathf.Lerp(r0, r1, f);
            float x = Mathf.Lerp(h.GripStart.x, h.GripEnd.x, f);
            // A hand swinging back lifts off the rim a little.
            float lift = stroke.Recovering > 0f ? Mathf.Sin(Mathf.PI * (1f - stroke.Recovering / Mathf.Max(0.05f, h.Recovery))) * 0.06f : 0f;
            Vector3 centre = rim != null ? _frame.InverseTransformPoint(rim.position) : Vector3.zero;
            Vector3 local = centre + new Vector3(x * side + lift * side, Mathf.Sin(a) * (r + lift), Mathf.Cos(a) * (r + lift));
            grip.position = _frame.TransformPoint(local);
        }

        /// <summary>
        /// Wheel mode: both grips turn about the steering column with the wheel, up to <see cref="HandProfile.FollowMax"/>
        /// degrees either way. Further than that the hands stay; the wheel turns on under them.
        /// </summary>
        private void TurnWithWheel(HandProfile hands)
        {
            if (!Vehicles.Parts.Wheel(_lv, out Transform pivot, out Vector3 axis, out float angle)) return;
            float follow = Mathf.Clamp(angle, -hands.FollowMax, hands.FollowMax);
            if (Mathf.Abs(follow) < 0.01f) return;
            Quaternion turn = Quaternion.AngleAxis(follow, axis);
            Vector3 centre = pivot.position;
            foreach (var g in new[] { _gripL, _gripR })
            {
                g.position = centre + turn * (g.position - centre);
                g.rotation = turn * g.rotation;
            }
            _wheelFollow = follow;
        }

        private float _wheelFollow;

        /// <summary>True while the seated player gives drive input, or a pusher does.</summary>
        internal bool Driving()
        {
            return Mathf.Abs(DriveInput) > 0.05f;
        }

        /// <summary>Throttle this seat contributes, set every frame by the vehicle tracker (driver input).</summary>
        internal float DriveInput;

        // ---- leaving -----------------------------------------------------------------------------------------------

        /// <summary>Puts the avatar back where vanilla keeps it and restores every IK value.</summary>
        internal void Detach(string why)
        {
            Interior.Mirrors.Recollect(_lv);
            try
            {
                if (_ikOn && _ik != null && _ik.BodyIK != null)
                {
                    var s = _ik.BodyIK.solvers;
                    s.leftHand.IKPositionWeight = Load("lh.p"); s.leftHand.IKRotationWeight = Load("lh.r");
                    s.rightHand.IKPositionWeight = Load("rh.p"); s.rightHand.IKRotationWeight = Load("rh.r");
                    s.leftFoot.IKPositionWeight = Load("lf.p"); s.leftFoot.IKRotationWeight = Load("lf.r");
                    s.rightFoot.IKPositionWeight = Load("rf.p"); s.rightFoot.IKRotationWeight = Load("rf.r");
                    s.spine.IKPositionWeight = Load("spine"); s.lookAt.IKPositionWeight = Load("look"); s.aim.IKPositionWeight = Load("aim");
                    s.pelvis.positionWeight = Load("pelvis.p"); s.pelvis.rotationWeight = Load("pelvis.r");
                    foreach (var kv in _limbs)
                    {
                        kv.Key.bendGoal = kv.Value.goal; kv.Key.bendModifier = kv.Value.mod; kv.Key.bendModifierWeight = kv.Value.w; kv.Key.target = kv.Value.target;
                    }
                    _ik.SetIKActive(false);
                }
                if (_avatar != null)
                {
                    var root = _avatar.transform;
                    // Only a body still hanging under the anchor goes back; one vanilla already moved stays where it is.
                    // A body lent to its NPC for a gunshot (ArmHitbox) also counts as still hanging under the anchor.
                    if (root.parent == _anchor || _armedOut)
                    {
                        _armedOut = false;
                        if (_avatarParent0 != null) root.SetParent(_avatarParent0, false);
                        else Core.Log.Warning("[Seat] " + Name + "'s avatar had no parent before sitting; it stays under the vehicle until vanilla moves it.");
                        root.localPosition = _avatarPos0;
                        root.localRotation = _avatarRot0;
                        root.localScale = _avatarScale0;
                    }
                    else Core.Log.Msg("[Seat] " + Name + "'s avatar was already moved to " + (root.parent != null ? root.parent.name : "the scene root") + ", left there.");
                    // The player left the game from the seat: back to how vanilla keeps the body, hidden.
                    if (Player == null && Npc == null)
                    {
                        _avatar.SetVisible(false);
                        Core.Log.Msg("[Seat] the body left in " + Code + " seat " + SeatIndex + " is hidden, its owner is gone.");
                    }
                }
                if (Player != null && Player.CapCol != null)
                    foreach (var c in _ignored) if (c != null) Physics.IgnoreCollision(Player.CapCol, c, false);
                if (Npc != null && _avatar != null)
                {
                    NpcBodyColliders(true);
                    if (_avatar.Animation != null) _avatar.Animation.SetBool("Sitting", false);
                    // Still in the vehicle (out of range, profile gone): back to how vanilla keeps it, hidden.
                    if (Npc.IsInVehicle) _avatar.gameObject.SetActive(false);
                }
            }
            catch (Exception e) { Core.Log.Error("[Seat] detaching " + Name + " failed: " + e); }
            try { ReleaseGrip(); }
            catch (Exception e) { Core.Log.Error("[Seat] opening " + Name + "'s hands failed: " + e); }
            foreach (var t in new[] { _gripL, _gripR, _footL, _footR, _kneeL, _kneeR, _elbowL, _elbowR, _anchor })
                if (t != null) UnityEngine.Object.Destroy(t.gameObject);
            _anchor = null;
            Core.Log.Msg("[Seat] " + Name + " left " + Code + " seat " + SeatIndex + " (" + why + ").");
            // The anchor is gone, so the NPC no longer counts as seated and vanilla's rule may hand the umbrella back.
            if (Npc != null && why != "world reset") NpcRiders.RefreshUmbrella(Npc, why);
        }

        internal string Describe()
        {
            return Name + " in " + Code + "#" + SeatIndex + " glide " + _glideT.ToString("F2") + " ik " + _ikOn
                + " strokeL " + _strokeL.Fraction.ToString("F2") + (_strokeL.Recovering > 0f ? "r" : "") + " strokeR " + _strokeR.Fraction.ToString("F2") + (_strokeR.Recovering > 0f ? "r" : "")
                + " spin " + _strokeR.SpinDelta.ToString("F1") + " drive " + DriveInput.ToString("F2") + " wheel " + _wheelFollow.ToString("F0")
                + " root " + (_avatar != null ? ProfileJson.F(_frame.InverseTransformPoint(_avatar.transform.position)) : "-");
        }

#if DEBUG
        /// <summary>
        /// Each ankle's side axis and toe direction in seat space. A foot with the sole down has its side axis to the
        /// body's left (x near -1); x near +1 means the foot is rolled over with the sole up.
        /// </summary>
        internal string DescribeFeet()
        {
            if (_ik == null || _ik.BodyIK == null) return Name + ": no body IK";
            var s = _ik.BodyIK.solvers;
            Quaternion seat = Quaternion.Inverse(_frame.rotation * Quaternion.Euler(0f, _seat != null ? _seat.Yaw : 0f, 0f));
            string Side(IKSolverLimb limb, string tag)
            {
                var ankle = limb.bone3 != null ? limb.bone3.transform : null;
                if (ankle == null) return tag + " no ankle";
                string line = tag + " side " + (seat * ankle.right).ToString("F2");
                if (ankle.childCount > 0) line += " toes " + (seat * (ankle.GetChild(0).position - ankle.position).normalized).ToString("F2");
                return line;
            }
            return Name + " in " + Code + "#" + SeatIndex + " feet " + (_seat?.Feet != null ? "rot " + _seat.Feet.Rotation.ToString("F0") + " w " + _seat.Feet.RotationWeight.ToString("F2") : "animator")
                + " | " + Side(s.rightFoot, "R") + " | " + Side(s.leftFoot, "L");
        }
#endif
    }
}
