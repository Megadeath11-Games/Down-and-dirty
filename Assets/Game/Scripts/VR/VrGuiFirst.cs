using UnityEngine;

namespace FPSBase.VR
{
    /// <summary>(VR) Runs before every other menu's drawing each repaint: they draw into the VR panel's picture (VrPanel).</summary>
    public class VrGuiFirst : MonoBehaviour
    {
        void OnGUI()
        {
            GUI.depth = 32000; // (the highest: drawn first)
            if (Event.current.type == EventType.Repaint) VrPanel.BeginGui();
        }
    }
}
