using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

namespace FPSBase.EditorTools
{
    /// <summary>
    /// Reads the profiler recordings the game's frame-rate probe makes in a development build (perf_spot0.raw ...) and
    /// writes where the time went: per frame on average, each thing's own time and its time with everything it calls,
    /// for the main thread and the render thread. Batch: -executeMethod FPSBase.EditorTools.ProfileReport.Run, with
    /// PROFILE_RAW=file1;file2 and PROFILE_OUT=report.txt.
    /// </summary>
    public static class ProfileReport
    {
        public static void Run()
        {
            var files = (System.Environment.GetEnvironmentVariable("PROFILE_RAW") ?? "").Split(';').Where(f => f.Length > 0).ToArray();
            string outPath = System.Environment.GetEnvironmentVariable("PROFILE_OUT") ?? "Logs/profile_report.txt";
            var sb = new StringBuilder();
            float.TryParse(System.Environment.GetEnvironmentVariable("PROFILE_MIN") ?? "0", out float minMs);
            foreach (var f in files)
            {
                if (!System.IO.File.Exists(f)) { sb.AppendLine($"== {f}: not there"); continue; }
                if (!ProfilerDriver.LoadProfile(f, false)) { sb.AppendLine($"== {f}: couldn't load"); continue; }
                int first = ProfilerDriver.firstFrameIndex, last = ProfilerDriver.lastFrameIndex;
                // (the first few frames of a recording are often half-made)
                first = Mathf.Min(last, first + 3);
                int frames = last - first + 1;
                sb.AppendLine($"== {System.IO.Path.GetFileName(f)}: {frames} frames");
                for (int thread = 0; thread < 64; thread++)
                {
                    string tname = null;
                    var self = new Dictionary<string, double>();
                    var total = new Dictionary<string, double>();
                    var calls = new Dictionary<string, double>();
                    var gcBytes = new Dictionary<string, double>(); var gcCalls = new Dictionary<string, double>();
                    double frameMs = 0; int used = 0;
                    for (int fr = first; fr <= last; fr++)
                    {
                        // (PROFILE_MIN=ms: only the frames that took at least that long)
                        if (minMs > 0f)
                        {
                            using var mv = ProfilerDriver.GetHierarchyFrameDataView(fr, 0, HierarchyFrameDataView.ViewModes.Default, HierarchyFrameDataView.columnTotalTime, false);
                            if (mv == null || !mv.valid || mv.frameTimeMs < minMs) continue;
                        }
                        using var view = ProfilerDriver.GetHierarchyFrameDataView(fr, thread, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnTotalTime, false);
                        if (view == null || !view.valid) break;
                        used++;
                        tname ??= view.threadName;
                        frameMs += view.frameTimeMs;
                        Walk(view, view.GetRootItemID(), self, total, calls, new HashSet<string>(), "(top)", gcBytes, gcCalls);
                    }
                    if (tname == null) { if (used == 0 && thread == 0) { sb.AppendLine("  (no frames that slow)"); } break; }
                    frames = Mathf.Max(1, used);
                    if (tname != "Main Thread" && tname != "Render Thread") continue;
                    sb.AppendLine($"  -- {tname} (frame {frameMs / frames:0.00} ms)");
                    sb.AppendLine("     most time with what it calls:");
                    foreach (var kv in total.OrderByDescending(k => k.Value).Take(70))
                        sb.AppendLine($"       {kv.Value / frames,7:0.000} ms  {kv.Key}  (own {self.GetValueOrDefault(kv.Key) / frames:0.000}, x{calls.GetValueOrDefault(kv.Key) / frames:0.#})");
                    // (Dec 2026) what makes the garbage: each GC.Alloc's bytes and count go to whatever it was made in
                    sb.AppendLine("     most memory made (garbage) in:");
                    foreach (var kv in gcBytes.OrderByDescending(k => k.Value).Take(40))
                        sb.AppendLine($"       {kv.Value / frames / 1024.0,8:0.0} KB  x{gcCalls.GetValueOrDefault(kv.Key) / frames,7:0}  {kv.Key}");
                    sb.AppendLine("     most time of its own:");
                    foreach (var kv in self.OrderByDescending(k => k.Value).Take(45))
                        sb.AppendLine($"       {kv.Value / frames,7:0.000} ms  {kv.Key}");
                }
            }
            System.IO.File.WriteAllText(outPath, sb.ToString());
            Debug.Log("[ProfileReport] written " + outPath);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        static readonly List<int> kids = new();

        static void Walk(HierarchyFrameDataView v, int id, Dictionary<string, double> self, Dictionary<string, double> total, Dictionary<string, double> calls, HashSet<string> above,
            string parent = "(top)", Dictionary<string, double> gcBytes = null, Dictionary<string, double> gcCalls = null)
        {
            var children = new List<int>();
            v.GetItemChildren(id, children);
            foreach (int c in children)
            {
                string n = v.GetItemName(c);
                double t = v.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnTotalTime);
                double s = v.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnSelfTime);
                double k = v.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnCalls);
                if (gcBytes != null && n == "GC.Alloc")
                {
                    gcBytes[parent] = gcBytes.GetValueOrDefault(parent) + v.GetItemColumnDataAsDouble(c, HierarchyFrameDataView.columnGcMemory);
                    gcCalls[parent] = gcCalls.GetValueOrDefault(parent) + k;
                }
                self[n] = self.GetValueOrDefault(n) + s;
                calls[n] = calls.GetValueOrDefault(n) + k;
                bool first = above.Add(n); // (a name inside itself counted once)
                if (first) total[n] = total.GetValueOrDefault(n) + t;
                Walk(v, c, self, total, calls, above, n, gcBytes, gcCalls);
                if (first) above.Remove(n);
            }
        }
    }
}
