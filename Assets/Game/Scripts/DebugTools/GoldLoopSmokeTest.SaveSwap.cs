using System.Collections;
using System.IO;
using UnityEngine;

namespace FPSBase.DebugTools
{
    public partial class GoldLoopSmokeTest
    {
        /// <summary>(Dec 10 2026) the user's multiplayer world "My claim" was found only in "My claim.ddsave.bak", the main file an old
        /// single player world from Nov 18: how File.Replace swaps a save in here, on its own and on another core, over and over.</summary>
        IEnumerator SaveSwapTests()
        {
            string dir = Path.Combine(Application.temporaryCachePath, "saveswap"); Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "world.ddsave");
            foreach (var f in Directory.GetFiles(dir)) File.Delete(f);
            File.WriteAllText(path, "v0");
            string Read(string p) => File.Exists(p) ? File.ReadAllText(p) : "(none)";
            for (int i = 1; i <= 4; i++)
            {
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, "v" + i);
                bool alongside = i % 2 == 0; string err = null;
                void Swap()
                {
                    try { File.Replace(tmp, path, path + ".bak", true); }
                    catch (System.Exception e) { err = e.GetType().Name + ": " + e.Message; }
                }
                if (alongside) { var t = System.Threading.Tasks.Task.Run(Swap); while (!t.IsCompleted) yield return null; } else Swap();
                log.AppendLine($"INFO  save swap {i} ({(alongside ? "on another core" : "in the frame")}): main {Read(path)}, .bak {Read(path + ".bak")}, .tmp {Read(tmp)}{(err != null ? ", " + err : "")}");
                Check(Read(path) == "v" + i && Read(path + ".bak") == "v" + (i - 1) && !File.Exists(tmp), $"save {i}: the new one's the world's file, the last one its .bak");
            }
        }
    }
}
