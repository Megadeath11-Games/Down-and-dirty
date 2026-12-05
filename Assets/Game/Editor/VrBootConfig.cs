using System.IO;
using System.Linq;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace FPSBase.EditorTools
{
    /// <summary>
    /// (Dec 2026) OpenXR asks, in each build's boot.config, to be loaded before the graphics card is set up
    /// ("xrsdk-pre-init-library"). That makes every start of the game look for a VR headset, VR on or not: on a PC
    /// with the Meta (Quest Link) software but no headset plugged in it waited about 6 seconds for it, then gave up.
    /// The game starts the headset itself, later, only when VR is chosen (FPSBase.VR.Vr), and the game picks the
    /// NVIDIA / AMD card of a laptop by itself, so the early look isn't needed: it's taken out of the built game.
    /// </summary>
    public class VrBootConfig : IPostprocessBuildWithReport
    {
        const string Key = "xrsdk-pre-init-library";
        public int callbackOrder => 1000;

        public void OnPostprocessBuild(BuildReport report)
        {
            string exe = report.summary.outputPath;
            if (string.IsNullOrEmpty(exe)) return;
            string data = Path.Combine(Path.GetDirectoryName(exe) ?? "", Path.GetFileNameWithoutExtension(exe) + "_Data");
            string path = Path.Combine(data, "boot.config");
            if (!File.Exists(path)) return;
            var lines = File.ReadAllLines(path);
            var kept = lines.Where(l => !l.StartsWith(Key + "=")).ToArray();
            if (kept.Length == lines.Length) return;
            File.WriteAllText(path, string.Join("\n", kept) + "\n");
            Debug.Log($"[VrBootConfig] the headset isn't looked for at start (took {Key} out of {path})");
        }
    }
}
