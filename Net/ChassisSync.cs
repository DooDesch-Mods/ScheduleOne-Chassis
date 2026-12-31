using System;
using System.Globalization;
using Chassis.Instruments;
using Chassis.Seating;
using Chassis.Tune;
using Chassis.Vehicles;

namespace Chassis.Net
{
    /// <summary>
    /// What travels over <see cref="ChassisNet"/>. Requests go to the host, which checks them and answers with state
    /// for every peer:
    ///   req.drive vehicle sign        -> drive vehicle sign           (driver's stroke direction for the hands)
    ///   req.honk vehicle player flash hold -> honk vehicle hold       (host: player sits inside or owns it)
    ///   req.honk.stop vehicle         -> honk.stop vehicle            (the driver let go of the horn key)
    ///   req.cpwalk officer x y z fx fy fz -> (none)                   (host: officer walks to a driver window, CheckpointHorn)
    ///   req.blink vehicle side        -> blink vehicle side           (-1 left, 1 right, 0 off)
    ///   req.part vehicle name 1|0     -> part vehicle name 1|0        (lid held open)
    ///   req.side vehicle 1|0          -> side vehicle 1|0             (storage opened at the front)
    ///   req.lock vehicle owner 1|0    -> chirp vehicle 1|0, own ...   (host: only the owner)
    ///   req.bought buyer code         -> own ...                      (the next new vehicle of that code is the buyer's)
    ///   req.pedal vehicle thr hb      -> pedal vehicle thr hb         (driver's throttle and handbrake, Pedals)
    ///   req.gear vehicle player gear m -> gear vehicle player gear m  (driver's gear, m 1 = manual, Transmission)
    ///   req.ctl vehicle name player v -> ctl vehicle name v player    (a switch was used, Controls)
    ///   req.trip vehicle              -> odo ...                      (trip back to 0)
    ///                                    odo id,odo,trip;...           (host: odometers once a second, Odometer)
    ///   req.tune vehicle player k v   -> tune vehicle k v             (host: only the owner, Tune.State)
    ///                                    tunes vehicle k=v;k=v         (host: a car's whole tuning)
    ///   req.glove.open / req.glove / req.glove.close -> glove.open, glove, gloves, glove.close (Glovebox)
    ///   req.sync code protocol version player -> hello protocol version player, own, blink, part, side, odo, ctls, gear, pedal,
    ///                                    drive, tunes, gloves          (a client that joined, Peers)
    /// Ids are FishNet object ids; numbers are invariant culture.
    /// </summary>
    internal static class ChassisSync
    {
        internal static void Init()
        {
            ChassisNet.OnRequest = OnRequest;
            ChassisNet.OnState = OnState;
        }

