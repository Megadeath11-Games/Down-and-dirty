using UnityEngine;

namespace FPSBase.Vehicles
{
    public partial class DumpPickup
    {
        /// <summary>(Dec 2026, hired drivers) drive it with no one in the cab: `throttle` (-1 back .. 1 forward), `steer` (-1 left .. 1 right);
        /// `hold`: off the gas, the handbrake on (else it coasts).</summary>
        public void AutoDrive(float throttle, float steer, bool hold) { testThrottle = throttle; testSteer = steer; testCoast = !hold; }
        /// <summary>The box up (+1) or down (-1), as the lever in the cab would, with no one in it.</summary>
        public void AutoHoist(float dir, float dt) { if (!Occupied) SetTilt(tilt + dir * tiltSpeed * dt); }
        public Rigidbody Body => rb != null ? rb : rb = GetComponent<Rigidbody>();
    }
}
