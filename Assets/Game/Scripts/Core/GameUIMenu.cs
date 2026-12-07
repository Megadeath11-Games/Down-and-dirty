using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using MT = FPSBase.UI.MenuTheme;

namespace FPSBase.Core
{
    /// <summary>
    /// The main menu (shown when the game starts and after "Quit to main menu"): Single Player (a new world or a
    /// saved one) and Multiplayer (host a new or saved world over Steam, or join a friend). Also the pause menu's
    /// Save World row.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>The main menu is up (the world waits behind it).</summary>
        public bool InMainMenu => menuOpen;
        bool menuOpen;
        enum MenuScreen { Main, Single, Multi, Blog, Options }
        MenuScreen screen;
        string newWorldName = "My claim";
        FPSBase.World.MapSettings newMap = FPSBase.World.MapSettings.Default;
        string newSeed;
        string menuMessage;
        bool loading;
        string confirmDelete;
        Vector2 menuScroll;
        List<SaveGame.Info> saves;
        SaveGame.Mode savesMode;
        bool hostAfterLoad;

        // pause menu: saving
        string saveName;
        string saveMessage;
        float saveMessageUntil;
        bool confirmQuitToMenu;

        // ------------------------------------------------------------------ autosave

        /// <summary>Seconds between autosaves while playing.</summary>
        public const float AutoSaveEvery = 300f;
        float nextAutoSave = -1f;
        static int autoSaveOffState; // 0 = not checked yet, 1 = off, 2 = on
        static bool autoSaveOff
        {
            get
            {
                // (the automated runs don't save)
                if (autoSaveOffState == 0)
                {
                    var args = System.Environment.GetCommandLineArgs();
                    autoSaveOffState = Application.isBatchMode || System.Array.IndexOf(args, "-menushot") >= 0 || System.Array.IndexOf(args, "-loadshot") >= 0 || System.Array.IndexOf(args, "-vehshot") >= 0 || System.Array.IndexOf(args, "-allocprobe") >= 0 || System.Array.IndexOf(args, "-smoke") >= 0 ? 1 : 2;
                }
                return autoSaveOffState == 1;
            }
        }

        /// <summary>
        /// The world to save into without asking: the one loaded or last saved, else the name typed in the pause
        /// menu, else "Autosave". Null when this player can't save (in a friend's world).
        /// </summary>
        string AutoSaveName()
        {
            var net = FPSBase.Net.NetSession.Instance;
            if (FPSBase.Net.NetSession.InSession && net != null && !net.IsHost) return null;
            string n = SaveGame.CurrentName;
            if (string.IsNullOrWhiteSpace(n)) n = saveName;
            return string.IsNullOrWhiteSpace(n) ? "Autosave" : n.Trim();
        }

        /// <summary>Saves the world being played (quietly). Returns null when saved, else why not.</summary>
        string SaveNow(string why)
        {
            if (autoSaveOff || menuOpen || loading) return "not playing";
            string name = AutoSaveName();
            if (name == null) return "in a friend's world";
            var mode = SaveGame.ModeFor(name, FPSBase.Net.NetSession.InSession);
            // (an autosave while playing: gathered in this frame, squeezed and written alongside; any other is whole before it returns)
            bool alongside = why == "autosave";
            string err = SaveGame.Save(name, mode, alongside);
            if (!alongside) SaveGame.WaitForWrite();
            if (err == null) { saveName = name; Debug.Log($"[Save] {why}: saved \"{name}\" ({SaveGame.LastGatherMs:0} ms in the frame{(alongside ? ", the file written alongside" : $", {SaveGame.LastWriteMs:0} ms writing the file")}{(SaveGame.LastParts.Length > 0 ? ": " + SaveGame.LastParts : "")})"); }
            else Debug.LogWarning($"[Save] {why}: couldn't save: {err}");
            return err;
        }

        /// <summary>Every five minutes of play, the world saves itself.</summary>
        void AutoSaveTick()
        {
            if (autoSaveOff) return;
            float now = Time.unscaledTime;
            if (nextAutoSave < 0f) { nextAutoSave = now + AutoSaveEvery; return; }
            if (now < nextAutoSave) return;
            nextAutoSave = now + AutoSaveEvery;
            if (SaveNow("autosave") == null) Toast($"Autosaved \"{saveName}\"");
        }

        /// <summary>Closing the game saves it first.</summary>
        void OnApplicationQuit() { if (!quitSaved) SaveNow("closing the game"); }
        bool quitSaved;

        /// <summary>Asked to close (Alt+F4, the window's X): save first, while everything is still running.</summary>
        bool SaveBeforeQuit() { if (!quitSaved) { quitSaved = true; SaveNow("closing the game"); } return true; }
        static bool quitHooked;
        static bool QuitHook() => Instance == null || Instance.SaveBeforeQuit();

        static string pendingMenuMessage;

