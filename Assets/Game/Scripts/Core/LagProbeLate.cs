using System.Collections;
using UnityEngine;

namespace FPSBase.Core
{
    /// <summary>
    /// The lag log's stopwatch after every other script: the end of each physics step's scripts (then the physics
    /// engine runs, timed until the step's end), and the end of the frame's scripts (Update, coroutines, animation
    /// and LateUpdate). What's left of a frame after that is drawing it and waiting on the graphics card.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public class LagProbeLate : MonoBehaviour
    {
        static readonly WaitForFixedUpdate afterStep = new WaitForFixedUpdate();

        IEnumerator Start()
        {
            // (a WaitForFixedUpdate resumes after the physics engine and its collision callbacks)
            while (true)
            {
                yield return afterStep;
                if (LagTiming.PhysicsStart > 0) LagTiming.PhysicsMs += LagTiming.Now - LagTiming.PhysicsStart;
                LagTiming.PhysicsStart = 0;
            }
        }

        void FixedUpdate()
        {
            double now = LagTiming.Now;
            if (LagTiming.FixedScriptsStart > 0) LagTiming.FixedScriptsMs += now - LagTiming.FixedScriptsStart;
            LagTiming.FixedScriptsStart = 0;
            LagTiming.PhysicsStart = now;
        }

        void LateUpdate()
        {
            if (LagTiming.UpdateStart > 0) LagTiming.UpdateMs += LagTiming.Now - LagTiming.UpdateStart;
            LagTiming.UpdateStart = 0;
        }
    }
}
