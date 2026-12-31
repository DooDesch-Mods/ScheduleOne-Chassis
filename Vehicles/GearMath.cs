using System;

namespace Chassis.Vehicles
{
    /// <summary>
    /// The arithmetic of a gearbox, free of Unity so tests/Gears can run it: revs, how much of the stock car's pull a gear
    /// gives, when the automatic shifts and which gears a driver may select. Gears are -1 reverse, 0 neutral, 1 and up.
    /// </summary>
    internal sealed class Gearset
    {
        /// <summary>Reverse and first need the car this slow, in km/h, when it rolls the other way.</summary>
        internal const float SlowKmh = 10f;
        /// <summary>From here down the car counts as standing for a change of direction; vanilla's own pedal test uses the same speed.</summary>
        internal const float StandKmh = 4f;
        /// <summary>A gear this much weaker than the best one still pulls like the stock car, so a well-timed shift costs nothing.</summary>
        private const float Forgiving = 1.3f;

        private readonly float[] _ratios;
        private readonly float _idle, _redline;

        internal Gearset(float[] ratios, float reverse, float idle, float redline)
        {
            _ratios = ratios ?? new float[0];
            _idle = idle;
            _redline = redline;
            Valid = _ratios.Length > 0 && Positive(reverse) && Positive(idle) && Positive(redline) && redline > idle;
            for (int i = 0; i < _ratios.Length; i++) Valid &= Positive(_ratios[i]) && (i == 0 || _ratios[i] < _ratios[i - 1]);
            Reverse = reverse;
        }

        internal readonly bool Valid;
        internal readonly float Reverse;
        internal int Count => _ratios.Length;

        private static bool Positive(float f) => f > 0f && !float.IsInfinity(f);

        private float Ratio(int gear) => gear < 0 ? Reverse : gear == 0 ? 0f : _ratios[gear - 1];

        /// <summary>The revs the wheels force on the engine; top gear reaches the redline at the car's top speed.</summary>
        internal float WheelRpm(int gear, float kmh, float topKmh) =>
            _redline * Math.Abs(kmh) / Math.Max(topKmh, 1f) * Ratio(gear) / _ratios[_ratios.Length - 1];

        /// <summary>The revs to show and hear. In gear the clutch slips a little on throttle, in neutral the engine revs freely.</summary>
        internal float EngineRpm(int gear, float kmh, float topKmh, float throttle)
        {
            float free = _idle + (_redline - _idle) * Math.Min(Math.Abs(throttle), 1f) * (gear == 0 ? 1f : 0.25f);
            return Math.Min(Math.Max(free, WheelRpm(gear, kmh, topKmh)), _redline);
        }

        /// <summary>The share of the stock car's pull a forward gear gives at this speed, 0 to 1. Only top gear has no rev limit.</summary>
        internal float Pull(int gear, float kmh, float topKmh)
        {
            if (gear < 1 || (gear < Count && WheelRpm(gear, kmh, topKmh) >= _redline)) return 0f;
            float best = 0f;
            for (int g = 1; g <= Count; g++)
                if (g == Count || WheelRpm(g, kmh, topKmh) < _redline) best = Math.Max(best, Force(g, kmh, topKmh));
            return Math.Min(1f, Force(gear, kmh, topKmh) / best * Forgiving);
        }

        /// <summary>Force at the wheels: the ratio, times an engine that fades over the last fifth of its revs.</summary>
        private float Force(int gear, float kmh, float topKmh)
        {
            float revs = Math.Min(WheelRpm(gear, kmh, topKmh) / _redline, 1f);
            return Ratio(gear) * (1f - Math.Max(0f, revs - 0.8f) * 2f);
        }

        /// <summary>
        /// The forward gear the automatic wants. It shifts down at three quarters of the revs it shifts up at, compared in
        /// the same gear, so it cannot go back and forth at a steady speed.
        /// </summary>
        internal int Automatic(int gear, float kmh, float topKmh, float load)
        {
            float up = _redline * (0.4f + 0.55f * Math.Min(Math.Abs(load), 1f)), down = up * 0.75f;
            gear = Math.Max(1, Math.Min(gear, Count));
            while (gear < Count && WheelRpm(gear, kmh, topKmh) > up) gear++;
            while (gear > 1 && WheelRpm(gear - 1, kmh, topKmh) < down) gear--;
            return gear;
        }

