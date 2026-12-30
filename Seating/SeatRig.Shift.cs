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
                _shiftSide = Vehicles.Gearset.HandSide(at.x, at.z, _seat.Eyes.x, _seat.Eyes.z, _seat.Yaw);
                if (!MeasureArm(s, _shiftSide, out _shiftArm)) return;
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
            LeanFor(s, _shiftArm, wrist, k);
            grip.position = Vector3.Lerp(grip.position, wrist, k);
            grip.rotation = Quaternion.Slerp(grip.rotation, rot, k);
            limb.IKPositionWeight = Mathf.Lerp(limb.IKPositionWeight, 1f, k);
            if (h != null) limb.IKRotationWeight = Mathf.Lerp(limb.IKRotationWeight, 1f, k);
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