        private static int I(string s) => int.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture);
        private static float Fl(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

        private static void OnRequest(ChassisNet.Msg m)
        {
            switch (m.Op)
            {
                case "req.drive": ChassisNet.ToAll("drive", m.Arg(0), m.Arg(1)); break;
                case "req.honk": Horn.HostHonk(I(m.Arg(0)), I(m.Arg(1)), m.Arg(2) == "1", m.Arg(3) == "1"); break;
                case "req.honk.stop": ChassisNet.ToAll("honk.stop", m.Arg(0)); break;
                case "req.cpwalk": CheckpointHorn.HostWalk(I(m.Arg(0)), new UnityEngine.Vector3(Fl(m.Arg(1)), Fl(m.Arg(2)), Fl(m.Arg(3))), new UnityEngine.Vector3(Fl(m.Arg(4)), Fl(m.Arg(5)), Fl(m.Arg(6)))); break;
                case "req.blink": ChassisNet.ToAll("blink", m.Arg(0), Indicators.Clean(I(m.Arg(1))).ToString(CultureInfo.InvariantCulture)); break;
                case "req.part": ChassisNet.ToAll("part", m.Arg(0), m.Arg(1), m.Arg(2) == "1" ? "1" : "0"); break;
                case "req.side": ChassisNet.ToAll("side", m.Arg(0), m.Arg(1) == "1" ? "1" : "0"); break;
                case "req.lock": Fleet.HostLock(I(m.Arg(0)), m.Arg(1), m.Arg(2) == "1"); break;
                case "req.bought": Fleet.Announce(m.Arg(0), m.Arg(1)); break;
                case "req.pedal": ChassisNet.ToAll("pedal", m.Arg(0), m.Arg(1), m.Arg(2) == "1" ? "1" : "0"); break;
                case "req.reach": Seating.HandReach.HostReach(I(m.Arg(0)), I(m.Arg(1)), m.Arg(2), Fl(m.Arg(3))); break;
                case "req.ctl": Controls.HostUse(I(m.Arg(0)), m.Arg(1), I(m.Arg(2)), Fl(m.Arg(3))); break;
                case "req.gear": Transmission.HostGear(I(m.Arg(0)), I(m.Arg(1)), I(m.Arg(2)), m.Arg(3) == "1"); break;
                case "req.trip": Controls.HostTrip(I(m.Arg(0))); break;
                case "req.tune": State.HostRequest(I(m.Arg(0)), m.Arg(1), m.Arg(2), m.Arg(3)); break;
                case "req.glove.open": Glovebox.HostOpen(I(m.Arg(0)), I(m.Arg(1))); break;
                case "req.glove": Glovebox.HostSet(I(m.Arg(0)), I(m.Arg(1)), I(m.Arg(2)), m.Arg(3)); break;
                case "req.glove.close": Glovebox.HostClose(I(m.Arg(0)), I(m.Arg(1))); break;
                case "req.sync":
                    Core.Log.Msg("[Net] " + m.Arg(0) + " asked for the current vehicle state.");
                    Peers.HostHello(m.Arg(0), m.Arg(1), m.Arg(2), m.Arg(3));
                    Fleet.Broadcast(true);
                    Indicators.HostReplay();
                    Parts.HostReplay();
                    Odometer.Broadcast(true);
                    Controls.HostReplay();
                    Transmission.HostReplay();
                    Pedals.HostReplay();
                    Occupants.HostReplay();
                    State.HostReplay();
                    Glovebox.HostReplay();
                    break;
                default: Core.Log.Warning("[Net] unknown request " + m + ", dropped."); break;
            }
        }

        private static void OnState(ChassisNet.Msg m)
        {
            switch (m.Op)
            {
                case "drive": Occupants.OnDrive(I(m.Arg(0)), Fl(m.Arg(1))); break;
                case "honk": Horn.OnHonk(I(m.Arg(0)), m.Arg(1) == "1"); break;
                case "honk.stop": Horn.OnStop(I(m.Arg(0))); break;
                case "chirp": Horn.OnChirp(I(m.Arg(0)), m.Arg(1) == "1"); break;
                case "blink": Indicators.OnBlink(I(m.Arg(0)), I(m.Arg(1))); break;
                case "part": Parts.OnPart(I(m.Arg(0)), m.Arg(1), m.Arg(2) == "1"); break;
                case "side": Parts.OnStorageEnd(I(m.Arg(0)), m.Arg(1) == "1"); break;
                case "hello": Peers.OnHello(m.Arg(0), m.Arg(1), m.Arg(2)); break;
                case "own": Fleet.ApplyState(m.Arg(0)); break;
                case "pedal": Pedals.OnPedal(I(m.Arg(0)), Fl(m.Arg(1)), m.Arg(2) == "1"); break;
                case "odo": Odometer.OnOdo(m.Arg(0)); break;
                case "reach": Seating.HandReach.OnReach(I(m.Arg(0)), I(m.Arg(1)), m.Arg(2), Fl(m.Arg(3))); break;
                case "gear": Transmission.OnGear(I(m.Arg(0)), I(m.Arg(1)), I(m.Arg(2)), m.Arg(3) == "1"); break;
                case "ctl": Controls.OnUse(I(m.Arg(0)), m.Arg(1), Fl(m.Arg(2)), I(m.Arg(3))); break;
                case "ctls": Controls.OnStates(m.Arg(0)); break;
                case "tune": State.OnTune(I(m.Arg(0)), m.Arg(1), m.Arg(2)); break;
                case "tunes": State.OnTunes(I(m.Arg(0)), m.Arg(1)); break;
                case "glove.open": Glovebox.OnOpen(I(m.Arg(0)), I(m.Arg(1)), m.Arg(2) == "1"); break;
                case "glove": Glovebox.OnSet(I(m.Arg(0)), I(m.Arg(1)), m.Arg(2)); break;
                case "gloves": Glovebox.OnAll(I(m.Arg(0)), m.Arg(1)); break;
                case "glove.close": Glovebox.OnClose(I(m.Arg(0))); break;
                default: Core.Log.Warning("[Net] unknown state " + m + ", dropped."); break;
            }
        }
    }
}
