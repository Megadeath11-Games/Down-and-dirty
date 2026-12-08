using System.Collections.Generic;
using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.DebugTools
{
    /// <summary>(tests) what parts of a truck touch something solid, by name.</summary>
    public class DitchTouchLog : MonoBehaviour
    {
        public readonly HashSet<string> names = new();
        void OnCollisionStay(Collision c)
        {
            for (int i = 0; i < c.contactCount && names.Count < 12; i++)
            {
                var p = c.GetContact(i);
                names.Add($"{p.thisCollider.name}->{(DigSite.IsSiteCollider(p.otherCollider) ? "ground" : p.otherCollider.name)}");
            }
        }
    }
}
