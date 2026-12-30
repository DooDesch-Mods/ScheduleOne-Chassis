// Copyright (c) 2026 DooDesch. DooDesch API License (see LICENSE.md): you may copy this file unchanged.
using System.Collections.Generic;

namespace Chassis.Api
{
    /// <summary>
    /// The gearbox of a vehicle: gears that shape the pull, an automatic and a manual mode, and a lever the driver's hand
    /// moves. Only vehicles with one have gears; every other vehicle drives as in vanilla.
    /// </summary>
    /// <remarks>
    /// Gears are numbers everywhere in the API: -1 reverse, 0 neutral, 1 and up forward. The gears share out the pull the
    /// vehicle already has: a well-chosen gear pulls like the vehicle without a gearbox, one too high pulls weakly, and one
    /// too low stops pulling at the redline. Top speed, brakes and tuning parts stay as they are.
    /// </remarks>
    /// <example>
    /// <code>
    /// ChassisApi.SetTransmission("shitbox", new TransmissionProfile { Ratios = new[] { 3.6f, 2.0f, 1.35f, 1f } });
    /// </code>
    /// </example>
    public sealed class TransmissionProfile
    {
        /// <summary>The forward gears from first to top, each smaller than the one before.</summary>
        /// <value>
        /// Only their proportions count: top gear reaches <see cref="RedlineRpm"/> at the vehicle's top speed, and a gear
        /// with twice its ratio reaches it at half that speed.
        /// </value>
        public float[] Ratios = { 3.6f, 2.1f, 1.4f, 1f, 0.8f };

        /// <summary>The reverse gear's ratio, for the revs. Reverse pulls as in vanilla.</summary>
        public float ReverseRatio = 3.5f;

        /// <summary>Engine speed standing still, in revolutions per minute.</summary>
        public float IdleRpm = 800f;

        /// <summary>Highest engine speed; every gear but the top one stops pulling here.</summary>
        public float RedlineRpm = 6500f;

        /// <summary>Seconds a shift takes: the pace of the hand and the lever, and without pull when shifting by hand. The automatic keeps pulling.</summary>
        public float ShiftSeconds = 0.35f;

        /// <summary>"both" (the driver switches, automatic at first), "automatic" or "manual".</summary>
        public string Modes = "both";

        /// <summary>The gear lever, or null for none (paddles): the hands stay on the wheel.</summary>
        public LeverProfile Lever = new LeverProfile();
    }

    /// <summary>
    /// A gear lever. The driver's hand nearer to it grips and moves it, going by the seat the driver sits in: the right hand
    /// in a left-hand-drive vehicle, the left hand in a right-hand-drive one.
    /// </summary>
    public sealed class LeverProfile
    {
        /// <summary>Path of the lever below the frame, as in <see cref="GaugeProfile.Path"/>. </summary>
        /// <value>
        /// Empty finds it: the kit part the vanilla cars with the base interior get, or else a part of the model named like a
        /// gear stick (gearstick, gear lever, gear shift, shifter and the like, in any spelling). It has to be an object of its own
        /// to move; without one the hands stay on the wheel. For a stick that is part of a bigger mesh, name an empty object at
        /// its knob: the hand goes there and the stick stays still.
        /// </value>
        /// <remarks>It leans about its own origin when that lies at its foot, and about the foot of its mesh otherwise.</remarks>
        public string Path = string.Empty;

        /// <summary>Middle of the knob in the lever's own space, where the hand closes; zero measures it from the top of the lever's mesh.</summary>
        public Vector3 Knob;

        /// <summary>Degrees the lever leans forwards or back into a gear.</summary>
        public float Throw = 14f;

        /// <summary>Degrees between two neighbouring lanes of the gate.</summary>
        public float Gate = 9f;

        /// <summary>
        /// Lever positions of your own for the manual mode. Gears not listed follow the usual pattern: first forwards on the
        /// left, second behind it, and so on, reverse after the last gear. In automatic mode the lever stands forwards for
        /// reverse, upright for neutral and back for driving.
        /// </summary>
        public List<LeverSlot> Slots = new List<LeverSlot>();
    }

    /// <summary>Where the lever stands in one gear.</summary>
    public sealed class LeverSlot
    {
        /// <summary>-1 reverse, 0 neutral, 1 and up forward.</summary>
        public int Gear;

        /// <summary>Degrees the lever leans forwards from its rest, negative back.</summary>
        public float Forward;

        /// <summary>Degrees the lever leans to the right from its rest, negative left.</summary>
        public float Side;
    }
}
