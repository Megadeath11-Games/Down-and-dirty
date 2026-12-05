using FPSBase.Core;
using UnityEngine;

namespace FPSBase.VR
{
    /// <summary>Says (twice, it's easy to miss) a few seconds in why the headset didn't start.</summary>
    public class VrNotice : MonoBehaviour
    {
        string text; float at; int told;

        public static void Show(string t)
        {
            var go = new GameObject("VR Notice");
            DontDestroyOnLoad(go);
            var n = go.AddComponent<VrNotice>();
            n.text = t; n.at = Time.unscaledTime + 4f;
        }

        void Update()
        {
            if (Time.unscaledTime < at || GameUI.Instance == null) return;
            GameUI.Toast(text);
            at = Time.unscaledTime + 5f;
            if (++told >= 2) Destroy(gameObject);
        }
    }
}