        /// <summary>Back to the main menu with a fresh world (left a friend's game, or it closed). Unsaved progress is lost.</summary>
        public void ReturnToMainMenu(string message)
        {
            pendingMenuMessage = message;
            SaveGame.CurrentName = null;
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void MenuAwake()
        {
            FPSBase.UI.MenuScene.Allow();
            if (!quitHooked) { quitHooked = true; Application.wantsToQuit += QuitHook; }
            menuOpen = !Application.isBatchMode || FPSBase.Net.NetSession.LanMode; // the automated tests start straight in the world
            screen = MenuScreen.Main;
            if (pendingMenuMessage != null) { menuMessage = pendingMenuMessage; pendingMenuMessage = null; screen = MenuScreen.Multi; }
            // dev: "-menushot <folder>" saves screenshots of the menus and the game, then quits
            var args = System.Environment.GetCommandLineArgs();
            int a = System.Array.IndexOf(args, "-menushot");
            if (a >= 0 && a + 1 < args.Length) StartCoroutine(MenuShots(args[a + 1]));
            // dev: "-loadshot <folder>": the loading screen through a new world being made, then the map and a tow, then quits
            int ls = System.Array.IndexOf(args, "-loadshot");
            if (ls >= 0 && ls + 1 < args.Length) StartCoroutine(LoadShots(args[ls + 1]));
            // dev: "-vehshot <folder> <name part>,<name part>,..." photographs those dealer machines close up, then quits
            int vs = System.Array.IndexOf(args, "-vehshot");
            if (vs >= 0 && vs + 2 < args.Length) { menuOpen = false; StartCoroutine(VehicleShots(args[vs + 1], args[vs + 2].Split(','))); }
            // dev: "-allocprobe <file>" stands in the world, finds which scripts make the throwaway memory that sets off
            // the memory clean-ups (the hitches), writes the list to the file, then quits
            int ap = System.Array.IndexOf(args, "-allocprobe");
            if (ap >= 0 && ap + 1 < args.Length) { menuOpen = false; StartCoroutine(AllocProbe(args[ap + 1])); }
            // dev: "-smoke <report file>" runs the game's own checks (SMOKE_ONLY picks which) in the real game, with
            // everything drawn (the editor's runs draw nothing), writes the report, then quits
            int sm = System.Array.IndexOf(args, "-smoke");
            if (sm >= 0 && sm + 1 < args.Length) { menuOpen = false; StartCoroutine(SmokeInGame(args[sm + 1])); }
        }

        System.Collections.IEnumerator SmokeInGame(string file)
        {
            for (int i = 0; i < 120; i++) yield return null;
            var t = new GameObject("GoldLoopSmokeTest").AddComponent<FPSBase.DebugTools.GoldLoopSmokeTest>();
            t.reportPath = file;
            float until = Time.realtimeSinceStartup + 1500f;
            while (t != null && !t.Done && Time.realtimeSinceStartup < until) yield return null;
            if (t != null && !t.Done) System.IO.File.WriteAllText(file, "TIMED OUT\n" + t.Report);
            Application.Quit();
        }

        /// <summary>Main-thread bytes made per frame and memory clean-ups, over `frames` frames.</summary>
        System.Collections.IEnumerator AllocMeasure(int frames, double[] result)
        {
            int gc0 = System.GC.CollectionCount(0);
            float t0 = Time.realtimeSinceStartup;
            // (how much the managed heap grows each frame; a frame it shrinks in is a clean-up, not counted)
            long prev = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong(); double grown = 0; int counted = 0;
            for (int i = 0; i < frames; i++)
            {
                yield return null;
                long now = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                if (now >= prev) { grown += now - prev; counted++; }
                prev = now;
            }
            result[0] = counted > 0 ? grown / counted : 0;
            result[1] = System.GC.CollectionCount(0) - gc0;
            result[2] = frames / Mathf.Max(0.001f, Time.realtimeSinceStartup - t0);
        }

        System.Collections.IEnumerator AllocProbe(string file)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < 600; i++) yield return null; // (the world loads and settles)
            var r = new double[3];
            yield return AllocMeasure(300, r);
            double baseline = r[0];
            sb.AppendLine($"standing about: {baseline / 1024.0:0.0} KB a frame, {r[1]} clean-ups in 300 frames, {r[2]:0} fps");
            // each kind of script switched off in turn: how much less is made without it
            var types = new System.Collections.Generic.Dictionary<System.Type, System.Collections.Generic.List<MonoBehaviour>>();
            foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (mb == null || !mb.isActiveAndEnabled) continue;
                var t = mb.GetType();
                string ns = t.Namespace ?? "";
                if (ns.StartsWith("UnityEngine") || ns.StartsWith("Unity.") || ns.StartsWith("TMPro")) continue; // (the engine's own: the camera needs them)
                if (!types.TryGetValue(t, out var list)) types[t] = list = new System.Collections.Generic.List<MonoBehaviour>();
                list.Add(mb);
            }
            var saved = new System.Collections.Generic.List<(string name, int n, double kb)>();
            foreach (var kv in types)
            {
                foreach (var mb in kv.Value) if (mb != null) mb.enabled = false;
                for (int i = 0; i < 10; i++) yield return null;
                yield return AllocMeasure(90, r);
                foreach (var mb in kv.Value) if (mb != null) mb.enabled = true;
                for (int i = 0; i < 10; i++) yield return null;
                saved.Add((kv.Key.FullName, kv.Value.Count, (baseline - r[0]) / 1024.0));
            }
            saved.Sort((a, b) => b.kb.CompareTo(a.kb));
            sb.AppendLine("switched off, this much less a frame:");
            foreach (var s in saved) if (s.kb > 0.05) sb.AppendLine($"  {s.kb,8:0.0} KB  {s.name} (x{s.n})");
            System.IO.File.WriteAllText(file, sb.ToString());
            Debug.Log("[AllocProbe]\n" + sb);
            Application.Quit();
        }

        System.Collections.IEnumerator VehicleShots(string folder, string[] names)
        {
            System.IO.Directory.CreateDirectory(folder);
            for (int i = 0; i < 120; i++) yield return null;
            var dealer = FindFirstObjectByType<FPSBase.Mining.VehicleDealer>();
            if (dealer == null) { Application.Quit(); yield break; }
            var camGo = new GameObject("Shot Camera");
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
            cam.depth = 100f; cam.fieldOfView = 45f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 2000f;
            Vector3 at = dealer.heavyLotSpots != null && dealer.heavyLotSpots.Length > 0 ? dealer.heavyLotSpots[0].position : Vector3.zero;
            var site = FPSBase.Mining.DigSite.At(at);
            foreach (var part0 in names)
            {
                // ("<name>!tilt": a dozer with its blade tilted right over)
                bool tilt = part0.EndsWith("!tilt");
                string part = tilt ? part0.Substring(0, part0.Length - 5) : part0;
                int li = System.Array.FindIndex(dealer.listings, l => !l.hidden && l.name.Contains(part));
                if (li < 0 || dealer.listings[li].prefab == null) { Debug.Log($"[VehShot] no listing {part}"); continue; }
                float y = site != null && site.Contains(at) ? site.SurfaceY(at) : at.y;
                var go = Instantiate(dealer.listings[li].prefab, new Vector3(at.x, y + 0.05f, at.z), Quaternion.identity);
                var rb = go.GetComponent<Rigidbody>(); if (rb != null) rb.isKinematic = true;
                if (tilt && go.GetComponent<FPSBase.Vehicles.Bulldozer>() is FPSBase.Vehicles.Bulldozer bd) { bd.SetBlade(0.4f); bd.SetBladeTilt(-bd.maxTilt); }
                for (int i = 0; i < 10; i++) yield return null;
                var b = new Bounds(go.transform.position, Vector3.one);
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
                    if (r.bounds.size.magnitude < 40f && (r.bounds.center - go.transform.position).magnitude < 25f) b.Encapsulate(r.bounds);
                    else Debug.Log($"[VehShot] {part}: skipped {r.name} {r.bounds}");
                float d = b.extents.magnitude * 2.4f;
                string safe = part.Replace(' ', '_') + (tilt ? "_tilt" : "");
                Vector3[] views = { new Vector3(-0.7f, 0.35f, 0.75f), new Vector3(0.75f, 0.3f, -0.7f), new Vector3(-0.25f, 0.12f, 0.35f) };
                for (int k = 0; k < views.Length; k++)
                {
                    Vector3 dir = views[k].normalized;
                    float dist = k == 2 ? d * 0.45f : d;
                    cam.transform.position = b.center + dir * dist;
                    cam.transform.LookAt(b.center + (k == 2 ? Vector3.up * b.extents.y * 0.1f : Vector3.zero));
                    for (int i = 0; i < 40; i++) yield return null;
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, $"veh_{safe}_{k}.png"));
                    for (int i = 0; i < 10; i++) yield return null;
                }
                Destroy(go);
                yield return null;
            }
            Application.Quit();
        }

        /// <summary>(dev, "-loadshot") pictures of the loading screen as a new big world is made, the map, and a tow being set up.</summary>
        System.Collections.IEnumerator LoadShots(string folder)
        {
            System.IO.Directory.CreateDirectory(folder);
            var log = new System.Text.StringBuilder();
            for (int i = 0; i < 120; i++) yield return null;
            newMap = FPSBase.World.MapSettings.Default; newMap.seed = 822204; newMap.hills = 1f; newMap.cliffs = 1f; newMap.mountains = 1f;
            SaveGame.CurrentName = "Load shot"; SaveGame.CurrentMode = SaveGame.Mode.SinglePlayer;
            loading = true;
            float t0 = Time.realtimeSinceStartup;
            StartCoroutine(BuildNewWorld(() => CloseMenu()));
            yield return null;
            int n = 0; float last = -1f;
            while (LoadCurtain.Up && Time.realtimeSinceStartup - t0 < 120f)
            {
                if (n < 12 && LoadCurtain.Goal - last > 0.05f)
                {
                    last = LoadCurtain.Goal;
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, $"load_{n:00}.png"));
                    log.AppendLine($"load_{n:00}: {LoadCurtain.Goal * 100f:0}% wanted, {LoadCurtain.Filled * 100f:0}% drawn, {Time.realtimeSinceStartup - t0:0.0} s");
                    n++;
                }
                yield return null;
            }
            log.AppendLine($"loading screen down after {Time.realtimeSinceStartup - t0:0.0} s; world steps: {FPSBase.World.WorldGen.StepTimes}");
            for (int i = 0; i < 60; i++) yield return null;
            MapView.Instance?.BakeAll();
            OpenMap();
            for (int i = 0; i < 600 && (i < 20 || FPSBase.UI.VehiclePreviews.TopsPending > 0); i++) yield return null;
            for (int i = 0; i < 20; i++) yield return null;
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, "map.png"));
            for (int i = 0; i < 10; i++) yield return null;
            {
                // a lot pointed at, and a ping
                var here = player != null ? player.transform.position : Vector3.zero;
                mapView = new Rect(here.x - 300f, here.z - 300f, 600f, 600f);
                MapPings.Place(new Vector2(here.x + 90f, here.z + 60f), 0f);
                MapView.TestHover = true;
                for (int i = 0; i < 20; i++) yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, "map_hover.png"));
                for (int i = 0; i < 10; i++) yield return null;
                MapView.TestHover = false;
                // the lot pointed at, clicked: its page on the phone
                var hv = MapView.Hovered;
                log.AppendLine($"lot clicked on the map: {(hv != null ? hv.label : "nothing pointed at")}{(hv != null && hv.click == null ? " (no click)" : "")}");
                if (hv != null && hv.click != null)
                {
                    hv.click();
                    for (int i = 0; i < 20; i++) yield return null;
                    log.AppendLine($"after the click the open window is: {PanelTitle ?? "none"}");
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, "map_click.png"));
                    for (int i = 0; i < 10; i++) yield return null;
                    OpenMap();
                    for (int i = 0; i < 10; i++) yield return null;
                }
            }
            var yard = FPSBase.Vehicles.VehicleBase.All.Count > 0 ? FPSBase.Vehicles.VehicleBase.All[0].transform.position : Vector3.zero;
            mapView = new Rect(yard.x - 45f, yard.z - 45f, 90f, 90f);
            for (int i = 0; i < 600 && (i < 20 || FPSBase.UI.VehiclePreviews.TopsPending > 0); i++) yield return null;
            for (int i = 0; i < 10; i++) yield return null;
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, "map_machines.png"));
            for (int i = 0; i < 10; i++) yield return null;
            log.AppendLine($"map pictures made: {FPSBase.UI.VehiclePreviews.TopsMade}, still to make {FPSBase.UI.VehiclePreviews.TopsPending}; machines {FPSBase.Vehicles.VehicleBase.All.Count}");
            FPSBase.Vehicles.VehicleBase tv = null;
            foreach (var v in FPSBase.Vehicles.VehicleBase.All) if (v != null && !v.Occupied) { tv = v; break; }
            if (tv != null)
            {
                OpenTow(tv);
                for (int i = 0; i < 10; i++) yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, "tow_pick.png"));
                for (int i = 0; i < 10; i++) yield return null;
                towDest = FPSBase.Mining.VehicleDealer.GroundAt(tv.transform.position + new Vector3(120f, 0f, 60f));
                for (int i = 0; i < 10; i++) yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, "tow_cost.png"));
                for (int i = 0; i < 10; i++) yield return null;
            }
            ClosePanel();
            {
                // a ping ahead of you: on the compass and the minimap
                var cam = Camera.main; var here = player != null ? player.transform.position : Vector3.zero;
                var fw = cam != null ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized : Vector3.forward;
                var at = here + Quaternion.Euler(0f, 20f, 0f) * fw * 60f;
                MapPings.Place(new Vector2(at.x, at.z), 0f);
            }
            for (int i = 0; i < 30; i++) yield return null;
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, "hud_minimap.png"));
            for (int i = 0; i < 10; i++) yield return null;
            {
                // in a machine, the FPS counter on: the machine panel at its opacity (Dec 6 2026), the counter top left
                FPSBase.Vehicles.VehicleBase mach = null;
                foreach (var v in FPSBase.Vehicles.VehicleBase.All) if (v != null && !v.Occupied && v is FPSBase.Vehicles.MiniExcavator) { mach = v; break; }
                if (mach == null) foreach (var v in FPSBase.Vehicles.VehicleBase.All) if (v != null && !v.Occupied) { mach = v; break; }
                bool fps0 = GameSettings.ShowFps;
                GameSettings.ShowFps = true;
                if (mach != null && player != null) mach.Interact(player);
                for (int i = 0; i < 60; i++) yield return null;
                log.AppendLine($"in a machine: {(ActiveVehicle != null ? ActiveVehicle.HudTitle : "none")}, panel opacity {GameSettings.HudOpacity:P0}");
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, "hud_machine.png"));
                for (int i = 0; i < 10; i++) yield return null;
                GameSettings.ShowFps = fps0;
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "loadshot.txt"), log.ToString());
            Application.Quit();
        }

        System.Collections.IEnumerator MenuShots(string folder)
        {
            System.IO.Directory.CreateDirectory(folder);
            System.Collections.IEnumerator Shot(string name)
            {
                for (int i = 0; i < 30; i++) yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, name));
                for (int i = 0; i < 10; i++) yield return null;
            }
            for (int i = 0; i < 90; i++) yield return null;
            // the machines at work behind the menu, without the menu, a few seconds apart
            menuBare = true;
            for (int k = 0; k < 6; k++) { yield return Shot($"menu_scene{k}.png"); float until = Time.unscaledTime + 7f; while (Time.unscaledTime < until) yield return null; }
            // close by the excavator's trench, a few seconds apart (the dirt it digs and leaves)
            FPSBase.UI.MenuScene.CloseUp = true;
            for (int k = 0; k < 6; k++) { yield return Shot($"menu_dig{k}.png"); float until = Time.unscaledTime + 4f; while (Time.unscaledTime < until) yield return null; }
            // the excavator's lifting chain let down, hook and all (drawn by the real player's renderer, not the editor's)
            int chains = 0;
            foreach (var ch in FPSBase.Vehicles.BucketChain.All) if (ch != null && !ch.Out) { ch.Toggle(); chains++; }
            for (int k = 0; k < 2; k++) { yield return Shot($"menu_chain{k}.png"); float until = Time.unscaledTime + 2f; while (Time.unscaledTime < until) yield return null; }
            float paid = 0f; foreach (var ch in FPSBase.Vehicles.BucketChain.All) if (ch != null) paid = Mathf.Max(paid, ch.PaidOut);
            Debug.Log($"[MenuShot] chain let down on {chains} excavator(s), {paid:0.00} m paid out, drawn with its hook");
            foreach (var ch in FPSBase.Vehicles.BucketChain.All) if (ch != null && ch.Out && ch.Held == null) ch.Toggle();
            FPSBase.UI.MenuScene.CloseUp = false;
            menuBare = false;
            yield return Shot("menu_main.png");
            Debug.Log($"[Music] now playing: {MusicPlayer.NowPlaying ?? "(nothing)"}");
            screen = MenuScreen.Options; pauseTab = 0; yield return Shot("menu_options_game.png");
            pauseTab = 1; yield return Shot("menu_options_audio.png");
            pauseTab = 2; yield return Shot("menu_options_graphics.png");
            pauseTab = 3; controlsOpen = true; yield return Shot("menu_options_keys.png");
            controlsOpen = false; pauseTab = 0;
            screen = MenuScreen.Blog; yield return Shot("menu_blog.png");
            screen = MenuScreen.Single; RefreshSaves(SaveGame.Mode.SinglePlayer); yield return Shot("menu_single.png");
            screen = MenuScreen.Multi; RefreshSaves(SaveGame.Mode.Multiplayer); yield return Shot("menu_multi.png");
            CloseMenu(); MapView.Instance?.BakeAll(); yield return Shot("game_hud.png");
            if (gameObject.GetComponent<FPSBase.DebugTools.PerfProbe>() == null) gameObject.AddComponent<FPSBase.DebugTools.PerfProbe>().label = "in game";
            paused = true; yield return Shot("game_paused.png");
            paused = false;
            var dealer = FindFirstObjectByType<FPSBase.Mining.VehicleDealer>();
            if (dealer != null)
            {
                dealer.Interact(null);
                dealer.DevShow(0, 2);
                for (int i = 0; i < 30 * 60 && (i < 10 || FPSBase.UI.VehiclePreviews.Pending > 0); i++) yield return null;
                yield return Shot("shop_dealer.png");
                dealer.DevShow(6, 30);
                yield return Shot("shop_dealer_transport.png");
                ClosePanel();
                // a dozer pushing dirt: the cut rolls in front of the blade as clods
                int medL = System.Array.FindIndex(dealer.listings, l => l.name.Contains("Medium Dozer"));
                if (medL >= 0 && player != null)
                {
                    dealer.DevDeliver(medL);
                    FPSBase.Vehicles.Bulldozer dz = null;
                    foreach (var v in FPSBase.Vehicles.VehicleBase.All) if (v is FPSBase.Vehicles.Bulldozer b && b.name.Contains("Medium Dozer")) dz = b;
                    if (dz != null)
                    {
                        var site = FPSBase.Mining.DigSite.Instance;
                        Vector3 st = new Vector3(60f, 0f, -80f); st.y = site.SurfaceY(st) + 0.6f;
                        var rb = dz.GetComponent<Rigidbody>();
                        rb.isKinematic = true; dz.transform.SetPositionAndRotation(st, Quaternion.identity); rb.position = st; rb.rotation = Quaternion.identity; rb.isKinematic = false;
                        Physics.SyncTransforms();
                        for (int i = 0; i < 60; i++) yield return null;
                        dz.Interact(player);
                        for (int i = 0; i < 10; i++) yield return null;
                        dz.SetBlade(-0.18f);
                        Controls.TestHeld[GameAction.DriveForward] = 0.7f;
                        float ground0 = site.OriginalY(st);
                        for (int s = 0; s < 6; s++)
                        {
                            FPSBase.Mining.DigSite.RebuildMs = FPSBase.Mining.DigSite.RelaxMs = FPSBase.Mining.DigSite.PushMs = FPSBase.Mining.DigSite.UploadMs = FPSBase.Mining.DigSite.DecorMs = FPSBase.Mining.DigSite.ColliderMs = 0; FPSBase.Mining.DigSite.ColliderSamples = FPSBase.Mining.DigSite.ColliderCalls = 0; FPSBase.Mining.DigSite.Rebuilds = 0;
                            double g0 = FPSBase.Mining.DirtGrains.StepMs, gp0 = FPSBase.Mining.DirtGrains.PushersMs, gc0 = FPSBase.Mining.DirtGrains.CollideMs, gd0 = FPSBase.Mining.DirtGrains.DrawMs;
                            int fr = 0; float u = Time.unscaledTime + 1f; while (Time.unscaledTime < u) { yield return null; fr++; }
                            var ft = new FrameTiming[1]; FrameTimingManager.CaptureFrameTimings(); uint nft = FrameTimingManager.GetLatestTimings(1, ft);
                            if (nft > 0) Debug.Log($"[Perf] last frame: main thread {ft[0].cpuMainThreadFrameTime:0.0} ms, render thread {ft[0].cpuRenderThreadFrameTime:0.0} ms, GPU {ft[0].gpuFrameTime:0.0} ms");
                            Debug.Log($"[Perf] pushing: {fr} fps; per frame: ground pieces {FPSBase.Mining.DigSite.RebuildMs / fr:0.0} ms (upload {FPSBase.Mining.DigSite.UploadMs / fr:0.0}, grass+clods {FPSBase.Mining.DigSite.DecorMs / fr:0.0}, {FPSBase.Mining.DigSite.Rebuilds / (float)fr:0.0} pieces), slumping {FPSBase.Mining.DigSite.RelaxMs / fr:0.0} ms, collider {FPSBase.Mining.DigSite.ColliderMs / fr:0.0} ms ({FPSBase.Mining.DigSite.ColliderCalls} pushes of {FPSBase.Mining.DigSite.ColliderSamples / System.Math.Max(1, FPSBase.Mining.DigSite.ColliderCalls)} points), physics {Time.fixedDeltaTime * 1000f:0} ms steps, blade {FPSBase.Mining.DigSite.PushMs / fr:0.0} ms, clods {(FPSBase.Mining.DirtGrains.StepMs - g0) / fr:0.0} ms (blades {(FPSBase.Mining.DirtGrains.PushersMs - gp0) / fr:0.0}, bumping {(FPSBase.Mining.DirtGrains.CollideMs - gc0) / fr:0.0}, drawing {(FPSBase.Mining.DirtGrains.DrawMs - gd0) / fr:0.0})");
                            Debug.Log($"[Clods] {s + 1} s: pitch {dz.transform.eulerAngles.x:0.0}°, blade edge {dz.bladeEdge.position.y - site.OriginalY(dz.bladeEdge.position):+0.00;-0.00} m vs the ground, heap {dz.HeapVolume:0.0} m³, {FPSBase.Mining.DirtGrains.LivePushed} clods, {dz.transform.position.z - st.z:0.0} m along");
                            if (s == 2) yield return Shot("dozer_push1.png");
                        }
                        float until = Time.unscaledTime;
                        yield return Shot("dozer_push1.png");
                        until = Time.unscaledTime + 3f; while (Time.unscaledTime < until) yield return null;
                        yield return Shot("dozer_push2.png");
                        Controls.TestHeld.Clear();
                        Debug.Log($"[Clods] pushing: {FPSBase.Mining.DirtGrains.LivePushed} clods in front of the blade");
                        dz.SetBlade(0.5f);
                        until = Time.unscaledTime + 4f; while (Time.unscaledTime < until) yield return null;
                        dz.Exit();
                        for (int i = 0; i < 10; i++) yield return null;
                        player.PlaceAt(st + new Vector3(-7f, 0.5f, 10f), 120f);
                        for (int i = 0; i < 30; i++) yield return null;
                        yield return Shot("dozer_push_left.png");
                        // how fast the game runs here, then a ditch dug with a bucket: its walls stand straight up
                        {
                            int frames = 0; float t0 = Time.realtimeSinceStartup, worst = 0f, last = t0;
                            while (Time.realtimeSinceStartup - t0 < 3f) { yield return null; frames++; float now = Time.realtimeSinceStartup; worst = Mathf.Max(worst, now - last); last = now; }
                            Debug.Log($"[Perf] by the dozer: {frames / (Time.realtimeSinceStartup - t0):0} fps, slowest frame {worst * 1000f:0} ms, ground squares {site.Cell * 100f:0} cm");
                            Vector3 d0 = st + new Vector3(-10f, 0f, 2f);
                            for (int pass = 0; pass < 8; pass++)
                                for (float s = 0f; s <= 6f; s += 0.15f)
                                {
                                    Vector3 tip = d0 + new Vector3(0f, 0f, s);
                                    tip.y = site.OriginalY(tip) - 1.2f;
                                    site.Dig(tip, 0.35f, 0.08f);
                                }
                            site.Flush(9999);
                            Vector3 mid = d0 + new Vector3(0f, 0f, 3f);
                            Debug.Log($"[Ditch] depth across: 0 m {site.CutDepth(mid):0.00}, 0.25 m {site.CutDepth(mid + Vector3.right * 0.25f):0.00}, 0.5 m {site.CutDepth(mid + Vector3.right * 0.5f):0.00}, 0.75 m {site.CutDepth(mid + Vector3.right * 0.75f):0.00}");
                            player.PlaceAt(d0 + new Vector3(2.5f, 0.3f, -2.5f), -30f);
                            for (int i = 0; i < 30; i++) yield return null;
                            yield return Shot("ditch.png");
                            float until2 = Time.unscaledTime + 6f; while (Time.unscaledTime < until2) yield return null;
                            Debug.Log($"[Ditch] after 6 s: 0 m {site.CutDepth(mid):0.00}, 0.5 m {site.CutDepth(mid + Vector3.right * 0.5f):0.00}, 0.75 m {site.CutDepth(mid + Vector3.right * 0.75f):0.00}");
                            yield return Shot("ditch_later.png");
                            // a pit dug bucket by bucket in the gold claim, seen from above like a player at the controls
                            Vector3 pc = new Vector3(70f, 0f, -12f);
                            for (int b = 0; b < 160; b++)
                            {
                                Vector3 tip = pc + new Vector3(Random.Range(-1.6f, 1.6f), 0f, Random.Range(-1.6f, 1.6f));
                                tip.y = site.OriginalY(tip) - Random.Range(0.6f, 1.6f);
                                site.Dig(tip, 0.45f, 0.25f);
                                if (b % 8 == 7) site.Deposit(pc + new Vector3(4.5f, 0f, Random.Range(-2f, 2f)), new FPSBase.Mining.MaterialLoad(0.8f, 0f));
                            }
                            player.PlaceAt(pc + new Vector3(-3f, 0.3f, -6f), 20f);
                            for (int i = 0; i < 20; i++) yield return null;
                            float until3 = Time.unscaledTime + 3f; while (Time.unscaledTime < until3) yield return null;
                            var pcam = Camera.main;
                            var looks = new System.Collections.Generic.List<Behaviour>();
                            if (pcam != null) foreach (var lk in pcam.GetComponentsInParent<FPSBase.Player.PlayerLook>()) { if (lk.enabled) { lk.enabled = false; looks.Add(lk); } }
                            Vector3 camWas = pcam != null ? pcam.transform.position : Vector3.zero; Quaternion camRot = pcam != null ? pcam.transform.rotation : Quaternion.identity;
                            for (int i = 0; i < 20; i++) { if (pcam != null) { pcam.transform.position = pc + new Vector3(-2f, 6f, -4.5f); pcam.transform.LookAt(pc + Vector3.down * 0.8f); } yield return null; }
                            Debug.Log($"[Pit] drawn every {site.DrawStepAt(pc)} square(s) of {site.Cell * 100f:0} cm; camera {(pcam != null ? pcam.name : "none")}");
                            yield return Shot("pit_above.png");
                            if (pcam != null) pcam.transform.SetPositionAndRotation(camWas, camRot);
                            foreach (var lk in looks) lk.enabled = true;
                            // in the excavator, digging with the real controls: what the ground looks like from its camera
                            var exv = FindFirstObjectByType<FPSBase.Vehicles.MiniExcavator>();
                            if (exv != null)
                            {
                                var erb = exv.GetComponent<Rigidbody>();
                                Vector3 ep = new Vector3(56f, 0f, -98f); ep.y = site.SurfaceY(ep) + 0.4f;
                                erb.isKinematic = true; exv.transform.SetPositionAndRotation(ep, Quaternion.identity); erb.position = ep; erb.rotation = Quaternion.identity; erb.isKinematic = false;
                                Physics.SyncTransforms();
                                for (int i = 0; i < 30; i++) yield return null;
                                exv.Interact(player);
                                for (int i = 0; i < 20; i++) yield return null;
                                System.Collections.IEnumerator Hold(float secs, params GameAction[] acts)
                                {
                                    Controls.TestHeld.Clear();
                                    foreach (var a in acts) Controls.TestHeld[a] = 1f;
                                    float u4 = Time.unscaledTime + secs; while (Time.unscaledTime < u4) yield return null;
                                    Controls.TestHeld.Clear();
                                }
                                for (int c = 0; c < 4; c++)
                                {
                                    yield return Hold(1.6f, GameAction.BoomDown, GameAction.StickOut);
                                    yield return Hold(2.2f, GameAction.StickIn, GameAction.ExBucketCurl, GameAction.BoomDown);
                                    yield return Hold(1.8f, GameAction.BoomUp, GameAction.ExBucketCurl);
                                    yield return Hold(1.2f, GameAction.SwingLeft);
                                    yield return Hold(1.5f, GameAction.ExBucketDump);
                                    yield return Hold(1.2f, GameAction.SwingRight);
                                }
                                float u5 = Time.unscaledTime + 2f; while (Time.unscaledTime < u5) yield return null;
                                Vector3 tipAt = exv.bucketTip != null ? exv.bucketTip.position : exv.transform.position;
                                Debug.Log($"[Excavator] ground at the bucket drawn every {site.DrawStepAt(tipAt)} square(s); {FPSBase.Mining.DigSite.EyeInfo}; dug {site.CutDepth(tipAt):0.00} m there");
                                yield return Shot("excavator_dig.png");
                                exv.Exit();
                                for (int i = 0; i < 10; i++) yield return null;
                            }
                        }
                    }
                }
            }
            var plant = FindFirstObjectByType<FPSBase.Mining.WashPlant>();
            if (plant != null) { plant.Interact(null); yield return Shot("panel_plant.png"); ClosePanel(); }
            // the town: a street, the phone, the map
            var jobsC = FPSBase.City.Jobs.Instance;
            if (jobsC != null && FPSBase.City.House.All.Count > 12 && player != null)
            {
                var h = FPSBase.City.House.All[3];
                var hj = jobsC.NewRequest(h, FPSBase.City.JobKind.Driveway);
                jobsC.Accept(hj);
                var tj = jobsC.NewRequest(FPSBase.City.House.All[12], FPSBase.City.JobKind.Ditch);
                player.PlaceAt(h.transform.position - h.transform.forward * 9f + h.transform.right * 3f + Vector3.up * 0.3f, h.transform.eulerAngles.y - 12f);
                for (int i = 0; i < 120; i++) yield return null;
                yield return Shot("town_street.png");
                // a trench job: the light blue box shows how wide and deep to dig, the beacon marks the house
                if (tj != null)
                {
                    jobsC.Accept(tj);
                    Vector3 mid = (tj.a + tj.b) / 2f, along = tj.b - tj.a; along.y = 0f;
                    Vector3 side = Vector3.Cross(Vector3.up, along.normalized);
                    Vector3 at = mid + side * 5f - along.normalized * 3f;
                    var th = FPSBase.City.House.All[12];
                    if (th.Footprint.Contains(new Vector2(at.x, at.z))) at = mid - side * 5f - along.normalized * 3f;
                    player.PlaceAt(at + Vector3.up * 0.3f, Quaternion.LookRotation(new Vector3(mid.x - at.x, 0f, mid.z - at.z)).eulerAngles.y);
                    for (int i = 0; i < 60; i++) yield return null;
                    yield return Shot("town_trench.png");
                }
                // the north-east corner of town (Cedar Ave / East Ave): the ground there, and a height survey in the log
                {
                    var tsite = FPSBase.Mining.DigSite.At(new Vector3(556f, 0f, 40f));
                    var sb = new System.Text.StringBuilder("[Ground] Cedar/East corner, original / now (x across, z down):\n");
                    for (float z = 80f; z >= 20f; z -= 6f)
                    {
                        sb.Append($"z{z,4:0}:");
                        for (float x = 530f; x <= 600f; x += 7f)
                        {
                            var p = new Vector3(x, 0f, z);
                            bool rc = Physics.Raycast(p + Vector3.up * 60f, Vector3.down, out var hit, 120f, ~0, QueryTriggerInteraction.Ignore);
                            string o = tsite != null && tsite.Contains(p) ? $"{tsite.OriginalY(p):0.0}" : "  -";
                            sb.Append($" {o,4}/{(rc ? hit.point.y : -99f),5:0.0}");
                        }
                        sb.Append('\n');
                    }
                    Debug.Log(sb.ToString());
                    player.PlaceAt(new Vector3(552f, 0.3f, 30f), 20f);
                    for (int i = 0; i < 90; i++) yield return null;
                    yield return Shot("town_ne_corner.png");
                    player.PlaceAt(new Vector3(540f, 0.3f, 80f), 120f);
                    for (int i = 0; i < 90; i++) yield return null;
                    yield return Shot("town_ne_corner2.png");
                }
                // the road into town: the welcome board with the turns for your jobs, and a street of different houses
                player.PlaceAt(new Vector3(350f, 0.3f, 6f), 80f);
                for (int i = 0; i < 90; i++) yield return null;
                yield return Shot("town_welcome.png");
                player.PlaceAt(new Vector3(382f, 0.3f, 60f), 90f);
                for (int i = 0; i < 90; i++) yield return null;
                yield return Shot("town_houses.png");
                jobsC.OpenPhone(h);
                for (int i = 0; i < 5; i++) yield return null;
                yield return Shot("phone.png");
                jobsC.ShowTab(2);
                for (int i = 0; i < 5; i++) yield return null;
                yield return Shot("phone_build.png");
                jobsC.ShowTab(0);
                ClosePanel();
                MapView.Instance?.BakeAll();
                yield return Shot("town_hud.png");
                OpenMap();
                yield return Shot("map.png");
                mapView = new Rect(h.transform.position.x - 70f, h.transform.position.z - 70f, 140f, 140f);
                yield return Shot("map_town.png");
                var yard = FPSBase.Vehicles.VehicleBase.All.Count > 0 ? FPSBase.Vehicles.VehicleBase.All[0].transform.position : Vector3.zero;
                mapView = new Rect(yard.x - 50f, yard.z - 50f, 100f, 100f);
                yield return Shot("map_machines.png");
                ClosePanel();
                var bin = FindFirstObjectByType<FPSBase.City.GravelBin>();
                if (bin != null)
                {
                    player.PlaceAt(bin.transform.position + new Vector3(-14f, 0.3f, -10f), 50f);
                    for (int i = 0; i < 60; i++) yield return null;
                    yield return Shot("town_supply.png");
                    Vector3 bp = bin.transform.position, at = bp + new Vector3(-3.5f, 0f, -3.5f);
                    player.PlaceAt(at + Vector3.up * 0.3f, Quaternion.LookRotation(new Vector3(bp.x - at.x, 0f, bp.z - at.z)).eulerAngles.y);
                    for (int i = 0; i < 30; i++) yield return null;
                    yield return Shot("town_bin_prompt.png");
                }
            }
            Application.Quit();
        }

        void MenuUpdate()
        {
            var net = FPSBase.Net.NetSession.Instance;
            // joined a friend's game (or hosted from the friends list): into the world
            if (menuOpen && !loading && FPSBase.Net.NetSession.InSession && net != null)
            {
                SaveGame.CurrentMode = SaveGame.Mode.Multiplayer;
                if (!net.IsHost) SaveGame.CurrentName = null; // a client can't save their friend's world
                CloseMenu();
            }
        }

        bool menuBare; // (a screenshot of just the scene behind)
        bool MenuBackdropShowing => FPSBase.UI.MenuScene.Showing;

        void CloseMenu()
        {
            FPSBase.UI.MenuScene.Want(false); // (straight away: the game starts on untouched ground)
            menuOpen = false;
            menuMessage = null;
            paused = false;
        }

        GUIStyle testStyle, testHead;
        int lastTicked = -1;

        /// <summary>The "what to test" checklist down the left of the screen. Tick items off in a menu (the mouse is free there).</summary>
        System.Collections.Generic.List<int> testLeft; float[] testHeights; int testLeftVersion = -1, testLeftStyle; float testLeftW; string testTitle;

        void DrawTestList(bool clickable)
        {
            if (!GameSettings.ShowTestList) return;
            testStyle ??= new GUIStyle(hudSmall) { fontSize = 13, wordWrap = true, richText = true };
            testHead ??= new GUIStyle(hudSmall) { fontSize = 14, fontStyle = FontStyle.Bold, richText = true };
            // (ticked off: gone from the list for good)
            var all = DevNotes.TestList;
            float w = Mathf.Clamp(Screen.width * 0.22f, 240f, 330f);
            // (what's left and how tall each line is, worked out again only when a tick or the width changes: doing it
            // every time the HUD drew made a third of a megabyte of throwaway memory a frame)
            if (testLeft == null || testLeftVersion != DevNotes.DoneVersion || testLeftW != w || testLeftStyle != testStyle.fontSize)
            {
                testLeft ??= new System.Collections.Generic.List<int>();
                testLeft.Clear();
                for (int i = 0; i < all.Length; i++) if (!DevNotes.Done(i)) testLeft.Add(i);
                testHeights = new float[testLeft.Count];
                var gc = new GUIContent();
                for (int k = 0; k < testLeft.Count; k++) { gc.text = all[testLeft[k]]; testHeights[k] = Mathf.Max(18f, testStyle.CalcHeight(gc, w - 36f)) + 2f; }
                testLeftVersion = DevNotes.DoneVersion; testLeftW = w; testLeftStyle = testStyle.fontSize;
                testTitle = $"What to test  <color=#aaa>({testLeft.Count} left)</color>";
            }
            var left = testLeft; var heights = testHeights;
            float x = menuOpen ? Screen.width - w - 10f : 10f, y = menuOpen ? 40f : 84f; // in the menus: on the right (the menu's rail is on the left); in the game: under the key hints
            float maxH = Screen.height - y - (ActiveVehicle != null && !menuOpen ? 230f : 20f);
            // measure
            float h = 46f;
            for (int k = 0; k < left.Count; k++) h += heights[k];
            if (clickable) h += 24f;
            h = Mathf.Min(h, maxH);
            GUI.color = Color.white;
            GUI.Box(new Rect(x, y, w, h), GUIContent.none, menuOpen ? menuPanel : box);
            GUI.BeginGroup(new Rect(x, y, w, h));
            GUI.Label(new Rect(8, 4, w - 16, 20), testTitle, testHead);
            GUI.Label(new Rect(8, 22, w - 16, 18), clickable ? "<color=#aaa>click to tick off (it goes for good)</color>" : "<color=#aaa>tick off in the pause menu (Esc)</color>", testStyle);
            float cy = 44f;
            for (int k = 0; k < left.Count && cy < h - 4f; k++)
            {
                int i = left[k];
                if (clickable)
                {
                    bool now = GUI.Toggle(new Rect(8, cy, 18, 18), false, GUIContent.none);
                    if (GUI.Button(new Rect(28, cy, w - 36, heights[k]), GUIContent.none, GUIStyle.none)) now = true;
                    if (now) { DevNotes.SetDone(i, true); lastTicked = i; }
                }
                else GUI.Label(new Rect(8, cy, 18, 18), "•", testStyle);
                GUI.Label(new Rect(28, cy, w - 36, heights[k]), all[i], testStyle);
                cy += heights[k];
            }
            // (a slip of the mouse: the last one ticked can be put back)
            if (clickable && lastTicked >= 0 && cy + 22f <= h && GUI.Button(new Rect(8, h - 24f, 150, 20), "Undo last tick")) { DevNotes.SetDone(lastTicked, false); lastTicked = -1; }
            GUI.EndGroup();
        }

        void RefreshSaves(SaveGame.Mode mode) { savesMode = mode; saves = SaveGame.List(mode); confirmDelete = null; }

        void DrawMainMenu()
        {
            GUI.skin = MT.Skin;
            if (screen == MenuScreen.Options && !loading) { if (controlsOpen) DrawControlsMenu(); else DrawOptionsMenu(); return; }
            // behind: the machines at work (MenuScene); or plain dark earth if there's none
            bool scene = MenuBackdropShowing;
            if (!scene) MT.Dim(0.94f);
            if (loading || screen == MenuScreen.Main) { MainRail(); return; }
            if (scene) MT.Dim(0.42f);
            switch (screen)
            {
                case MenuScreen.Single: SingleScreen(); break;
                case MenuScreen.Blog: BlogScreen(); break;
                default: MultiScreen(); break;
            }
        }

        /// <summary>"DIG IT" → "D I G   I T": tracked-out caps (IMGUI has no letter spacing).</summary>
        static string Tracked(string s)
        {
            var sb = new System.Text.StringBuilder(s.Length * 2);
            for (int i = 0; i < s.Length; i++)
            {
                sb.Append(s[i]);
                if (i < s.Length - 1 && s[i + 1] != ',') sb.Append(' ');
            }
            return sb.ToString();
        }

        /// <summary>
        /// The main menu: the title top left and a rail of choices down the left over a dark gradient, leaving the
        /// middle and right of the screen to the machines at work behind.
        /// </summary>
        void MainRail()
        {
            float P(float v) => MT.Px(v);
            MT.RailGradient();
            float left = Mathf.Clamp(Screen.width * 0.05f, P(40), P(96)), top = P(88);
            float tw = Mathf.Min(P(900), Screen.width - left - P(20));
            MT.TwoTone(new Rect(left, top, tw, P(100)), "DOWN AND ", "DIRTY", MT.Title, MT.TextCol, MT.Amber);
            GUI.Label(new Rect(left + P(4), top + P(108), tw, P(24)), Tracked("DIG IT, WASH IT, GET RICH"), MT.Tagline);
            float railW = Mathf.Min(P(400), Screen.width - left - P(20));
            float y = Mathf.Max(top + P(200), Mathf.Round(Screen.height * 0.40f));
            if (loading)
            {
                MT.Text(new Rect(left, y, railW, P(40)), "LOADING THE WORLD…", MT.Rail, MT.Sand);
                return;
            }
            if (MT.Primary(new Rect(left, y, railW, P(62)), "SINGLE PLAYER")) { screen = MenuScreen.Single; RefreshSaves(SaveGame.Mode.SinglePlayer); menuMessage = null; menuScroll = Vector2.zero; }
            y += P(62) + P(20);
            float rh = P(52);
            if (MT.RailRow(new Rect(left, y, railW, rh), "MULTIPLAYER")) { screen = MenuScreen.Multi; RefreshSaves(SaveGame.Mode.Multiplayer); menuMessage = null; menuScroll = Vector2.zero; }
            y += rh;
            if (MT.RailRow(new Rect(left, y, railW, rh), "OPTIONS")) { screen = MenuScreen.Options; pauseScroll = Vector2.zero; menuMessage = null; }
            y += rh;
            if (MT.RailRow(new Rect(left, y, railW, rh), "DEV BLOG", "NEW")) { screen = MenuScreen.Blog; menuScroll = Vector2.zero; menuMessage = null; }
            y += rh;
            if (MT.RailRow(new Rect(left, y, railW, rh), "QUIT")) QuitGame();
            y += rh;
            if (!string.IsNullOrEmpty(menuMessage))
            {
                y += P(16);
                float mh = MT.Body.CalcHeight(new GUIContent(menuMessage), railW) + P(4);
                MT.Text(new Rect(left, y, railW, mh), menuMessage, MT.Body, MT.DangerText);
            }
            // bottom left: where saving is
            const string how = "Open pause menu in-game to save your world";
            var ks = MT.KeyHintSize("ESC", how);
            MT.KeyHint(new Rect(left, Screen.height - P(52) - ks.y, ks.x, ks.y), "ESC", how, false);
        }

        /// <summary>A centred menu window, at most `maxW` x `maxH` (at 1080 p).</summary>
        static Rect MenuWindow(float maxW, float maxH)
        {
            float w = Mathf.Min(MT.Px(maxW), Screen.width - MT.Px(64)), h = Mathf.Min(MT.Px(maxH), Screen.height - MT.Px(64));
            return new Rect(Mathf.Round((Screen.width - w) / 2f), Mathf.Round((Screen.height - h) / 2f), w, h);
        }

        /// <summary>Inside a menu window, under its header.</summary>
        static Rect MenuBody(Rect c) => new(c.x + MT.Px(30), c.y + MT.HeaderH + MT.Px(22), c.width - MT.Px(60), c.height - MT.HeaderH - MT.Px(44));

        void MenuBack() { screen = MenuScreen.Main; menuMessage = null; menuScroll = Vector2.zero; }

        /// <summary>What went wrong (couldn't load, the game closed), across the top of `body`; moves its top down.</summary>
        void MenuMessageBar(ref Rect body)
        {
            if (string.IsNullOrEmpty(menuMessage)) return;
            float mh = MT.Body.CalcHeight(new GUIContent(menuMessage), body.width) + MT.Px(4);
            MT.Text(new Rect(body.x, body.y, body.width, mh), menuMessage, MT.Body, MT.DangerText);
            body.yMin += mh + MT.Px(14);
        }

        void BlogScreen()
        {
            float P(float v) => MT.Px(v);
            var c = MenuWindow(880, 860);
            MT.Panel(c);
            if (MT.Header(c, "DEV BLOG", "WHAT'S NEW")) { MenuBack(); return; }
            var body = MenuBody(c);
            body.yMin -= P(8); body.yMax += P(10);
            GUILayout.BeginArea(body);
            menuScroll = GUILayout.BeginScrollView(menuScroll);
            bool first = true;
            foreach (var p in DevNotes.Blog)
            {
                if (!first)
                {
                    GUILayout.Space(P(16));
                    var hr = GUILayoutUtility.GetRect(10f, 1f, GUILayout.ExpandWidth(true));
                    MT.HairLine(hr.x, hr.y, hr.width);
                    GUILayout.Space(P(16));
                }
                first = false;
                GUILayout.Label(p.title, MT.Subhead);
                GUILayout.Label(p.date, MT.MonoSmall);
                GUILayout.Space(P(6));
                GUILayout.Label(p.body, MT.Body);
            }
            GUILayout.Space(P(10));
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        /// <summary>The world's name and the green button that starts it.</summary>
        void NewWorldBlock(string button, System.Action start)
        {
            float P(float v) => MT.Px(v);
            MT.CapsLabel("World name");
            GUILayout.Space(P(4));
            newWorldName = GUILayout.TextField(newWorldName ?? "", 40, GUILayout.Height(P(44)));
            GUILayout.Space(P(10));
            // (Nov 27 2026) a generated map: its seed, and how hilly, cliffy and mountainous, and how many rivers
            newMap.generated = MT.ToggleRow("Generate the map", newMap.generated);
            if (newMap.generated)
            {
                newSeed ??= newMap.seed.ToString();
                GUILayout.BeginHorizontal();
                GUILayout.Label("Seed", MT.Body, GUILayout.Width(P(80)));
                newSeed = GUILayout.TextField(newSeed, 10, GUILayout.Height(P(34)));
                if (MT.NeutralLayout("RANDOM", P(34), GUILayout.Width(P(110)))) newSeed = Random.Range(1, 999999).ToString();
                GUILayout.EndHorizontal();
                if (int.TryParse(newSeed, out int sd)) newMap.seed = sd; else if (!string.IsNullOrEmpty(newSeed)) newMap.seed = newSeed.GetHashCode() & 0x7fffffff;
                newMap.hills = MT.SliderRow("Hills", newMap.hills, 0f, 1f, "{0:P0}");
                newMap.cliffs = MT.SliderRow("Cliffs", newMap.cliffs, 0f, 1f, "{0:P0}");
                newMap.mountains = MT.SliderRow("Mountains", newMap.mountains, 0f, 1f, "{0:P0}");
                newMap.rivers = MT.SegmentedRow("Rivers", Mathf.Clamp(newMap.rivers, 0, 4), new[] { "0", "1", "2", "3", "4" });
                newMap.size = 1 + MT.SegmentedRow("Size", Mathf.Clamp(newMap.size - 1, 0, 1), new[] { "1.2 x 0.6 km", "1.8 x 1.8 km" });
            }
            GUILayout.Space(P(14));
            bool was = GUI.enabled;
            GUI.enabled = was && !string.IsNullOrWhiteSpace(newWorldName);
            if (MT.PrimaryLayout(button, P(54))) start();
            GUI.enabled = was;
        }

        void SingleScreen()
        {
            var c = MenuWindow(760, 810);
            MT.Panel(c);
            if (MT.Header(c, "SINGLE PLAYER", null)) { MenuBack(); return; }
            var body = MenuBody(c);
            MenuMessageBar(ref body);
            GUILayout.BeginArea(body);
            NewWorldBlock("START NEW WORLD", () =>
            {
                SaveGame.CurrentName = newWorldName.Trim(); SaveGame.CurrentMode = SaveGame.Mode.SinglePlayer;
                loading = true;
                StartCoroutine(BuildNewWorld(() =>
                {
                    CloseMenu();
                    Toast($"New world \"{SaveGame.CurrentName}\". Save it from the pause menu (Esc)");
                }));
            });
            GUILayout.Space(MT.Px(28));
            SaveCards(info => LoadWorld(info, false));
            GUILayout.EndArea();
        }

        void MultiScreen()
        {
            float P(float v) => MT.Px(v);
            var net = FPSBase.Net.NetSession.Instance;
            bool steam = net != null && net.SteamOk;
            var c = MenuWindow(960, 830);
            MT.Panel(c);
            if (MT.Header(c, "MULTIPLAYER", "STEAM  •  UP TO 4 PLAYERS")) { MenuBack(); return; }
            var body = MenuBody(c);
            MenuMessageBar(ref body);
            float gap = P(36), colW = Mathf.Floor((body.width - gap) / 2f);
            var leftR = new Rect(body.x, body.y, colW, body.height);
            var rightR = new Rect(body.x + colW + gap, body.y, body.width - colW - gap, body.height);
            MT.HairDown(Mathf.Round(body.x + colW + gap / 2f), body.y, body.height);
            // left: a new world or a saved one, hosted
            GUILayout.BeginArea(leftR);
            bool was = GUI.enabled;
            GUI.enabled = steam;
            NewWorldBlock("HOST NEW WORLD", () =>
            {
                SaveGame.CurrentName = newWorldName.Trim(); SaveGame.CurrentMode = SaveGame.Mode.Multiplayer;
                loading = true;
                StartCoroutine(BuildNewWorld(() =>
                {
                    net.Host();
                    CloseMenu();
                    Toast("Starting the game: invite friends with F2");
                }));
            });
            GUILayout.Space(P(28));
            SaveCards(info => LoadWorld(info, true));
            GUI.enabled = was;
            GUILayout.EndArea();
            // right: Steam, and joining or inviting friends
            GUILayout.BeginArea(rightR);
            if (net == null) MT.Banner(false, "Multiplayer unavailable", "Multiplayer isn't available in this build.");
            else net.DrawMenuColumn();
            GUILayout.EndArea();
        }

        /// <summary>The saved worlds as cards: the name, when it was saved and its cash, a green Load / Host and a Delete (asks again).</summary>
        void SaveCards(System.Action<SaveGame.Info> load)
        {
            float P(float v) => MT.Px(v);
            if (saves == null) RefreshSaves(savesMode);
            MT.CapsLabel(saves.Count == 0 ? "Saved worlds" : $"Saved worlds  ·  {saves.Count}");
            GUILayout.Space(P(6));
            if (saves.Count == 0) { MT.HintLabel("No saved worlds yet."); return; }
            string act = savesMode == SaveGame.Mode.Multiplayer ? "HOST" : "LOAD";
            menuScroll = GUILayout.BeginScrollView(menuScroll, GUILayout.ExpandHeight(true));
            foreach (var s in saves)
            {
                var r = GUILayoutUtility.GetRect(10f, P(68), GUILayout.ExpandWidth(true));
                MT.Card(r, MT.IsHover(r));
                float bh = P(30), by = Mathf.Round(r.center.y - bh / 2f);
                bool confirm = confirmDelete == s.path;
                float dw = confirm ? P(118) : P(78), hw = P(72);
                var dr = new Rect(r.xMax - P(14) - dw, by, dw, bh);
                var hr = new Rect(dr.x - P(8) - hw, by, hw, bh);
                float tx = r.x + P(16), tw = hr.x - P(12) - tx;
                GUI.Label(new Rect(tx, r.y + P(10), tw, P(26)), s.name, MT.LabelBold);
                GUI.Label(new Rect(tx, r.y + P(37), tw, P(20)), $"{s.saved:yyyy-MM-dd  HH:mm}   ·   ${s.money:N0}", MT.MonoSmall);
                if (MT.SmallGreen(hr, act)) load(s);
                if (confirm)
                {
                    if (MT.DangerSolid(dr, "REALLY DELETE")) { SaveGame.Delete(s); RefreshSaves(savesMode); GUIUtility.ExitGUI(); }
                }
                else if (MT.DangerOnHover(dr, "DELETE")) confirmDelete = s.path;
                GUILayout.Space(P(8));
            }
            GUILayout.EndScrollView();
        }

        /// <summary>The settings before you load in: the same tabs as the pause menu (game, audio, graphics, controls).</summary>
        void DrawOptionsMenu()
        {
            MT.Dim(MenuBackdropShowing ? 0.42f : 0.94f);
            SettingsWindow("OPTIONS", null, null, OptionsBack, foot =>
            {
                var ks = MT.KeyHintSize("ESC", "Back");
                if (MT.KeyHint(new Rect(foot.xMax - ks.x, foot.center.y - ks.y / 2f, ks.x, ks.y), "ESC", "Back", true)) OptionsBack();
            });
        }

        void OptionsBack() { screen = MenuScreen.Main; capturing = null; }

        void LoadWorld(SaveGame.Info info, bool host)
        {
            loading = true; hostAfterLoad = host; menuMessage = null;
            LoadCurtain.Show($"Loading {info.name}");
            StartCoroutine(LoadWorldRun(info));
            GUIUtility.ExitGUI();
        }

        /// <summary>
        /// (Dec 4 2026, "a proper loading bar") A new world: the loading screen up, then the land made a step a frame with the bar
        /// going along (it was made in one go, the screen standing still for as much as 8 s), then `after`.
        /// </summary>
        System.Collections.IEnumerator BuildNewWorld(System.Action after)
        {
            LoadCurtain.Show("Building the new world");
            yield return null; yield return null;
            bool ok = true;
            yield return LoadCurtain.Track(FPSBase.World.WorldGen.GenerateSteps(newMap), 0f, 0.97f, () => FPSBase.World.WorldGen.Doing, e => { ok = false; Debug.LogException(e); menuMessage = "Couldn't make the world: " + e.Message; });
            loading = false;
            try { if (ok) after?.Invoke(); }
            finally { LoadCurtain.Hide(3); }
        }

        // (the loading screen first, then the work: the click used to do all of it before anything was drawn)
        System.Collections.IEnumerator LoadWorldRun(SaveGame.Info info)
        {
            LoadCurtain.Step("Packing up", 0.01f);
            yield return null; yield return null;
            FPSBase.UI.MenuScene.Want(false); // (the machines behind the menu packed up and their ground put back first)
            yield return null;
            yield return SaveGame.Load(info.path, err =>
            {
                loading = false;
                LoadCurtain.Hide(3);
                if (err != null) { menuMessage = "Couldn't load: " + err; return; }
                CloseMenu();
                if (hostAfterLoad && FPSBase.Net.NetSession.Instance != null) FPSBase.Net.NetSession.Instance.Host();
                Toast(hostAfterLoad ? $"Hosting \"{info.name}\": invite friends with F2" : $"Loaded \"{info.name}\"");
            });
            if (loading) { loading = false; LoadCurtain.Hide(3); }
        }

        static void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ------------------------------------------------------------------ pause menu: save / main menu

        void DrawSaveRow()
        {
            float P(float v) => MT.Px(v);
            var net = FPSBase.Net.NetSession.Instance;
            bool inSession = FPSBase.Net.NetSession.InSession;
            bool client = inSession && net != null && !net.IsHost;
            var mode = inSession ? SaveGame.Mode.Multiplayer : SaveGame.Mode.SinglePlayer;
            saveName ??= SaveGame.CurrentName ?? "My claim";
            GUILayout.BeginHorizontal();
            if (client) GUILayout.Label("Playing in your friend's world: only the host can save it.", MT.Hint);
            else
            {
                GUILayout.Label("WORLD", MT.Caps, GUILayout.Width(P(60)), GUILayout.Height(P(40)));
                saveName = GUILayout.TextField(saveName, 40, GUILayout.Height(P(40)));
                GUILayout.Space(P(8));
                GUI.enabled = !string.IsNullOrWhiteSpace(saveName);
                if (MT.NeutralLayout(mode == SaveGame.Mode.Multiplayer ? "SAVE (MULTIPLAYER)" : "SAVE (SINGLE PLAYER)", P(40), GUILayout.Width(P(200))))
                {
                    string err = SaveGame.Save(saveName, mode);
                    saveMessage = err == null ? $"Saved \"{saveName.Trim()}\"" : "Couldn't save: " + err;
                    saveMessageUntil = Time.unscaledTime + 4f;
                }
                GUI.enabled = true;
            }
            GUILayout.EndHorizontal();
            if (saveMessage != null && Time.unscaledTime < saveMessageUntil) GUILayout.Label(saveMessage, MT.Note);
        }

        void QuitToMenuButton(Rect r)
        {
            if (confirmQuitToMenu ? MT.DangerSolid(r, "SAVE AND LEAVE: SURE?") : MT.Neutral(r, "MAIN MENU"))
            {
                if (!confirmQuitToMenu) { confirmQuitToMenu = true; return; }
                confirmQuitToMenu = false;
                // (Dec 2026, "same when leaving") the screen says it's saving before the save and the reload start, not after
                if (LoadCurtain.Up) return;
                LoadCurtain.Reload("Saving and leaving", () =>
                {
                    SaveNow("back to the main menu");
                    if (FPSBase.Net.NetSession.InSession) FPSBase.Net.NetSession.Instance.Leave(false);
                    SaveGame.CurrentName = null;
                    Time.timeScale = 1f;
                });
            }
        }
    }
}
