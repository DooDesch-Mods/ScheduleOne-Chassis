using System;
using System.Linq;
using Chassis.Vehicles;

// Checks for Vehicles/GearMath.cs. Exit code 1 when one fails.
int failed = 0;
void Check(string what, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); if (!ok) failed++; }

var five = new Gearset(new[] { 3.6f, 2.1f, 1.4f, 1f, 0.8f }, 3.5f, 800f, 6500f);
const float Top = 160f;

// Profiles from mods
Check("a normal set is valid", five.Valid);
Check("no gears is not valid", !new Gearset(null, 3f, 800f, 6500f).Valid && !new Gearset(new float[0], 3f, 800f, 6500f).Valid);
Check("a zero, negative or NaN ratio is not valid", new[] { 0f, -1f, float.NaN, float.PositiveInfinity }.All(r => !new Gearset(new[] { 3f, r }, 3f, 800f, 6500f).Valid));
Check("ratios out of order are not valid", !new Gearset(new[] { 1f, 2f, 1.5f }, 3f, 800f, 6500f).Valid && !new Gearset(new[] { 2f, 2f }, 3f, 800f, 6500f).Valid);
Check("a redline below idle is not valid", !new Gearset(new[] { 3f, 1f }, 3f, 800f, 700f).Valid);
Check("no reverse ratio is not valid", !new Gearset(new[] { 3f, 1f }, 0f, 800f, 6500f).Valid);

// Revs
Check("top gear reaches the redline at the top speed", Math.Abs(five.WheelRpm(5, Top, Top) - 6500f) < 1f);
Check("a lower gear turns faster at the same speed", five.WheelRpm(1, 40f, Top) > five.WheelRpm(2, 40f, Top));
Check("neutral has no wheel revs", five.WheelRpm(0, 80f, Top) == 0f);
Check("idles standing still", five.EngineRpm(1, 0f, Top, 0f) == 800f);
Check("neutral revs to the redline on full throttle", five.EngineRpm(0, 0f, Top, 1f) == 6500f);
Check("shown revs never pass the redline", five.EngineRpm(1, Top, Top, 1f) == 6500f);

// Pull
bool within = true, topKeeps = true;
for (float v = 0f; v <= Top * 2f; v += 1f)
{
    for (int g = 1; g <= 5; g++) { float p = five.Pull(g, v, Top); within &= p >= 0f && p <= 1f; }
    if (v >= Top) topKeeps &= five.Pull(5, v, Top) == 1f;
}
Check("pull stays between none and the stock car's", within);
Check("top gear never cuts, also past the top speed (tuned cars)", topKeeps);
Check("first gear pulls away with stock force", five.Pull(1, 0f, Top) == 1f);
Check("pulling away in a high gear is weak but moves", five.Pull(5, 0f, Top) > 0.05f && five.Pull(5, 0f, Top) < 0.4f);
Check("the rev limit cuts the pull", five.Pull(1, Top, Top) == 0f);
Check("neutral does not pull", five.Pull(0, 20f, Top) == 0f);

// Automatic: at a steady load it settles, for ordinary and odd ratio lists
var sets = new[] { five, new Gearset(new[] { 4f, 1f }, 3f, 900f, 7000f), new Gearset(new[] { 1f }, 1f, 800f, 6000f), new Gearset(new[] { 6f, 1.2f, 1.1f, 0.4f }, 3f, 800f, 6500f) };
bool settles = true, inRange = true;
foreach (var s in sets)
    foreach (float load in new[] { 0f, 0.3f, 0.7f, 1f })
        for (float v = 0f; v <= Top * 1.5f; v += 0.5f)
            for (int start = 0; start <= s.Count; start++)
            {
                int a = s.Automatic(start, v, Top, load), b = s.Automatic(a, v, Top, load);
                settles &= a == b; inRange &= a >= 1 && a <= s.Count;
            }
Check("the automatic never hunts at a steady speed and load", settles);
Check("the automatic stays inside the gears", inRange);
Check("a short lift shifts up, and back down at once on the throttle", five.Automatic(2, 40f, Top, 0f, false) > 2 && five.Automatic(five.Automatic(2, 40f, Top, 0f, false), 40f, Top, 1f, true) == 2);
Check("the shortest time in a gear delays a shift up, but not at the rev limit", five.Automatic(2, 40f, Top, 0f, true) == 2 && five.Automatic(1, 60f, Top, 1f, true) > 1);
Check("standing still is first gear", five.Automatic(5, 0f, Top, 0f) == 1);
Check("top speed is top gear", five.Automatic(1, Top, Top, 1f) == 5);
Check("full throttle holds a gear longer", five.Automatic(1, 35f, Top, 1f) < five.Automatic(1, 35f, Top, 0f) || five.Automatic(1, 25f, Top, 1f) < five.Automatic(1, 25f, Top, 0f));
bool strong = true;
int gear = 1;
for (float v = 0f; v <= Top; v += 0.5f) { gear = five.Automatic(gear, v, Top, 1f); strong &= five.Pull(gear, v, Top) > 0.9f; }
Check("full throttle in automatic keeps over 90% of the stock pull", strong);

