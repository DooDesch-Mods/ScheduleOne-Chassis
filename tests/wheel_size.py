"""
Parts with a wheel size: the tyres grow by the part's factor, stay on the ground, and the body rises with them.

    python wheel_size.py --slot mptest5
    python wheel_size.py --slot mptest5 --vehicle cheetah

Spawns the car on flat ground, registers the demo parts, installs demo_big (wheel x1.6, ride +0.2 m) and demo_flat
(ride -0.1 m), takes them off again and measures the tyres and the car's height each time. Prints PASS or FAIL per
check; exit code 1 on any FAIL.
"""
import argparse
import json
import os
import subprocess
import sys
import time

S1 = "F:/Projects/Mods/Schedule1/Workspace/tools/bridge/s1.py"
ROOTS = {"cheetah": "Coupe(Clone)"}
X, Y, Z = 60.0, 4.4, -70.0  # flat terrain
fails = 0


def s1(slot, *args):
    return subprocess.run([sys.executable, "-I", S1, "--slot", slot] + list(args), capture_output=True, text=True,
                          encoding="utf-8", errors="replace").stdout


def check(ok, name, text):
    global fails
    fails += 0 if ok else 1
    print(("PASS " if ok else "FAIL ") + name + ": " + text)


def measure(slot, root):
    """Lowest tyre point over the ground, tyre height, and the body collider's underside over the ground."""
    ground = json.loads(s1(slot, "ground", str(X + 6), str(Z)))["ground"]
    d = json.loads(s1(slot, "find", "", "--kind", "both", "--under", root, "--sort", "none", "-n", "600"))
    near = [o for o in d["objects"] if abs(o["bounds"]["center"][0] - X) < 5 and abs(o["bounds"]["center"][2] - Z) < 5]
    tyres = [o["bounds"] for o in near if o["path"].endswith("/Tire") and o["type"].startswith("MeshRenderer")]
    body = [o["bounds"] for o in near if o["path"].endswith("Main_Collider")]
    if len(tyres) < 4 or not body:
        return None
    return (min(t["min"][1] for t in tyres) - ground, max(t["max"][1] - t["min"][1] for t in tyres), body[0]["min"][1] - ground)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--slot", default=os.environ.get("S1_SLOT"), required="S1_SLOT" not in os.environ)
    ap.add_argument("--vehicle", default="cheetah", choices=sorted(ROOTS))
    a = ap.parse_args()
    root = ROOTS[a.vehicle]
    s1(a.slot, "run", "chassis car remove")
    s1(a.slot, "run", "chassis car put %s %s %s %s 0" % (a.vehicle, X, Y, Z))
    time.sleep(5)
    s1(a.slot, "run", "chassis tune demo")
    stock = measure(a.slot, root)
    if stock is None:
        check(False, a.vehicle, "tyres or body not found")
        sys.exit(1)
    for part, size, ride in (("demo_big", 1.6, 0.2), ("demo_flat", 1.0, -0.1), (None, 1.0, 0.0)):
        s1(a.slot, "run", "chassis tune part " + part if part else "chassis tune remove demo_height")
        time.sleep(4)
        m = measure(a.slot, root)
        name = "%s %s" % (a.vehicle, part or "stock again")
        if m is None:
            check(False, name, "tyres or body not found")
            continue
        # The boxes of turned wheels reach a little further than the wheels, so the stock car is the measure.
        check(abs(m[0] - stock[0]) < 0.03, name + " tyres on the ground", "%+.3f m against stock" % (m[0] - stock[0]))
        check(abs(m[1] / stock[1] - size) < 0.08, name + " tyre size", "x%.2f, expected x%.2f" % (m[1] / stock[1], size))
        want = ride + stock[1] / 2 * (size - 1)
        check(abs(m[2] - stock[2] - want) < 0.04, name + " body height", "%+.3f m, expected %+.3f m" % (m[2] - stock[2], want))
    s1(a.slot, "run", "chassis car remove")
    sys.exit(1 if fails else 0)


if __name__ == "__main__":
    main()
