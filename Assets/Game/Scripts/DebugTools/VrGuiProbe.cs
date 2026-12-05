using UnityEngine;

namespace FPSBase.DebugTools
{
    /// <summary>(VR tests) A red square in the top left corner and a button at the left middle, drawn like the game's menus.</summary>
    public class VrGuiProbe : MonoBehaviour
    {
        public static readonly Rect Square = new(0f, 0f, 120f, 120f);
        public static Rect ButtonRect => new(40f, Screen.height * 0.5f - 60f, 240f, 120f);
        public int clicks;
        Texture2D red;

        void OnGUI()
        {
            GUI.depth = -20000;
            if (red == null) { red = new Texture2D(1, 1); red.SetPixel(0, 0, Color.red); red.Apply(); }
            if (Event.current.type == EventType.Repaint) GUI.DrawTexture(Square, red);
            if (GUI.Button(ButtonRect, "VR TEST")) clicks++;
        }
    }
}