// Reverse in automatic
Check("S at a standstill is reverse", Gearset.Reverses(false, 0f, -1f));
Check("S while rolling forward only brakes", !Gearset.Reverses(false, 30f, -1f));
Check("W while reversing brakes first, then drives", Gearset.Reverses(true, -20f, 1f) && !Gearset.Reverses(true, -2f, 1f));
Check("letting go keeps the gear", Gearset.Reverses(true, -5f, 0f) && !Gearset.Reverses(false, -1f, 0f));

// What a driver may select
Check("no over-revving downshift", !five.Allows(1, Top, Top) && five.Allows(4, Top * 0.7f, Top));
Check("reverse only when slow", !five.Allows(-1, 40f, Top) && five.Allows(-1, 5f, Top));
Check("no forward gear while reversing fast", !five.Allows(1, -30f, Top) && five.Allows(1, -5f, Top));
Check("neutral always, outside the gears never", five.Allows(0, 200f, Top) && !five.Allows(6, 0f, Top) && !five.Allows(-2, 0f, Top));
Check("keys step R, N, 1, 2 and back", five.Step(-1, 1, 0f, Top) == 0 && five.Step(0, 1, 0f, Top) == 1 && five.Step(1, 1, 0f, Top) == 2 && five.Step(1, -1, 0f, Top) == 0 && five.Step(0, -1, 0f, Top) == -1);
Check("keys stop at both ends", five.Step(5, 1, 50f, Top) == 5 && five.Step(-1, -1, 0f, Top) == -1);
Check("shifting up is never refused, also past the redline", five.Step(1, 1, Top, Top) == 2);
Check("a refused downshift keeps the gear", five.Step(2, -1, 60f, Top) == 2);
Check("from neutral at speed the first gear that fits goes in", five.Step(0, 1, 60f, Top) == 2 && five.Step(0, 1, 70f, Top) == 3 && five.Step(0, 1, Top * 1.5f, Top) == 5);

// Lever
string At(int g, int n, bool manual) { Gearset.Slot(g, n, manual, out float f, out float s); return f + "/" + s; }
Check("five gears and reverse make an H of three lanes", At(1, 5, true) == "1/-1" && At(2, 5, true) == "-1/-1" && At(3, 5, true) == "1/0" && At(5, 5, true) == "1/1" && At(-1, 5, true) == "-1/1" && At(0, 5, true) == "0/0");
Check("no two gears share a slot", Enumerable.Range(1, 8).All(n => Enumerable.Range(-1, n + 2).Select(g => At(g, n, true)).Distinct().Count() == n + 2));
Check("automatic has reverse, neutral and drive only", At(-1, 5, false) == "1/0" && At(1, 5, false) == "-1/0" && At(5, 5, false) == "-1/0");
float fwd = -14f, side = -9f;
bool crossed = true; int steps = 0;
while (!Gearset.MoveLever(ref fwd, ref side, 14f, 0f, 1.3f) && steps++ < 1000) crossed &= side == -9f || side == 0f || fwd == 0f;
Check("second to third goes through neutral and arrives", crossed && fwd == 14f && side == 0f && steps < 100);

// Which hand, seen from the seat: left-hand drive, a right-hand-drive car with the driver 0.34 m right of the stick, turned models
Check("left-hand drive shifts with the right hand", Gearset.HandSide(0f, 0.28f, -0.35f, -0.2f, 0f) == 1f);
Check("right-hand drive shifts with the left hand", Gearset.HandSide(0f, 0.28f, 0.34f, -0.2f, 0f) == -1f);
Check("a stick by the door is taken with that hand", Gearset.HandSide(0.7f, 0.1f, 0.34f, -0.2f, 0f) == 1f);
Check("a model that faces backwards or sideways keeps its sides", Gearset.HandSide(0f, -0.28f, 0.35f, 0.2f, 180f) == 1f && Gearset.HandSide(0f, -0.28f, -0.34f, 0.2f, 180f) == -1f
    && Gearset.HandSide(0.28f, 0f, -0.2f, 0.35f, 90f) == 1f && Gearset.HandSide(0.28f, 0f, -0.2f, -0.34f, 90f) == -1f);

Check("usual names of a gear stick are known", new[] { "GearStick", "gear_lever", "Gear Shift.001", "SHIFTER", "interior_shifter_01", "shift-lever", "StickShift", "Gearstick_LOD0" }.All(Gearset.IsStickName));
Check("other parts are not taken for it", !new[] { "gear", "landing_gear", "gearbox", "shifter_boot", "GearLeverBase", "gear shift console", "paddle_shifter_L", "handbrake_lever", "steering", "stick", "", null }.Any(Gearset.IsStickName));

Console.WriteLine(failed == 0 ? "all passed" : failed + " failed");
return failed == 0 ? 0 : 1;
