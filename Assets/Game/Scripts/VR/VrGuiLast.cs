using UnityEngine;

namespace FPSBase.VR
{
    /// <summary>(VR) Runs after every other menu's drawing each repaint: the pointer, then back to the monitor (VrPanel).</summary>
    public class VrGuiLast : MonoBehaviour
    {
        void OnGUI()
        {
            GUI.depth = -32000; // (the lowest: drawn last, over even the loading curtain)
            if (Event.current.type == EventType.Repaint) VrPanel.EndGui();
        }
    }
}
