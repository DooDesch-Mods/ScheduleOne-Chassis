namespace Chassis.Seating
{
    /// <summary>
    /// The driver's hand on the gear lever. While <see cref="Vehicles.Transmission"/> wants the lever in another slot, the
    /// hand nearer to it leaves its grip, closes around the knob, moves with it and goes back. As the switch reach, it runs
    /// on top of the normal grip, on every peer and in first person alike. Shifts in quick succession keep the hand there.
    /// </summary>
    internal sealed partial class SeatRig
    {
        private Vehicles.Transmission.Lever _shiftLever;
        private float _shiftK, _shiftSide;   // 0 on the grip, 1 on the knob
        private Arm _shiftArm;

        /// <summary>Roughly the seconds the body takes to lean to the lever and, slower, to sit up again.</summary>
        private const float LeanIn = 0.12f, LeanOut = 0.28f;
        /// <summary>
        /// The view goes only part of the way, a few centimetres at most and slower than the body: a view that swings with
        /// every shift makes players sick. That holds for a look at the road; see <see cref="FirstPersonView.LookOff"/>.
        /// </summary>
        private const float ViewShare = 0.5f, ViewMost = 0.03f, ViewSeconds = 0.25f;
        /// <summary>
        /// The further the player looks away from the road, in degrees, the more of the way the view goes: looking down
        /// at the lever, a view left behind sees into the open neck.
        /// </summary>
        private const float RoadLook = 12f, LeverLook = 50f, LeverShare = 0.8f;
        private Vector3 _view, _viewVel;
        private Vector3 _lean, _leanTo, _leanVel;   // of the chest, in the frame's space
        private Transform _chest;
        private Vector3 _chestAt;                   // sitting still, in the frame's space
        private Quaternion _chestRot;
        private bool _chestKnown, _leanLogged;
        private float _leanMost, _viewMost;

        /// <summary>
        /// How far the view follows the lean to the lever, in the frame's space. First person has no head to show: left
        /// behind entirely, the view would look down on the bare neck.
        /// </summary>
        internal Vector3 ViewLean { get; private set; }

        /// <summary>The hand holds the knob, so the lever may move.</summary>
        internal bool OnKnob => _shiftLever != null && _shiftK >= 1f;

        /// <summary>The hands of this body are placed at all, so one can go to the lever.</summary>
        internal bool HandsPlaced => _ikOn && !IsPusher && _seat?.Hands != null;

        /// <summary>In <see cref="Pose"/>, after the switch reach: moves the hand to the knob, with it, and back.</summary>
        private void ApplyShift(BipedIKSolvers s, bool holdsItem, float dt)
        {
            var want = Player != null && _lv != null ? Vehicles.Transmission.Wanted(_lv, Player) : null;
            if (want == null && _shiftLever == null) return;
            if (want != null && want != _shiftLever)
            {
                // Still climbing in: the arms are not where they will be.
                if (_glideT < 1f) return;
                Vector3 at = _frame.InverseTransformPoint(want.T.TransformPoint(want.Knob));
                float side = Vehicles.Gearset.HandSide(at.x, at.z, _seat.Eyes.x, _seat.Eyes.z, _seat.Yaw);
                // Shifting again before the body sat up: the arm as it was sitting still counts, or the lean would grow.
                if ((_lean == Vector3.zero || side != _shiftSide) && !MeasureArm(s, side, out _shiftArm)) return;
                _shiftSide = side;
                EnsureHands();
                _shiftLever = want;
                _shiftK = 0f;
            }
            var lever = _shiftLever;
            var limb = _shiftSide > 0f ? s.rightHand : s.leftHand;
            Transform grip = _shiftSide > 0f ? _gripR : _gripL;
            HandRig h = _shiftSide > 0f ? _handR : _handL;
            if (lever.T == null || limb == null || grip == null) { _shiftLever = null; _shiftK = 0f; return; }

            bool busy = Reaching(_shiftSide) || (holdsItem && _shiftSide > 0f);
            _shiftK = want != null && !busy ? Mathf.Min(1f, _shiftK + dt / (lever.Seconds * Vehicles.Transmission.Phase)) : _shiftK - dt / ReachBack;
            if (_shiftK <= 0f) { _shiftLever = null; _shiftK = 0f; return; }
            float k = Mathf.SmoothStep(0f, 1f, _shiftK);

            Quaternion seatRot = _frame.rotation * Quaternion.Euler(0f, _seat.Yaw, 0f);
            Vector3 knob = lever.T.TransformPoint(lever.Knob);
            Quaternion rot = grip.rotation;
            Vector3 wrist = knob - seatRot * new Vector3(0f, 0f, 0.09f);
            if (h != null)
            {
                // From above and behind: palm on the knob, fingers forwards over it, the thumb on the inside.
                Vector3 fingers = seatRot * new Vector3(0f, -0.5f, 0.87f);
                rot = Quaternion.LookRotation(fingers, seatRot * (Vector3.left * _shiftSide)) * Quaternion.Inverse(Quaternion.LookRotation(h.Fingers, h.Knuckles));
                wrist = h.FistSeen ? knob - rot * h.Fist : knob + seatRot * Vector3.up * PalmHalf - rot * (h.Fingers * GripAt);
            }
            if (want != null && !busy) _leanTo = LeanNeeded(_shiftArm, wrist);
            grip.position = Vector3.Lerp(grip.position, wrist, k);
            grip.rotation = Quaternion.Slerp(grip.rotation, rot, k);
            limb.IKPositionWeight = Mathf.Lerp(limb.IKPositionWeight, 1f, k);
            if (h != null) limb.IKRotationWeight = Mathf.Lerp(limb.IKRotationWeight, 1f, k);
        }

        /// <summary>The way the chest has to go so the shoulder comes near enough; it swings less than the shoulder above it.</summary>
        private Vector3 LeanNeeded(Arm arm, Vector3 wrist)
        {
            Vector3 way = _frame.InverseTransformPoint(wrist) - arm.Shoulder;
            // In first person the arm stretches almost all the way, so the body and the view move less.
            float excess = way.magnitude - arm.Length * (LocalView ? 0.995f : 0.97f);
            if (excess <= 0f) return Vector3.zero;
            float shoulder = (arm.Shoulder - arm.Base).magnitude, chest = (arm.Top - arm.Base).magnitude;
            float share = chest > 0.01f && shoulder > chest ? chest / shoulder : 1f;
            return way.normalized * (Mathf.Min(excess, LeanMax) * share);
        }

        /// <summary>
        /// In <see cref="Pose"/>, after <see cref="ApplyShift"/>: the upper body eases towards the lever and back, on its own
        /// time, so quick shifts do not rock it. The bones still hold last frame's pose, which tells how far the eyes went.
        /// </summary>
        private void ApplyLean(BipedIKSolvers s, float dt)
        {
            Vector3 to = _leanTo;
            _leanTo = Vector3.zero;
            bool local = LocalView;
            bool still = _lean == Vector3.zero;
            if (local) FollowChest(still, dt);
            else _view = _viewVel = Vector3.zero;
            if (still && to == Vector3.zero) return;

            _lean = Vector3.SmoothDamp(_lean, to, ref _leanVel, to == Vector3.zero ? LeanOut : LeanIn, float.PositiveInfinity, dt);
            _leanMost = Mathf.Max(_leanMost, _lean.magnitude);
            if (to == Vector3.zero && _lean.magnitude < 0.0005f)
            {
                _lean = _leanVel = Vector3.zero;
                if (_leanLogged || !local) return;
                _leanLogged = true;
                Core.Log.Msg("[Gears] " + Name + " leaned " + _leanMost.ToString("F3") + " m to the lever, the view went along by " + _viewMost.ToString("F3") + " m.");
                return;
            }
            // A hand on its way to a switch moves the same spine target; the lean to the lever would overwrite it.
            if (_reachB != null) return;
            _ik.BodyIK.SetSpinePosition(_frame.TransformPoint(_shiftArm.Top + _lean));
            s.spine.IKPositionWeight = Mathf.Max(s.spine.IKPositionWeight, LeanWeight * LeanShare);
        }

        /// <summary>0 upright to 1: takes the spine over without a jerk in the first and last centimetre.</summary>
        private float LeanShare => Mathf.Clamp01(_lean.magnitude / 0.01f);

        private bool LocalView => Player != null && Player.IsLocalPlayer && FirstPersonView.Active;

        /// <summary>The eyes sit on the chest as on a stick; the view eases after a part of where they went, and back.</summary>
        private void FollowChest(bool still, float dt)
        {
            if (_chest == null)
            {
                var spine = _ik.BodyIK.references.spine;
                _chest = spine != null && spine.Length > 0 ? spine[spine.Length - 1] : null;
                if (_chest == null) return;
            }
            Vector3 at = _frame.InverseTransformPoint(_chest.position);
            Quaternion rot = Quaternion.Inverse(_frame.rotation) * _chest.rotation;
            Vector3 to = Vector3.zero, went = Vector3.zero;
            if (still) { _chestAt = at; _chestRot = rot; _chestKnown = true; }
            else if (_chestKnown)
            {
                Vector3 eyes = at + rot * Quaternion.Inverse(_chestRot) * (_seat.Eyes - _chestAt);
                went = Vector3.ClampMagnitude(eyes - _seat.Eyes, LeanMax) * LeanShare;
                to = Vector3.ClampMagnitude(went * ViewShare, ViewMost);
            }
            _view = Vector3.SmoothDamp(_view, to, ref _viewVel, ViewSeconds, float.PositiveInfinity, dt);
            ViewLean = Vector3.Lerp(_view, went * LeverShare, Mathf.InverseLerp(RoadLook, LeverLook, FirstPersonView.LookOff));
            _viewMost = Mathf.Max(_viewMost, ViewLean.magnitude);
        }

        /// <summary>Whether a hand's fingers are closed: around the rim or around the knob, open on the way between them.</summary>
        private bool Closes(float side)
        {
            if (!_ikOn || !Alive || Reaching(side)) return false;
            if (_shiftLever == null || _shiftSide != side) return _rimGrip;
            return _shiftK > 0.85f || (_rimGrip && _shiftK < 0.1f);
        }
    }
}