        /// <summary>
        /// The same with the shortest time in a gear still running (<paramref name="hold"/>): it delays a shift up, but not one
        /// down for a driver who is back on the throttle, and never holds the car at the rev limit.
        /// </summary>
        internal int Automatic(int gear, float kmh, float topKmh, float load, bool hold)
        {
            int want = Automatic(gear, kmh, topKmh, load);
            return hold && want > gear && Pull(gear, kmh, topKmh) > 0f ? gear : want;
        }

        /// <summary>Whether the automatic is in reverse: the pedal picks the direction once the car (almost) stands.</summary>
        internal static bool Reverses(bool now, float kmh, float pedal)
        {
            if (pedal < -0.05f && kmh < StandKmh) return true;
            if (pedal > 0.05f && kmh > -StandKmh) return false;
            return now;
        }

        /// <summary>Whether a gear may be selected at this speed: no over-revving and no change of direction while moving.</summary>
        internal bool Allows(int gear, float kmh, float topKmh)
        {
            if (gear < -1 || gear > Count) return false;
            if (gear == 0) return true;
            if (gear < 0) return kmh < SlowKmh;
            return kmh > -SlowKmh && (gear == Count || WheelRpm(gear, kmh, topKmh) < _redline);
        }

        /// <summary>
        /// Where the lever stands in a gear: forward -1 to 1, side in lanes from the middle. By hand the usual pattern, first
        /// forwards on the left and reverse after the last gear; automatic is one lane with reverse, neutral and drive.
        /// </summary>
        internal static void Slot(int gear, int count, bool manual, out float forward, out float side)
        {
            forward = side = 0f;
            if (gear == 0) return;
            if (!manual) { forward = gear < 0 ? 1f : -1f; return; }
            int place = gear < 0 ? count : gear - 1;
            forward = place % 2 == 0 ? 1f : -1f;
            side = place / 2 - (count / 2) * 0.5f;
        }

        /// <summary>
        /// The hand nearer to the lever, 1 right or -1 left, from where the driver really sits and faces: the right hand in a
        /// left-hand-drive car, the left hand in a right-hand-drive one. Positions and the seat's yaw (degrees) are the frame's.
        /// </summary>
        internal static float HandSide(float leverX, float leverZ, float seatX, float seatZ, float yaw)
        {
            double a = yaw * Math.PI / 180.0;
            return (leverX - seatX) * Math.Cos(a) - (leverZ - seatZ) * Math.Sin(a) >= 0.0 ? 1f : -1f;
        }

        private static readonly string[] _stick = { "gearstick", "gearlever", "gearshift", "shifter", "shiftlever", "shiftstick", "stickshift" };
        private static readonly string[] _notStick = { "boot", "base", "gate", "plate", "console", "housing", "surround", "paddle" };

        /// <summary>Whether a part of a model is named like a gear stick, in whatever spelling.</summary>
        internal static bool IsStickName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            name = name.ToLowerInvariant().Replace("_", "").Replace("-", "").Replace(" ", "");
            return Array.Exists(_stick, name.Contains) && !Array.Exists(_notStick, name.Contains);
        }

        /// <summary>One step of the lever through the gate: out of its lane, across, and in. True once it is there.</summary>
        internal static bool MoveLever(ref float forward, ref float side, float toForward, float toSide, float step)
        {
            if (side == toSide) forward = Toward(forward, toForward, step);
            else if (forward != 0f) forward = Toward(forward, 0f, step);
            else side = Toward(side, toSide, step);
            return side == toSide && forward == toForward;
        }

        private static float Toward(float from, float to, float step) => Math.Abs(to - from) <= step ? to : from + Math.Sign(to - from) * step;

        /// <summary>The gear after the shift up (1) or shift down (-1) key; the current one when the shift is refused.</summary>
        internal int Step(int gear, int direction, float kmh, float topKmh)
        {
            int to = gear + direction;
            if (to > Count || to < -1) return gear;
            if (direction > 0 && gear >= 1) return to;
            // Out of neutral at speed: the lowest gear that does not over-rev.
            if (direction > 0 && gear == 0) while (to < Count && kmh > 0f && !Allows(to, kmh, topKmh)) to++;
            return Allows(to, kmh, topKmh) ? to : gear;
        }
    }
}
