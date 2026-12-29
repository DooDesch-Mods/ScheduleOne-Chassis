"""
The cabin with clear windows must not let sunlight reach the ground under the car.

    python under_shadow.py --slot mptest9
    python under_shadow.py --slot mptest9 --only hounddog:1600

Spawns cars with chrome paint on flat ground and takes each one from the side under a low afternoon sun, first with the floor
casting no shadow (before), then with the fix. The second car is a monster truck and needs Marco's Bodyshop. Prints the shot paths; exit code 1 when a car does not spawn or a shot fails.
"""
import argparse
import math
import os
import subprocess
import sys
import time

S1 = "F:/Projects/Mods/Schedule1/Workspace/tools/bridge/s1.py"
X, Y, Z, YAW = -50.8, 0.6, 57.0, 290  # an open street, no trees throwing their own shadows
RIGHT = (math.cos(math.radians(YAW)), -math.sin(math.radians(YAW)))  # the car side, as x and z
RUNS = [("hounddog", ""), ("cheetah", "bodyshop_stance_monster")]


def s1(slot, *args):
    done = subprocess.run([sys.executable, "-I", S1, "--slot", slot] + list(args), capture_output=True, text=True,
                          encoding="utf-8", errors="replace")
    if done.returncode != 0:
        print("s1 %s failed: %s" % (" ".join(args), (done.stdout + done.stderr).strip()[-300:]))
    return done.stdout


def run(slot, cmd):
    out = s1(slot, "run", cmd).strip()
    print("> %s: %s" % (cmd, out[-200:]))
    return out


def shoot(slot, label, times):
    fails = 0
    for hhmm in times:
        s1(slot, "time", hhmm)
        time.sleep(2)
        for side, d in (("right", 4.2), ("left", -4.2)):
            shot = s1(slot, "cam", "shot", "--eye", str(X + RIGHT[0] * d), str(Y + 1.5), str(Z + RIGHT[1] * d),
                      "--target", str(X), str(Y + 0.3), str(Z),
                      "--hud", "hide", "--sight", "off").strip()
            print("%s %s %s: %s" % (label, hhmm, side, " ".join(shot.split())[:200] if shot else "no shot"))
            fails += 0 if shot else 1
    return fails


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--slot", default=os.environ.get("S1_SLOT"))
    ap.add_argument("--only", default=os.environ.get("S1_ONLY"), help="car:hhmm, or S1_ONLY")
    a = ap.parse_args()
    if not a.slot:
        ap.error("--slot or S1_SLOT is needed")
    runs, times = RUNS, ("1600",)
    if a.only:
        car, hhmm = a.only.split(":")
        runs, times = [(car, "")], (hhmm,)
    s1(a.slot, "tp", str(X + 8 * RIGHT[0]), str(Y + 0.5), str(Z + 8 * RIGHT[1]))
    fails = 0
    for car, part in runs:
        run(a.slot, "chassis car remove")
        if "car put:" not in run(a.slot, "chassis car put %s %s %s %s %s" % (car, X, Y, Z, YAW)):
            print("FAIL spawn %s" % car)
            fails += 1
            continue
        time.sleep(4)
        run(a.slot, "chassis tune set paint C0C0C0,chrome")
        if part:
            run(a.slot, "chassis tune part " + part)
        for label, mode in (("before", "off"), ("after", "on")):
            run(a.slot, "chassis interior floorshadow " + mode)
            time.sleep(5)
            fails += shoot(a.slot, "%s %s%s" % (label, car, " " + part if part else ""), times)
    s1(a.slot, "cam", "release")
    run(a.slot, "chassis car remove")
    sys.exit(1 if fails else 0)


if __name__ == "__main__":
    main()
