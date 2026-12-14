"""
Shot from the driver seat in first person damages the NPC it hits, with any mod set (#128).

Gets into a vanilla car with a pistol, switches to first person, puts the nearest NPC 8 m ahead and fires. Prints PASS or
FAIL per check: the NPC takes damage, and the bullet's cast reaches the NPC (its hitbox colliders are on the ray).

    python seat_shot.py --slot mptest5 --label big
    python seat_shot.py --slot mptest5 --pre "siesta cosmetic" --pre "siesta deep"   # console commands before the shot

Needs a Debug build of Chassis in the slot and a loaded save. The car is removed at the end.
"""
import argparse
import os
import re
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mirrors import Run, SPOT, YAW  # noqa: E402

GUN = "m1911"
MAG = "m1911mag"


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--slot", required=True)
    ap.add_argument("--label", default="run")
    ap.add_argument("--vehicle", default="shitbox", help="vanilla vehicle code")
    ap.add_argument("--pre", action="append", default=[], help="console command run before the shot")
    ap.add_argument("--npcs", type=int, default=3, help="how many rounds without --who (the nearest NPC each time)")
    ap.add_argument("--who", action="append", default=[], help="part of an NPC name; one round per name")
    a = ap.parse_args()
    code = a.vehicle.lower()
    r = Run(a.slot, "seatshot-" + a.label)
    g = r.g

    def say(cmd, key, settle_ms=500):
        return r.say(cmd, key, settle_ms=settle_ms)

    def hp():
        said = say("chassis items hp", "items hp")
        m = re.search(r"health (\d+)", said[-1]) if said else None
        return int(m.group(1)) if m else -1

    def press(what, settle_ms):
        say("chassis items notice", "items notice", settle_ms=200)
        say("chassis items press " + what, "items press", settle_ms=settle_ms)

    start = r.mark()
    g.world("teleport", {"x": SPOT[0], "y": SPOT[1], "z": SPOT[2], "yaw": YAW}, timeout_ms=8000)
    g.world("set_time", {"time": 1200}, timeout_ms=8000)
    time.sleep(1.0)
    g.run("give %s 1" % GUN, settle_ms=800, max_wait_ms=6000)
    g.run("give %s 6" % MAG, settle_ms=800, max_wait_ms=6000)
    g.run("spawnvehicle " + code, settle_ms=3000, max_wait_ms=8000)
    entered = say("chassis car enter " + code, "car enter", settle_ms=2500)
    r.check("got into the " + code, any("driver" in l for l in entered), entered[-1] if entered else "no answer")
    say("chassis items pick " + GUN, "items slot", settle_ms=1500)
    view = say("chassis view 0", "view=")
    r.check("first person on", any("first person" in l for l in view), view[-1] if view else "no answer")
    time.sleep(1.0)
    for cmd in a.pre:
        done = r.say(cmd, "", settle_ms=800)
        r.note("pre: %s -> %s" % (cmd, done[-1] if done else "no answer"))

    # Each round puts the NPC nearest to the car 8 m ahead (a different one each time, so a hidden or culled NPC is
    # not the only one tried) and fires until it is hit or three shots are out.
    seen = set()
    rounds = a.who or [None] * a.npcs
    for n, want in enumerate(rounds):
        aim = say("chassis items target 8" + (" " + want if want else ""), "items target", settle_ms=800)
        line = aim[-1] if aim else "no answer"
        who = re.search(r"npc (\S+)", line)
        name = who.group(1) if who else "?"
        r.note("round %d: %s" % (n + 1, line))
        say("chassis items track", "items track", settle_ms=300)
        time.sleep(1.5)
        say("chassis items aimfix", "items aimfix", settle_ms=300)
        ray = say("chassis items ray", "items ray", settle_ms=600)
        ray_line = ray[-1] if ray else "no ray"
        r.check("round %d (%s): the bullet's cast reaches the NPC" % (n + 1, name), "bullet stops at aimed npc" in ray_line, ray_line)
        before = hp()
        press("secondary 600", 300)
        time.sleep(2.0)
        after = before
        for _ in range(3):
            press("primary 2", 800)
            time.sleep(0.6)
            after = hp()
            if 0 <= after < before:
                break
            say("chassis items aimfix", "items aimfix", settle_ms=300)
            time.sleep(0.8)
        say("chassis items track off", "items track", settle_ms=300)
        r.check("round %d (%s): the shot damages the NPC" % (n + 1, name), before > 0 and 0 <= after < before, "health %d -> %d" % (before, after))
        seen.add(name)
        # Release the aim so the next round starts clean, and give the NPC time to go down or run.
        press("secondary 1", 200)
        time.sleep(1.0)

    errors = r.lines(start, r"\[Chassis\].*(Exception|\[Error\]|ERROR)|Exception.*Chassis|\[Items\].*failed")
    r.check("no Chassis exception or item error", not errors, errors[0] if errors else "")
    say("chassis items exit", "items exit", settle_ms=2500)
    gone = say("chassis car remove", "car remove", settle_ms=3500)
    r.note("removed: " + (gone[-1] if gone else "no answer"))
    return r.summary()


if __name__ == "__main__":
    sys.exit(main())
