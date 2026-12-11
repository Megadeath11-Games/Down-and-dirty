using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPSBase.Grains {
  /// <summary>A rigid tool the grains collide with: a set of oriented boxes in the tool's own frame, a volume where grains can ride along (carry mode)
  /// and the force the grains put on it (read back from the GPU, one or two frames late).</summary>
  public class GrainTool {
    public struct Box { public Vector3 c, h; public Quaternion q; }
    public readonly List<Box> boxes = new List<Box>();
    /// <summary>The container's cavity box in the tool's frame: grains inside it, moving slowly relative to the steel, are blended toward the tool's motion (carry assist). heapAbove = how far out of the mouth (the -y side) the load count reaches.</summary>
    public Vector3 capMin, capMax; public float heapAbove = 0.25f; public bool carry = true;
    /// <summary>A container that holds a rested load rigidly (the reference's "held" grains; needs carry on): grains inside its cavity that have rested go to sleep and ride with the steel at no cost, until carry goes off (the release), something touches them or this is cleared.</summary>
    public bool hold;
    /// <summary>(Nov 26 2026) A container tipped to pour: no other tool carries or holds what's inside its cavity (and heap).</summary>
    public bool letGo;
    /// <summary>(Nov 28 2026) A carrying container clear of the ground (a lifted bucket): its load is packed in, every supported grain in its cavity
    /// settles at once and rides with the steel (a swing or a jolt doesn't shake it loose and tumble it about). Needs carry and hold.</summary>
    public bool packed;
    /// <summary>(Nov 29 2026, "i want the bucket to not lock the clods just hold them in there with a resistance") The container holds its
    /// load with a force, not a lock: every supported grain in its hold region stays awake and is pulled toward moving with the steel by
    /// at most resistAcc (m/s2 a grain; 0 = no hold at all). Nothing in it sleeps or rides rigidly, so there's no moment it's all let go.</summary>
    public bool resist; public float resistAcc;
    /// <summary>Where the tool was at the start of the last substep of the step before (so the solver knows how the steel's speed changed).</summary>
    internal Vector3 subPos; internal Quaternion subRot = Quaternion.identity; internal bool subOk;
    /// <summary>(Dec 2026) Which way down was, in the tool's frame, when its sleeping load was last looked at again (FrameTiltWake).</summary>
    internal Vector3 tiltRef;
    /// <summary>(agent exc3) Dirt next to this tool but outside its cavity box and the heap above the rim has no cohesion, so what clings to the outside of a lifted bucket falls (the tool's own load keeps its cohesion).</summary>
    public bool shed;
    /// <summary>(Dec 10 2026, "the dirt in the bed of the truck doesn't settle ... settle to a mound that gravity pulls it down to and then freeze")
    /// A box that's hauled in (a truck's dump box): dirt in it, and over it as it comes down into it, has no cohesion, so it settles into a mound
    /// of clods resting on each other at the soil's own slope, none hanging off another or the box's sides (clay's stickiness is more than
    /// its weight). With it the box's carry takes its change of speed whole, not a blend toward its speed, and holds the heap over its rim
    /// too (see GrainSolver.compute, SETTLE).</summary>
    public bool settle;
    /// <summary>(exc5) A curved container: the cavity box's upper (+y) face is a parabolic roof, y <= lid.x + lid.y z + lid.z z^2 in the tool frame, so the carry assist, hold, shed and load count do not reach the steel's outside under the belly. Off = the plain box.</summary>
    public bool hasLid; public Vector4 lid;
    /// <summary>(Dec 2026) With hasLid: the roof is a table, not the curve. LidN depths (the tool's frame, +y: the floor of a drawn bucket,
    /// looked down on from out of its mouth) from z = lid.x to z = lid.y, joined by straight lines.</summary>
    public float[] lidTab; public const int LidN = 24;
    /// <summary>The roof's height over z (the tool's frame).</summary>
    public float LidY(float z) {
      if (lidTab == null || lidTab.Length < LidN) return lid.x + (lid.y + lid.z * z) * z;
      float u = Mathf.Clamp01((z - lid.x) / Mathf.Max(1e-4f, lid.y - lid.x)) * (LidN - 1); int k = Mathf.Min((int)u, LidN - 2);
      return Mathf.Lerp(lidTab[k], lidTab[k + 1], u - k);
    }
    /// <summary>(Nov 28 2026) A heaped container: past the rim (rimY in the tool's frame, the mouth on the -y side) it holds only a mound
    /// sloping 1 in 2 up from its edges, so a bucket full past that spills the rest over its sides as it's lifted.</summary>
    public bool mound; public float rimY;
    public const float MoundSlope = 0.7f;   // (as the solver's MoundOK)
    /// <summary>A point in the tool's frame is under the heap a heaped container holds (always, for one that isn't).</summary>
    public bool UnderMound(Vector3 l) {
      if (!mound) return true;
      float d = rimY - l.y; if (d <= 0f) return true;
      float edge = Mathf.Min(Mathf.Min(l.x - capMin.x, capMax.x - l.x), Mathf.Min(l.z - capMin.z, capMax.z - l.z));
      return d <= MoundSlope * Mathf.Max(edge, 0f);
    }
    /// <summary>(exc5) Opt out of the support rule (carry / hold then act on any slow grain in the cavity, the old rule).</summary>
    public bool noSupport;
    /// <summary>Friction of the dirt on this steel (0.3 = smooth box steel the load slides off; below 0 = use the soil's own friction, as before).</summary>
    public float friction = -1f;
    /// <summary>Grains of each soil kind this container took with it when the dirt window moved away (a parked loaded truck): the owner shows them
    /// its own way and puts them back with Emit when the window covers it again. Filled by the sim, emptied by the owner.</summary>
    public readonly int[] Banked = new int[4];
    /// <summary>(bank) Grains of a banked load this tool is still re-emitting (see GrainSim.QueueRestore), and how many it spawned over the last three sim steps (the readback has not counted them yet).</summary>
    public int RestoreLeft; internal int rs0, rs1, rs2;
    public int RestoreInFlight { get { return RestoreLeft + rs0 + rs1 + rs2; } }
    public int BankedTotal { get { return Banked[0] + Banked[1] + Banked[2] + Banked[3]; } }
    /// <summary>(FPS-BaseBuilder) The gold (g) in the banked grains.</summary>
    public float BankedGold;
    /// <summary>(FPS-BaseBuilder) on: where each banked grain lay (world), its soil and its slot, kept so the load can be shown as it lay (FrozenLoads).</summary>
    public bool KeepBankedPts; public readonly System.Collections.Generic.List<(Vector3 p, byte soil, int slot)> BankedPts = new System.Collections.Generic.List<(Vector3 p, byte soil, int slot)>();
    /// <summary>Move what the sim banked from this tool into `store` (a machine's own per-soil count while its tool is away).</summary>
    public void TakeBanked(int[] store) { for (int k = 0; k < 4; k++) { store[k] += Banked[k]; Banked[k] = 0; } }
    public Vector3 pos, posPrev; public Quaternion rot = Quaternion.identity, rotPrev = Quaternion.identity;
    /// <summary>(FPS-BaseBuilder) The steel's transform as it's drawn (the tool's pose is set on the physics step; a machine's parts are drawn
    /// where the interpolated body puts them): the load in it is drawn moving with this, so it rides smoothly with the bucket instead of
    /// jumping between physics steps. Pose = follow.TransformPoint(followPos), follow.rotation * followRot.</summary>
    public Transform follow; public Vector3 followPos; public Quaternion followRot = Quaternion.identity;
    public void DrawPose(out Vector3 p, out Quaternion q) {
      if (follow != null) { p = follow.TransformPoint(followPos); q = follow.rotation * followRot; } else { p = pos; q = rot; }
    }
    public bool active = true;
    /// <summary>The machine that owns the tool: when it is destroyed the tool is let go.</summary>
    public UnityEngine.Object owner; public bool hasOwner;
    internal int slot = -1; internal float reach; internal bool first = true;
    /// <summary>Force (N) and torque (N m about the tool origin) the grains put on the tool, mean over the last completed physics step.</summary>
    public Vector3 Force, Torque;
    /// <summary>Grains inside the cavity box (grown upward by heapAbove) at the last readback: the bucket's load.</summary>
    public int Inside;
    public int Updates;
    /// <summary>Where the tool stood at the start of the step just solved (posPrev is where it stood at its end by then).</summary>
    internal Vector3 stepFromPos; internal Quaternion stepFromRot = Quaternion.identity;
    public void Set(Vector3 p, Quaternion q) { pos = p; rot = q; if (first) { posPrev = p; rotPrev = q; first = false; } }
    /// <summary>Velocity of the steel at a world point (from the last two poses).</summary>
    public Vector3 PointVel(Vector3 w, float dt) {
      Vector3 l = Quaternion.Inverse(rot) * (w - pos);
      Vector3 prev = posPrev + rotPrev * l;
      return (w - prev) / Mathf.Max(1e-3f, dt);
    }
    public void SetBoxes(IList<Box> b) { boxes.Clear(); boxes.AddRange(b); dN = -1; }
    // (for drawing: each box's turn undone, its reach, its thin side)
    Quaternion[] dInv; float[] dRad; int[] dAx; int dN = -1;
    /// <summary>(Dec 4 2026, "MAKE SURE 100% that the clods do not phase through") A clod the step left at `a` (the tool's frame, clear of
    /// its steel: the solver sees to that) may be drawn at `b`: false if that puts its middle within `r` of a plate's inside, or on the far
    /// side of a plate. Drawn on from the copy along its own speed, a clod sliding in a curling bucket was drawn through its floor and its
    /// side plates and back, a frame or two at a time.</summary>
    /// <summary>The furthest place from `a` toward `b` a clod may be drawn (DrawFree): `b` itself if the way is clear, else as far as the
    /// steel lets it, as if the plate in the way had pushed it along.</summary>
    internal Vector3 DrawUpTo(Vector3 a, Vector3 b, float r) {
      if (DrawFree(a, b, r)) return b;
      float lo = 0f, hi = 1f;
      for (int k = 0; k < 5; k++) { float m = 0.5f * (lo + hi); if (DrawFree(a, a + (b - a) * m, r)) lo = m; else hi = m; }
      return a + (b - a) * lo;
    }
    internal bool DrawFree(Vector3 a, Vector3 b, float r) {
      int n = boxes.Count;
      if (dN != n) {
        dN = n; dInv = new Quaternion[n]; dRad = new float[n]; dAx = new int[n];
        for (int k = 0; k < n; k++) { var bx = boxes[k]; dInv[k] = Quaternion.Inverse(bx.q); float m = bx.h.magnitude + 0.3f; dRad[k] = m * m; dAx[k] = bx.h.x <= bx.h.y && bx.h.x <= bx.h.z ? 0 : (bx.h.y <= bx.h.z ? 1 : 2); }
      }
      for (int k = 0; k < n; k++) {
        var bx = boxes[k]; Vector3 d = b - bx.c; if (d.sqrMagnitude > dRad[k]) continue;
        Vector3 qb = dInv[k] * d; Vector3 h = bx.h;
        if (Mathf.Abs(qb.x) < h.x + r && Mathf.Abs(qb.y) < h.y + r && Mathf.Abs(qb.z) < h.z + r) return false;
        Vector3 qa = dInv[k] * (a - bx.c); int ax = dAx[k]; float s0 = qa[ax], s1 = qb[ax];
        if (s0 * s1 >= 0f) continue;
        Vector3 c = Vector3.Lerp(qa, qb, s0 / (s0 - s1)); int a1 = (ax + 1) % 3, a2 = (ax + 2) % 3;
        if (Mathf.Abs(c[a1]) <= h[a1] + r && Mathf.Abs(c[a2]) <= h[a2] + r) return false;
      }
      return true;
    }
    /// <summary>World point inside (or within margin of) one of the boxes.</summary>
    public bool Near(Vector3 w, float margin) {
      Vector3 l = Quaternion.Inverse(rot) * (w - pos);
      for (int i = 0; i < boxes.Count; i++) {
        var b = boxes[i];
        Vector3 bl = Quaternion.Inverse(b.q) * (l - b.c);
        Vector3 d = new Vector3(Mathf.Abs(bl.x) - b.h.x, Mathf.Abs(bl.y) - b.h.y, Mathf.Abs(bl.z) - b.h.z);
        if (Mathf.Max(d.x, Mathf.Max(d.y, d.z)) < margin) {
          Vector3 dp = new Vector3(Mathf.Max(d.x, 0f), Mathf.Max(d.y, 0f), Mathf.Max(d.z, 0f));
          if (dp.magnitude < margin) return true;
        }
      }
      return false;
    }
  }

  /// <summary>
  /// Grain dirt (experimental): loose dirt as thousands of small grains simulated on the GPU, see docs/DIRT_NOTES.md
  /// Predict, spatial hash with a counting sort, persistent contacts, Jacobi XPBD solve, velocity pass,
  /// sleeping. The bucket is a few oriented boxes; grains at rest in it ride along (carry mode); what it pushes, carries and spills is real.
  /// The ground stays our own dirt grid: digging removes volume through the usual calls and spawns the same volume as grains, grains lying
  /// still on the ground turn back into loose dirt through GrainGround.DropLoose, and the grid's own slumping takes over.
  /// Grains are local to each player; only the ground edits go over the network.
  /// </summary>
  [DefaultExecutionOrder(40)]
  public class GrainSim : MonoBehaviour {
    // ------------------------------------------------------------ tuning (public so tests can change them before the first step)
    public static int Capacity = 150000;
    public static int Substeps = 8, Iters = 4;
    public static float GrainR = 0.075f;            // grain radius (m)
    public static float Packing = 0.64f;            // a grain stands for (4/3 pi r^3 / Packing) of bank dirt
    // (Dec 2 2026, "fresh dirt should feel puffy and light") 1350 (was 1800): a grain stands for dirt as it lies loose, bulked up a
    // quarter out of the bank, and loose dirt weighs about 1350 kg a m3. At the bank's own 1800 a bucketful weighed a third too much on
    // the arm, and a heap of clods pushed back on the bucket a third too hard
    public static float Density = 1350f;            // kg per m3 of loose dirt
    public static float Relax = 1.0f, Compliance = 0f, Warm = 0.8f, Margin = 0.12f, MaxCorr = 0.05f, WallCorr = 0.1f, MaxSpeed = 12f;
    // (Nov 24 2026, the reference's values: a grain rests after 4 ticks under 1 mm a tick = 0.06 m/s and wakes at 2 mm a tick; ours waited half a second under
    // 0.02 m/s, so a creeping pile never slept and took a long time to turn back into ground)
    public static float SleepMove = 0.04f, SleepWake = 0.12f, SleepSecs = 0.25f, SettleSecs = 0.5f;
    /// <summary>(Nov 28 2026) A supported grain in a carrying container moving slower than this relative to the steel (m/s) settles at once and rides held (-gholdv; 0 = off, the old rule).</summary>
    public static float HoldSleepV = 0.35f;
    /// <summary>(Dec 2026) A grain in the room of a container that holds nothing by force (a bucket), touching something and slower than FrameStop (m/s) against
    /// the steel, loses that speed at up to FrameDamp a second. 0 (as shipped): off.</summary>
    public static float FrameDamp = 0f, FrameStop = 0.2f;
    /// <summary>(Dec 2026) FREE buckets: how much of the steel's change of speed the clods it backs take at once (see Predict). 0 (tests): none, they are started by contact alone.</summary>
    public static float FrameCarry = 1f;
    /// <summary>(Dec 2026) FREE buckets: a load at rest in the bucket rides in it asleep until something would move it: the steel's speed
    /// changing, in a way no steel behind the clod passes on, by more than FrameSleep (m/s2) and the clod's cohesion; or the bucket
    /// tipping FrameTiltWake degrees on. FrameSleep 0 (tests): nothing sleeps in a bucket on the move.</summary>
    public static float FrameSleep = 4f, FrameTiltWake = 3f;
    /// <summary>(Dec 2026, "make the clods stick together if they are more damp or wet or are clay") What each soil's cohesion gains wet through (topsoil, clay, sand,
    /// gravel); a grain has a third of it for each level of damp it was dug with. EmitDamp: the level (0..3) of the grains being made now.</summary>
    public static Vector4 CohWet = new Vector4(5f, 5f, 6f, 2f); public static int EmitDamp;
    /// <summary>(Dec 2026) Set round a bucket's cut (as EmitDamp is): what its mouth slices comes loose inside the bucket, on its floor behind
    /// the cutting edge, row on row across its width, as dirt comes into a bucket - not on the ground about the cut. The clods were made on
    /// the ground under the bucket and moved up through the steel that lay over them; under plates as thin as the drawn bucket's most of
    /// them were left outside it, below its floor and beside its cheeks (742 of 1000, and the bucket came up a quarter full).</summary>
    public static GrainTool EmitInto;
    /// <summary>(Dec 3 2026, "the clods are still teleporting into the buckets") With EmitInto: the cut dirt comes loose on the lip, at the
    /// teeth, at rest as the ground was, and the bucket slides on under it so it rides in over the edge. It came loose on the floor a third of
    /// the way back, and the bucket seemed to fill from nowhere. (tests) false: there, the old way.
    /// OFF for now: with it, a bucket curled up through the cut leaves most of what it slices behind (the 20 t came up with 0.45 to 0.52 m3
    /// of 1.37, against 1.66 the old way; rows further back from the teeth, 0.92 of the floor's length, did no better).</summary>
    public static bool EmitAtLip = true;
    // (Dec 4 2026, "the clods still teleport into the bucket just near the tip. they need to first get cut by the bucket and then get scooped
    // in by the operators motion", "its very noticable with the clean up bucket") ON: a bucket fills as well this way now (a long drag: the
    // 20 t 1.40 m3 of 1.40, the 50 t 3.40 of 3.06, the 100 t 8.04 of 7.66). Each clod is put where the steel lets it, reached from just inside
    // the mouth: rows further back than the floor had put some under it, and the push out of the steel took them through the plate
    // (Dec 3 2026, "it needs to flow in like real life, it cant just teleport ... just push the teeth down into the dirt and the dirt
    // teleports into the back of the bucket") with EmitAtLip the cut dirt comes loose where it lay in the ground: just behind the cutting
    // edge (the way it has come), across the bucket's width, from the edge's own height up to the uncut ground ahead of it, standing still.
    // The bucket has to go on over it to have it: teeth pushed straight down leave it loose in the slot they made
    // (Nov 27 2026, "swinging a full bucket I lose way too much") CarrySpeed 3 (was 1.5) and CarryShare 0.65 (was 0.5): the dirt in a swinging
    // bucket that had fallen 1.5 m/s behind the steel was let go and flung out
    public static float CarryShare = 0.65f, CarrySpeed = 3f, AnchorMax = 1.5f, RestThresh = 1.5f;
    /// <summary>Rolling resistance: a grain in contact and slower than RestStop (m/s) loses speed at up to RestDamp per second.</summary>
    /// <summary>A grain touching the bucket leaves it no faster than this relative to the steel (m/s).</summary>
    public static float ToolRelMax = ArgF("-gtoolrel", 1.5f);
    /// <summary>Most a grain's speed may grow in one substep from contact push-out (m/s); stops overlapping grains popping off.</summary>
    public static float SpeedGain = ArgF("-ggain", 1.0f);
    // fluid worker: rolling resistance fades out above this tangential speed (m/s, 0 = off, the old speed brake); weight of a sleeping neighbour in a contact (0 = immovable, the old rule)
    public static bool FluidRules = ArgF("-gfluid", 1f) > 0.5f;
    public static float RollV = ArgF("-grollv", 0f), SleepW = ArgF("-gsleepw", 0f);
    public static bool SmoothDraw = !GrainArgs.Flag("-gnosmooth");
    /// <summary>How far a chip's lighting follows the pile's surface, not its own facets (0 = every chip lit by itself, grainy; 1 = one smooth surface).</summary>
    public static float Unify = ArgF("-gunify", 0.7f);
    public static float RestStop = ArgF("-greststop", 0.12f), RestDamp = ArgF("-grestdamp", 30f);
    // (Nov 27 2026, "pulling out of a trench the clods explode out over my excavator") 4 m/s (was 1000: no limit): a grain the bucket pinched against the
    // trench wall was pushed out of the overlap in one step and left at tens of metres a second
    // (Dec 2 2026, "the clods also spike up when pushing or pulling a large amount of dirt towards me") 1.5 m/s (was 4): clods squeezed
    // together where the dirt's cut, or between the bucket and a heap, were pushed apart at up to 4 m/s, and the only way out is up: they
    // shot out of the top of the heap, some a metre high. They ease out now no faster than the dirt round them is being shoved
    /// <summary>(tests: 0, the way before) A clod the steel moved this substep keeps the place the steel gave it: the limit on how far contacts may move a clod in a substep no longer takes it back.</summary>
    public static float SteelKeep = 1f;
    public static float CorrMaxSpeed = 1.5f, ContactDamp = 0f, CapCum = 1f, PlateRule = 1f, SteelWins = 0f, GroundWins = 0f;
    /// <summary>(tests) 0: a grain inside a box of steel is pushed out through that box's nearest face even into the box beside it (the old way: it stayed in the steel).</summary>
    public static float DeepExit = 1f;
    /// <summary>(Dec 10 2026) false (tests, BED_STICKY=1): a hauled box's load keeps its cohesion, the way before (see GrainTool.settle).</summary>
    public static bool SettleBeds = System.Environment.GetEnvironmentVariable("BED_STICKY") != "1";
    public static int SleepContacts = 1;
    public static bool SettleEnabled = true, ManualStepping = false;
    /// <summary>Per material (topsoil, clay, sand, gravel): static friction, dynamic friction, restitution, cohesion (m/s2).</summary>
    public static Vector4[] Mat0 = { new Vector4(0.8f, 0.6f, 0.05f, 0f), new Vector4(0.60f, 0.50f, 0f, 14f), new Vector4(0.30f, 0.30f, 0.02f, 0f), new Vector4(0.8f, 0.6f, 0.05f, 0f) };
    /// <summary>Per material: inverse mass, rolling resistance.</summary>
    public static Vector4[] Mat1 = { new Vector4(1f, 0.30f, 0, 0), new Vector4(1f, 0.12f, 0, 0), new Vector4(1f, 0.04f, 0, 0), new Vector4(1f, 0.30f, 0, 0) };

    // ---- GREF (Nov 24 2026, worker grainmatch): the reference's friction, rolling, sleep, anchor and per-soil numbers as one set. -gref 0 = the old numbers and formulas exactly.
    public static bool GRef = ArgF("-gref", 1f) > 0.5f;
    /// <summary>(heap, Nov 25 2026) -gheap 1 (default): a grain hands over the reference's volume, 0.00125 m3 (one grain raises a 0.25 m cell by 0.02 m; solid fraction 0.42 at radius 0.05). A poured grain pile packs at
    /// 0.42-0.45 solid, but a grain used to stand for only 0.000818 m3 (Packing 0.64), so a pile turning into ground shrank to 0.65 of its height at the same footprint (45 deg pile -> ~31 deg heap). -gheap 0 = Packing 0.64 as before.</summary>
    /// <summary>(heap2) -gnowakesettle 1: grains resting on a grain that settled into the ground stay asleep (the reference wakes nothing); 0 = WakeNear as before.</summary>
    public static bool NoWakeSettle = ArgF("-gnowakesettle", 1f) > 0.5f;      // (heap3) default ON: -gnowakesettle 0 = WakeNear after a settle as before
    public static bool HeapPack = ArgF("-gheap", 1f) > 0.5f;
    public static bool SandDamp = ArgF("-gsand", 1f) > 0.5f;   // (the pillars in sheet_soils.jpg are the look test spawning a one-grain-wide column, with or without this: not this fix)
    /// <summary>Sliding friction of a slipping contact is divided by 1 + SlipK (the reference: friction spins the grain up, 1 + 2.5 x (1 - stick)); rolling is a separate cap by load, scaled RollK.</summary>
    public static float SlipK = 2.5f, RollK = 1f, SettleReach = 1000f;
    // (Nov 26 2026, "too sticky") topsoil: friction 0.95 (was 1.2) and cohesion 8 (was 30, three times gravity: clumps hung off the steel and stood in columns); clay 1.1 / 14 (was 1.2 / 25)
    static readonly Vector4[] RefMat0 = { new Vector4(0.95f, 0.76f, 0.02f, 8f), new Vector4(1.1f, 0.88f, 0.02f, 14f), new Vector4(0.55f, 0.44f, 0.05f, 0f), new Vector4(0.78f, 0.624f, 0.10f, 0f) };
    static readonly Vector4[] RefMat1 = { new Vector4(1f, 1.2f, 0, 0), new Vector4(1f, 1.2f, 0, 0), new Vector4(1f, 0.6f, 0, 0), new Vector4(1f, 0.7f, 0, 0) };
    /// <summary>Puts the reference set in place (called first in ApplyArgs; every -g switch after it still wins).</summary>
    static void ApplyRef() {
      if (!GRef) return;
      if (HeapPack) Packing = 0.42f;
      // (fluid worker) -gfluid 1 (default): bounce threshold 0.04 m/s (was 1.5) and the tool-relative speed cap 4 m/s (was 1.5); -gfluid 0 = the old numbers. -gtoolrel / -grestth still win.
      if (FluidRules) { RestThresh = 0.04f; ToolRelMax = ArgF("-gtoolrel", 4f); }
      // sleep: the reference's rule is how far the contact solver nudged a grain (under 1 mm a tick for 4 ticks); ours is a smoothed speed, which reads higher, so the speed limit
      // is tuned (piles at the reference's repose angles: sand ~38, gravel ~39, topsoil ~48, clay ~53 against 34/38/45/50) instead of the 0.06 m/s / 0.07 s that froze piles at 60 degrees
      SettleSecs = 4f / 60f; GrainR = 0.05f; Margin = 0.05f; SleepMove = 0.015f; SleepWake = 0.12f; SleepSecs = 0.25f; AnchorMax = 0.005f;
      RestDamp = ArgF("-grestdamp", 0f); GroundRise = ArgF("-grise", HeapPack ? 0.5f : 0.12f);   // (heap worker) 0.5 m/s: the settle to 90 % takes 4.5 s, no faster grains than at 0.12
      for (int i = 0; i < 4; i++) { Mat0[i] = RefMat0[i]; Mat1[i] = RefMat1[i]; }
      // (heap worker) sand and gravel: contact damping per second, so a landing grain stops where it lands (friction does not set a poured pile's angle here: the stream's splash did)
      if (SandDamp) { Mat1[2].z = 20f; Mat1[3].z = 23f; }
      SettleReach = ArgF("-gsettlereach", SettleReach); SlipK = ArgF("-gslipk", SlipK); RollK = ArgF("-grollk", RollK);
    }
    /// <summary>"-gmat0 a,b,c,d;a,b,c,d;..." (static, dynamic, restitution, cohesion per soil: topsoil, clay, sand, gravel) and "-gmat1 roll;roll;..." (rolling per soil); an empty entry keeps the value.</summary>
    static void ApplyMatArgs() {
      string a = GrainArgs.Arg("-gmat0");
      if (a != null) { var rows = a.Split(';'); for (int i = 0; i < 4 && i < rows.Length; i++) { var c = rows[i].Split(','); for (int k = 0; k < 4 && k < c.Length; k++) { float v; if (float.TryParse(c[k], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) Mat0[i][k] = v; } } }
      string b = GrainArgs.Arg("-gmat1");
      if (b != null) { var rows = b.Split(';'); for (int i = 0; i < 4 && i < rows.Length; i++) { float v; if (float.TryParse(rows[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) Mat1[i].y = v; } }
    }

    public const int MaxTools = 12, MaxBoxes = 1024, MaxSub = 32, K = 12;   // (Dec 2026: 1024 boxes, was 384: a drawn bucket's steel is a hundred thin plates on its faces)   // (Nov 28 2026: 384 boxes, was 192: every machine's steel the shape it's drawn)
      // (Nov 26 2026: 12 tools, 192 boxes, was 8 and 128: the dump boxes are tools too)
    /// <summary>Ground window nodes per side: 56 m whatever the ground cell size (112 at 0.5 m on the Nakusp map, 224 at 0.25 m in the Dirt Lab).</summary>
    public static int GN { get { if (gnCached == 0) gnCached = Mathf.Max(16, Mathf.RoundToInt(56f / GrainGround.FC)); return gnCached; } }
    static int gnCached;
    const int KEYS = 524288;
    public static GrainSim I;
    /// <summary>The solver compute shader compiled and its kernels can run on this card.</summary>
    public bool KernelsOk;
    static bool failed;
    /// <summary>The switch (Options toggle or -graindirt) is on and this machine can run it.</summary>
    public static bool Wanted { get { return !failed && GrainArgs.GrainDirt && SystemInfo.supportsComputeShaders; } }
    public static float Vg { get { return 4f / 3f * Mathf.PI * GrainR * GrainR * GrainR / Packing; } }
    public static float GrainMass { get { return Vg * Density; } }

    static float ArgF(string n, float d) { var a = GrainArgs.Arg(n); float v; return a != null && float.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : d; }
    /// <summary>Tuning from the command line for test runs: -gsub -giter -grelax -gmaxcorr -gwall -gmaxspeed -gwarm -gmargin -gsleep -gmus -gmud -gcoh -gcap.</summary>
    static void ApplyArgs() {
      ApplyRef();
      Substeps = (int)ArgF("-gsub", Substeps); Iters = (int)ArgF("-giter", Iters); Relax = ArgF("-grelax", Relax); MaxCorr = ArgF("-gmaxcorr", MaxCorr);
      WallCorr = ArgF("-gwall", WallCorr); MaxSpeed = ArgF("-gmaxspeed", MaxSpeed); Warm = ArgF("-gwarm", Warm); Margin = ArgF("-gmargin", Margin);
      SleepSecs = ArgF("-gsleep", SleepSecs); SleepMove = ArgF("-gsleepmove", SleepMove); AnchorMax = ArgF("-ganchor", AnchorMax);
      float m = ArgF("-gmus", -1f); if (m > 0f) for (int i = 0; i < 4; i++) Mat0[i].x = m;
      float d = ArgF("-gmud", -1f); if (d > 0f) for (int i = 0; i < 4; i++) Mat0[i].y = d;
      float r = ArgF("-groll", -1f); if (r >= 0f) for (int i = 0; i < 4; i++) Mat1[i].y = r;
      GrainR = ArgF("-gradius", GrainR); SleepContacts = (int)ArgF("-gsleepc", SleepContacts); ContactDamp = ArgF("-gdamp", ContactDamp); CapCum = ArgF("-gcum", CapCum); PlateRule = ArgF("-gplate", PlateRule); SteelWins = ArgF("-gsteel", SteelWins); GroundWins = ArgF("-gground", GroundWins); SleepWake = ArgF("-gwake", SleepWake); HoldSleepV = ArgF("-gholdv", HoldSleepV); Warm = ArgF("-gwarm", Warm); RestThresh = ArgF("-grestth", RestThresh); CorrMaxSpeed = ArgF("-gcorr", CorrMaxSpeed);
      ApplyMatArgs();
    }
    /// <summary>Test: speed, height and a sanity count of every live grain (reads the GPU back, blocks).</summary>
    /// <summary>Test: how many sleeping grains have 0..12 contacts (the last readback of the solver's contact count).</summary>
    public int[] SleepingContactHistogram() {
      var it = new Vector4[Capacity]; var st = new uint[Capacity]; bIter[0].GetData(it); bState.GetData(st);
      var h = new int[16]; for (int i = 0; i < hw; i++) if ((st[i] & 1u) != 0u && (st[i] & 2u) != 0u) h[Mathf.Clamp((int)it[i].w, 0, 15)]++; return h;
    }
    public int DiagOver005, DiagOver05;
    /// <summary>Test: the fastest few awake grains: speed, velocity, height over the ground, nearest tool steel (blocks).</summary>
    public string FastestInfo(int n = 3) {
      var pos = new Vector4[Capacity]; var vel = new Vector4[Capacity]; var st = new uint[Capacity];
      bPos[cur].GetData(pos); bVel[cur].GetData(vel); bState.GetData(st);
      var idx = new List<int>(); for (int i = 0; i < hw; i++) if ((st[i] & 1u) != 0u && (st[i] & 2u) == 0u) idx.Add(i);
      idx.Sort((a1, b1) => ((Vector3)vel[b1]).sqrMagnitude.CompareTo(((Vector3)vel[a1]).sqrMagnitude));
      var sb = new System.Text.StringBuilder(); int over8 = 0; foreach (int i in idx) if (((Vector3)vel[i]).magnitude > 8f) over8++;
      sb.Append(over8 + " over 8 m/s;");
      for (int k = 0; k < n && k < idx.Count; k++) {
        int i = idx[k]; Vector3 p = (Vector3)pos[i] + origin, v = vel[i];
        string near = ""; foreach (var t in tools) if (t.active) near += t.Near(p, 0.15f) ? " ON STEEL" : "";
        sb.Append(" [" + v.magnitude.ToString("0.0") + " m/s v " + v.ToString("0.0") + ", " + (p.y - WinH(p.x, p.z)).ToString("0.00") + " m up, soil " + ((st[i] >> 3) & 3u) + ", state " + st[i].ToString("x") + near + "]");
      }
      return sb.ToString();
    }
    public void Diag(out float maxSpeed, out float meanSpeed, out float maxY, out float minY, out int bad) {
      var pos = new Vector4[Capacity]; var vel = new Vector4[Capacity]; var st = new uint[Capacity];
      bPos[cur].GetData(pos); bVel[cur].GetData(vel); bState.GetData(st);
      for (int i = 0; i < hw; i++) { pos[i].x += origin.x; pos[i].y += origin.y; pos[i].z += origin.z; }
      DiagOver005 = 0; DiagOver05 = 0; maxSpeed = 0f; meanSpeed = 0f; maxY = -1e9f; minY = 1e9f; bad = 0; int n = 0;
      for (int i = 0; i < hw; i++) {
        if ((st[i] & 1u) == 0u) continue;
        float s = new Vector3(vel[i].x, vel[i].y, vel[i].z).magnitude;
        if (float.IsNaN(s) || float.IsNaN(pos[i].y) || float.IsInfinity(pos[i].y)) { bad++; continue; }
        if (s > 0.05f) DiagOver005++; if (s > 0.5f) DiagOver05++; maxSpeed = Mathf.Max(maxSpeed, s); meanSpeed += s; maxY = Mathf.Max(maxY, pos[i].y); minY = Mathf.Min(minY, pos[i].y); n++;
      }
      if (n > 0) meanSpeed /= n;
    }

    public static GrainSim Ensure() {
      if (I != null) return I;
      if (!Wanted) return null;
      ApplyArgs();
      var go = new GameObject("GrainSim"); DontDestroyOnLoad(go);
      var g = go.AddComponent<GrainSim>();
      if (!g.Init()) { failed = true; Destroy(go); return null; }
      I = g;
      GrainPerf.Ensure();
      g.snapWanted = true;
      return g;
    }

    // ------------------------------------------------------------ GPU state
    ComputeShader cs;
    int kReseed, kAge, kClear, kPredict, kScanBlocks, kScanSums, kScatter, kWakeNear, kBuild, kSolve, kVelocity, kSpawn, kKill, kSettle, kToolClear, kShift, kCopyPrev;
    ComputeBuffer bPrevPos; ComputeBuffer[] bPos = new ComputeBuffer[2], bVel = new ComputeBuffer[2], bIter = new ComputeBuffer[2];
    ComputeBuffer bPred, bLoc, bKey, bCounts, bFill, bStarts, bBlockSums, bBlockOff, bSorted, bCId, bCLam, bCAnch, bExtLam, bExtAnch, bTLam, bState, bAwake, bStats, bArgs;
    ComputeBuffer bGround, bGroundRise, bTools, bBoxes, bPoses, bToolAcc, bSpawnData, bSpawnSlot, bKillData, bSettleList, bSettleCnt;
    int cur;                       // which of bPos / bVel is the current state
    bool inited;

    /// <summary>(exc5) Carry assist and hold only act on grains that are supported (touching the container's steel or resting on a supported grain), so a clump tipped in from a bucket falls through the truck's air instead of freezing in it. `-gnosupport` = the old rule.</summary>
    public static bool SupportGate = !GrainArgs.Flag("-gnosupport");
    /// <summary>(Nov 29 2026) The overflow lying on a lifted bucket's packed load comes to rest moving with the bucket, not the world (off: flung when a swing stops).</summary>
    public static bool OverflowNear = true;
    struct TP { public Vector4 p0, p1, q0, q1; }
    struct TI { public Vector4 capMin, capMax, misc, lid, soft, pp, pq; }
    struct BL { public Vector4 c, h, q; }

    // ------------------------------------------------------------ CPU bookkeeping
    readonly List<GrainTool> tools = new List<GrainTool>();
    bool[] alive; int[] slotStep; byte[] slotSoil; float[] slotGold; readonly Stack<int> free = new Stack<int>();
    int hw;                        // slots 0..hw-1 may be in use
    public int AliveCount { get; private set; }
    public int HighWater { get { return hw; } }
    int stepNo;
    readonly List<Vector4> spawnData = new List<Vector4>(); readonly List<uint> spawnSlots = new List<uint>();
    readonly List<Vector4> killData = new List<Vector4>();
    public float[] gh = new float[GN * GN]; public float gx0, gz0; public bool WindowValid { get; private set; }
    int bandRow;
    /// <summary>(perf2) Ground rows re-read from the world each physics step (the whole window comes round in 225 / this many steps). Every fine-ground edit also marks its own nodes (OnFineCell), so the band only has to find changes nobody announced. It was 14 (about 0.9 ms a step); -prows 14 restores it.</summary>
    public static int BandRows = Mathf.Clamp((int)ArgF("-prows", 5f), 1, 64);
    /// <summary>(Dec 8 2026) false: the ground under the grains is swept every step even with all of them asleep and no machine at work (the old way).</summary>
    public static bool QuietRows = true; public static int QuietRowSteps; public static float QuietFar = 90f;
    /// <summary>(tests) what keeps the ground sweep going: grains awake, coming or going, and the steel at work.</summary>
    public string QuietWhy() { var qc = Mining.TuftRenderer.ActiveCamera(); var sb = new System.Text.StringBuilder($"window at {WindowCenter:0}, camera {(qc != null ? qc.name + " at " + qc.transform.position.ToString("0") : "none")}, moved {Recentres} times; {AliveCount} grains, {AwakeCount} awake, {spawnSlots.Count} coming, {killData.Count} going; steel at work:"); foreach (var t in tools) if (t.active) sb.Append(" " + (t.hasOwner && t.owner != null ? t.owner.name : "(none)") + (t.carry ? " carry" : " push")); return sb.ToString(); }
    // ---- simulation origin: every position on the GPU is relative to this point (a float near y 594 / z -3700 is too coarse for a resting grain's 0.04 mm per substep)
    Vector3 origin; bool originSet;
    public Vector3 Origin { get { return origin; } }
    public static bool AutoRebase = true;
    float[] ghLocal = new float[GN * GN];
    /// <summary>The ground the grains collide with (world heights). It follows the real ground at once when that drops (a cut) and rises toward
    /// it at no more than GroundRise m/s (settling, slumping and cave-ins), carrying the grains on it up by the same amount each step.</summary>
    float[] ghGpu = new float[GN * GN], riseArr = new float[GN * GN]; bool ghGpuValid;
    public static float GroundRise = ArgF("-grise", 2f);
    public float GroundRiseMax;
    void UploadGround() { UploadGround(1f / 60f); }
    /// <summary>(perf) Upload only the ground nodes that changed or are still rising, as a range, not all 50 000 every physics step. -pnofastupload = the old full upload.</summary>
    public static bool FastUpload = !GrainArgs.Flag("-pnofastupload");
    readonly List<int> upAct = new List<int>(); bool[] inAct = new bool[GN * GN]; float upOy;
    void Act(int i) { if (!inAct[i]) { inAct[i] = true; upAct.Add(i); } }
    int ghChanges, ghChanges0;
    void SetGh(int i, float v) { if (gh[i] != v) { gh[i] = v; Act(i); ghChanges++; } }
    void UploadGround(float stepDt) {
      long pU = GrainPerf.T();
      float oy = origin.y, maxUp = GroundRise * stepDt; GroundRiseMax = 0f;
      if (!FastUpload || !ghGpuValid || upOy != oy) {
        for (int i = 0; i < gh.Length; i++) {
          float t = gh[i], r = 0f;
          if (!ghGpuValid || t <= ghGpu[i]) ghGpu[i] = t;
          else { r = Mathf.Min(t - ghGpu[i], maxUp); ghGpu[i] += r; if (t - ghGpu[i] > GroundRiseMax) GroundRiseMax = t - ghGpu[i]; }
          riseArr[i] = ghGpuValid ? r : 0f;
          ghLocal[i] = ghGpu[i] - oy;
        }
        ghGpuValid = true; upOy = oy;
        for (int q = 0; q < upAct.Count; q++) inAct[upAct[q]] = false;
        upAct.Clear();
        for (int i = 0; i < gh.Length; i++) if (ghGpu[i] != gh[i] || riseArr[i] != 0f) Act(i);
        GrainPerf.Add(GrainPerf.UpLoop, pU); pU = GrainPerf.T();
        bGround.SetData(ghLocal); bGroundRise.SetData(riseArr);
        GrainPerf.Add(GrainPerf.UpSet, pU);
        return;
      }
      int lo = int.MaxValue, hi = -1, keep = 0;
      for (int q = 0; q < upAct.Count; q++) {
        int i = upAct[q];
        float t = gh[i], r = 0f;
        if (t <= ghGpu[i]) ghGpu[i] = t;
        else { r = Mathf.Min(t - ghGpu[i], maxUp); ghGpu[i] += r; if (t - ghGpu[i] > GroundRiseMax) GroundRiseMax = t - ghGpu[i]; }
        riseArr[i] = r; ghLocal[i] = ghGpu[i] - oy;
        if (i < lo) lo = i; if (i > hi) hi = i;
        if (ghGpu[i] != gh[i] || r != 0f) upAct[keep++] = i; else inAct[i] = false;
      }
      upAct.RemoveRange(keep, upAct.Count - keep);
      GrainPerf.Add(GrainPerf.UpLoop, pU); pU = GrainPerf.T();
      if (hi >= lo) { bGround.SetData(ghLocal, lo, lo, hi - lo + 1); bGroundRise.SetData(riseArr, lo, lo, hi - lo + 1); }
      GrainPerf.Add(GrainPerf.UpSet, pU);
    }
    /// <summary>Fine ground cells changed since the last step (from GrainGround.OnFineCell): re-read at once, not when the band comes round.</summary>
    readonly HashSet<int> dirtyNodes = new HashSet<int>();
    void OnFineCellChanged(float x, float z) {
      if (!WindowValid) return;
      int ix = Mathf.RoundToInt((x - gx0) / GrainGround.FC), iz = Mathf.RoundToInt((z - gz0) / GrainGround.FC);
      for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) {
        int a = ix + dx, b = iz + dz; if (a < 0 || b < 0 || a >= GN || b >= GN) continue;
        dirtyNodes.Add(b * GN + a);
      }
    }
    void RefreshDirty() {
      foreach (int k in dirtyNodes) { int x = k % GN, z = k / GN; SetGh(k, GrainGround.Height(gx0 + x * GrainGround.FC, gz0 + z * GrainGround.FC)); }
      dirtyNodes.Clear(); GrainGround.HookEpoch++;   // (perf8) the set is empty: vertices reported from now on are reported again
    }
    /// <summary>Move the simulation origin to `n` (whole metres): every stored position shifts, nothing moves in the world.</summary>
    public void Rebase(Vector3 n) {
      n = new Vector3(Mathf.Round(n.x), Mathf.Round(n.y), Mathf.Round(n.z));
      if (originSet && n == origin) return;
      if (originSet && hw > 0) {
        Vector3 d = origin - n;
        cs.SetInt("count", hw); cs.SetVector("shiftDelta", d);
        foreach (var b in new[] { bPos[0], bPos[1], bPrevPos, bPred, bIter[0], bIter[1] }) { cs.SetBuffer(kShift, "shiftBuf", b); cs.Dispatch(kShift, (hw + 255) / 256, 1, 1); }
        Rebases++;
      }
      origin = n; originSet = true;
      if (WindowValid) UploadGround();
    }
    public int Rebases, PlateFixes, EmitBelow, TeleportsSeen;
    void CheckRebase() {
      if (!WindowValid) return;
      Vector3 c = WindowCenter; c.y = gh[GN * GN / 2 + GN / 2];
      if (!originSet || (AutoRebase && (Mathf.Abs(c.x - origin.x) > 24f || Mathf.Abs(c.z - origin.z) > 24f || Mathf.Abs(c.y - origin.y) > 24f))) Rebase(c);
    }
    public Vector3 WindowCenter { get { return new Vector3(gx0 + GN * 0.5f * GrainGround.FC, 0, gz0 + GN * 0.5f * GrainGround.FC); } }
    // stats the tests read
    public uint LastRescueState; public float LastRescueSpeed, LastRescueContacts; public Vector4 LastRescue; public float LastRescuePrevY;
    public int Rescued, ContactOverflow, ContactTotal, ToolDeep, AwakeCount, AliveGpu, NotStillSpeed, NotStillContacts, Wakes;
    // (FPS-BaseBuilder: kept in doubles: tens of thousands of grains of 1.25 L added into a float drifted by a hundredth of a m3)
    double settledV, spawnedV, digV;
    public float SettledVolume => (float)settledV; public float SpawnedVolume => (float)spawnedV; public float DigVolume => (float)digV;
    public int SettledGrains, SpawnedGrains;
    public float StepMs;           // CPU time of the last Step (dispatching)
    public static event Action<GrainSim> Stepped;

    readonly float[] remainder = new float[4];

    // ------------------------------------------------------------ setup
    bool Init() {
      if (!SystemInfo.supportsComputeShaders) return false;
      cs = Resources.Load<ComputeShader>("Shaders/GrainSolver");
      if (cs == null) { Debug.LogWarning("GrainSim: GrainSolver.compute missing"); return false; }
      try {
        KernelsOk = cs.IsSupported(cs.FindKernel("Solve")) && cs.IsSupported(cs.FindKernel("Velocity")) && cs.IsSupported(cs.FindKernel("Predict"));
        if (!KernelsOk) Debug.LogError("[GRAIN] the grain solver shader did not compile: grain dirt cannot run");
        // never let a slow frame snowball: Unity runs extra physics steps to catch up after a long frame, and each one runs the whole grain solver again,
        // which makes the next frame longer still. At most three steps a frame; under that the game slows down a little instead of seizing up.
        Time.maximumDeltaTime = Mathf.Min(Time.maximumDeltaTime, 0.05f);
        if (GRef) GrainSoil.UseReferenceRepose();
        kClear = cs.FindKernel("Clear"); kPredict = cs.FindKernel("Predict"); kScanBlocks = cs.FindKernel("ScanBlocks"); kScanSums = cs.FindKernel("ScanSums");
        kScatter = cs.FindKernel("Scatter"); kWakeNear = cs.FindKernel("WakeNear"); kBuild = cs.FindKernel("Build"); kSolve = cs.FindKernel("Solve");
        kVelocity = cs.FindKernel("Velocity"); kSpawn = cs.FindKernel("SpawnK"); kKill = cs.FindKernel("KillK"); kSettle = cs.FindKernel("SettleScan"); kToolClear = cs.FindKernel("ToolClear"); kShift = cs.FindKernel("Shift"); kCopyPrev = cs.FindKernel("CopyPrev"); kReseed = cs.FindKernel("Reseed"); kAge = cs.FindKernel("AgeSleepers");
      } catch (Exception e) { Debug.LogWarning("GrainSim: kernels: " + e.Message); return false; }
      int n = Capacity;
      bPrevPos = new ComputeBuffer(n, 16);
      for (int i = 0; i < 2; i++) { bPos[i] = new ComputeBuffer(n, 16); bVel[i] = new ComputeBuffer(n, 16); bIter[i] = new ComputeBuffer(n, 16); }
      bPred = new ComputeBuffer(n, 16); bLoc = new ComputeBuffer(n, 16);
      bKey = new ComputeBuffer(n, 4); bSorted = new ComputeBuffer(n, 4); bState = new ComputeBuffer(n, 4);
      bCounts = new ComputeBuffer(KEYS, 4); bFill = new ComputeBuffer(KEYS, 4); bStarts = new ComputeBuffer(KEYS, 4);
      bBlockSums = new ComputeBuffer(512, 4); bBlockOff = new ComputeBuffer(512, 4);
      bCId = new ComputeBuffer(n * K, 4); bCLam = new ComputeBuffer(n * K, 4); bCAnch = new ComputeBuffer(n * K, 16);
      bExtLam = new ComputeBuffer(n, 4); bExtAnch = new ComputeBuffer(n, 16); bTLam = new ComputeBuffer(n, 4);
      bAwake = new ComputeBuffer(1, 4); bStats = new ComputeBuffer(48, 4);
      bArgs = new ComputeBuffer(4, 4, ComputeBufferType.IndirectArguments);
      bGround = new ComputeBuffer(GN * GN, 4); bGroundRise = new ComputeBuffer(GN * GN, 4);
      GrainGround.OnFineCell -= OnFineCellChanged; GrainGround.OnFineCell += OnFineCellChanged;
      bTools = new ComputeBuffer(MaxTools, 112); bBoxes = new ComputeBuffer(MaxBoxes, 48); bPoses = new ComputeBuffer(MaxSub * MaxTools, 64);
      bToolAcc = new ComputeBuffer(MaxTools * 32, 4);
      bSpawnData = new ComputeBuffer(4096 * 2, 16); bSpawnSlot = new ComputeBuffer(4096, 4); bKillData = new ComputeBuffer(4096, 16);
      bSettleList = new ComputeBuffer(2048, 16); bSettleCnt = new ComputeBuffer(1, 4);
      bState.SetData(new uint[n]); bStats.SetData(new uint[20]); bAwake.SetData(new uint[1]); bSettleCnt.SetData(new uint[1]);
      bCId.SetData(FillU(n * K, 0xFFFFFFFFu));
      alive = new bool[n]; slotStep = new int[n]; slotSoil = new byte[n]; slotGold = new float[n];
      BindStatic();
      BuildMesh();
      inited = true;
      Debug.Log("[GRAIN] ready on " + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType + "), capacity " + n + ", grain radius " + GrainR + " m, bulk volume " + (Vg * 1000f).ToString("0.00") + " L, mass " + GrainMass.ToString("0.0") + " kg");
      return true;
    }
    static uint[] FillU(int n, uint v) { var a = new uint[n]; for (int i = 0; i < n; i++) a[i] = v; return a; }

    void B(int k, string name, ComputeBuffer b) { cs.SetBuffer(k, name, b); }
    void BindStatic() {
      B(kClear, "counts", bCounts); B(kClear, "fill", bFill);
      B(kPredict, "pred", bPred); B(kPredict, "key", bKey); B(kPredict, "counts", bCounts); B(kPredict, "stateW", bState); B(kPredict, "toolAcc", bToolAcc);
      B(kPredict, "locR", bLoc); B(kPredict, "extLamR", bExtLam); B(kPredict, "toolPoses", bPoses); B(kPredict, "tools", bTools); B(kPredict, "boxes", bBoxes); B(kPredict, "ground", bGround); B(kPredict, "groundRise", bGroundRise);
      B(kScanBlocks, "counts", bCounts); B(kScanBlocks, "starts", bStarts); B(kScanBlocks, "blockSums", bBlockSums);
      B(kScanSums, "blockSums", bBlockSums); B(kScanSums, "blockOff", bBlockOff); B(kScanSums, "awakeBuf", bAwake); B(kScanSums, "stats", bStats); B(kScanSums, "argsBuf", bArgs);
      B(kScatter, "keyR", bKey); B(kScatter, "fill", bFill); B(kScatter, "startsR", bStarts); B(kScatter, "blockOffR", bBlockOff); B(kScatter, "sorted", bSorted);
      B(kWakeNear, "killData", bKillData); B(kWakeNear, "countsR", bCounts); B(kWakeNear, "startsR", bStarts); B(kWakeNear, "blockOffR", bBlockOff); B(kWakeNear, "sortedR", bSorted); B(kWakeNear, "stateW", bState); B(kWakeNear, "predR", bPred);
      B(kBuild, "sortedR", bSorted); B(kBuild, "countsR", bCounts); B(kBuild, "startsR", bStarts); B(kBuild, "blockOffR", bBlockOff); B(kBuild, "predR", bPred); B(kBuild, "stateR", bState);
      B(kBuild, "awakeR", bAwake); B(kBuild, "cId", bCId); B(kBuild, "cLam", bCLam); B(kBuild, "cAnch", bCAnch); B(kBuild, "iterDst", bIter[0]); B(kBuild, "extLam", bExtLam); B(kBuild, "tlam", bTLam); B(kBuild, "stats", bStats); B(kBuild, "ground", bGround);   // the warm start of the floor push needs the ground normal
      B(kReseed, "sortedR", bSorted); B(kReseed, "awakeR", bAwake); B(kReseed, "stateR", bState); B(kReseed, "predR", bPred); B(kReseed, "cId", bCId); B(kReseed, "cLam", bCLam); B(kReseed, "iterDst", bIter[0]); B(kReseed, "extLam", bExtLam); B(kReseed, "tlam", bTLam); B(kReseed, "ground", bGround);
      B(kAge, "stateW", bState);
      B(kSolve, "cIdR", bCId); B(kSolve, "cLam", bCLam); B(kSolve, "cAnchR", bCAnch); B(kSolve, "extLam", bExtLam); B(kSolve, "extAnchR", bExtAnch); B(kSolve, "tlam", bTLam); B(kSolve, "toolAcc", bToolAcc);
      B(kSolve, "sortedR", bSorted); B(kSolve, "awakeR", bAwake); B(kSolve, "stateR", bState); B(kSolve, "predR", bPred);
      B(kSolve, "stats", bStats); B(kSolve, "toolPoses", bPoses); B(kSolve, "tools", bTools); B(kSolve, "boxes", bBoxes); B(kSolve, "ground", bGround);
      B(kVelocity, "stateW", bState); B(kVelocity, "cIdR", bCId); B(kVelocity, "cLamR", bCLam); B(kVelocity, "cAnch", bCAnch); B(kVelocity, "extLamR", bExtLam); B(kVelocity, "extAnch", bExtAnch);
      B(kVelocity, "loc", bLoc); B(kVelocity, "tlamR", bTLam); B(kVelocity, "toolAcc", bToolAcc); B(kVelocity, "stats", bStats); B(kVelocity, "predR", bPred); B(kVelocity, "sortedR", bSorted); B(kVelocity, "awakeR", bAwake);
      B(kVelocity, "toolPoses", bPoses); B(kVelocity, "tools", bTools); B(kVelocity, "boxes", bBoxes); B(kVelocity, "ground", bGround);
      B(kSpawn, "spawnData", bSpawnData); B(kSpawn, "spawnSlot", bSpawnSlot); B(kSpawn, "stateW", bState); B(kSpawn, "loc", bLoc);
      B(kKill, "killData", bKillData); B(kKill, "stateW", bState);
      B(kSettle, "stateR", bState); B(kSettle, "tools", bTools); B(kSettle, "toolPoses", bPoses); B(kSettle, "boxes", bBoxes); B(kSettle, "ground", bGround); B(kSettle, "settleList", bSettleList); B(kSettle, "settleCnt", bSettleCnt);
      B(kToolClear, "toolAcc", bToolAcc);
    }

    void OnDestroy() {
      if (I == this) I = null;
      foreach (var b in new[] { bPred, bLoc, bKey, bCounts, bFill, bStarts, bBlockSums, bBlockOff, bSorted, bCId, bCLam, bCAnch, bExtLam, bExtAnch, bTLam, bState, bAwake, bStats, bArgs, bGround, bGroundRise, bTools, bBoxes, bPoses, bToolAcc, bSpawnData, bSpawnSlot, bKillData, bSettleList, bSettleCnt }) if (b != null) b.Release();
      if (bPrevPos != null) bPrevPos.Release();
      for (int i = 0; i < 2; i++) { if (bPos[i] != null) bPos[i].Release(); if (bVel[i] != null) bVel[i].Release(); if (bIter[i] != null) bIter[i].Release(); }
    }

    // ------------------------------------------------------------ tools
    /// <summary>(FPS-BaseBuilder) Tools in use, and their boxes (the GPU takes MaxTools and MaxBoxes).</summary>
    public int ToolsInUse { get { int n = 0; foreach (var t in tools) if (t != null && t.active) n++; return n; } }
    public int BoxesInUse { get { int n = 0; foreach (var t in tools) if (t != null && t.active) n += t.boxes.Count; return n; } }
    public GrainTool AddTool() {
      for (int i = 0; i < tools.Count; i++) if (!tools[i].active) { var r = new GrainTool { slot = i }; tools[i] = r; return r; }
      if (tools.Count >= MaxTools) return null;
      var t = new GrainTool { slot = tools.Count }; tools.Add(t); return t;
    }
    /// <summary>The tool stays in its slot (grains carried by it are let go) but no longer collides.</summary>
    public void RemoveTool(GrainTool t) { if (t != null) { CancelRestore(t); t.active = false; } }
    public int ToolCount { get { return tools.Count; } }

    // ------------------------------------------------------------ the ground window
    public bool Covers(Vector3 p, float margin = 8f) {
      if (!WindowValid) return false;
      float h = GN * 0.5f * GrainGround.FC - margin; Vector3 c = WindowCenter;
      return Mathf.Abs(p.x - c.x) < h && Mathf.Abs(p.z - c.z) < h;
    }
    /// <summary>Put the ground window (GN x GN ground nodes) round a point. Grains left outside it are turned back into ground.</summary>
    /// <summary>(tests) log each move of the window, with who moved it.</summary>
    public static bool LogMoves = System.Environment.GetEnvironmentVariable("GRAIN_LOG_MOVES") == "1";
    public void Center(Vector3 c) {
      float q = 4f * GrainGround.FC;
      float nx = GrainGround.MinX + Mathf.Round((c.x - GN * 0.5f * GrainGround.FC - GrainGround.MinX) / q) * q, nz = GrainGround.MinZ + Mathf.Round((c.z - GN * 0.5f * GrainGround.FC - GrainGround.MinZ) / q) * q;   // (FPS-BaseBuilder: on the dig site's own ground points, so the grains lie on the ground as it is drawn)
      if (WindowValid && Mathf.Approximately(nx, gx0) && Mathf.Approximately(nz, gz0)) return;
      if (WindowValid && AliveCount > 0) FlushOutside(nx, nz);
      if (LogMoves) Debug.Log($"[GRAIN] window moved to ({nx + GN * 0.5f * GrainGround.FC:0}, {nz + GN * 0.5f * GrainGround.FC:0})");
      gx0 = nx; gz0 = nz; WindowValid = true; ghGpuValid = false; dirtyNodes.Clear(); GrainGround.HookEpoch++;   // a new window: no rise from the old one
      graceSteps = 0; System.Array.Clear(gh, 0, gh.Length);      // map2: a new window must not compare with, or take the max of, the OLD window's value at the same index (a different place): a stale 558.29 raised cells to a 3 m wall after two re-centres within 40 steps
      RefreshRows(0, GN - 1); graceSteps = 40;
      if (!originSet) Rebase(new Vector3(WindowCenter.x, gh[GN * GN / 2 + GN / 2], WindowCenter.z));
      UploadGround();
    }
    float[] rowBuf;
    void RefreshRows(int r0, int r1) {
      // (Dec 4 2026) the rows' ground read in one go (GrainGround.Heights): one by one, a moved window's 200 000 points took 30 ms
      if (rowBuf == null) rowBuf = new float[GN * GN];
      GrainGround.Heights(gx0, gz0, GrainGround.FC, GN, r0, r1, rowBuf);
      for (int z = r0; z <= r1; z++) for (int x = 0; x < GN; x++) {
        float nh = rowBuf[z * GN + x], oh = gh[z * GN + x];
        if (WindowValid && jumpLogs < 6 && Mathf.Abs(nh - oh) > 3f && oh != 0f) { jumpLogs++; Debug.Log("[GRAIN] ground window jump at (" + (gx0 + x * GrainGround.FC) + ", " + (gz0 + z * GrainGround.FC) + "): " + oh + " -> " + nh); }
        // right after the window was placed, heights may still be settling (earthworks, tiles): never let a node drop under a grain then
        if (graceSteps > 0 && oh != 0f) nh = Mathf.Max(nh, oh);
        SetGh(z * GN + x, nh);
      }
    }
    int graceSteps;
    int jumpLogs;
    /// <summary>Re-read the whole ground window now (after big earthworks).</summary>
    /// <summary>Test: how violently free grains move: count faster than 3 m/s, the fastest, the highest above the ground (blocks).</summary>
    public void SprayStats(out int fast, out float fastest, out float highest, out int freeN) {
      var pos = new Vector4[Capacity]; var vel = new Vector4[Capacity]; var st = new uint[Capacity];
      bPos[cur].GetData(pos); bVel[cur].GetData(vel); bState.GetData(st);
      for (int i = 0; i < hw; i++) { pos[i].x += origin.x; pos[i].y += origin.y; pos[i].z += origin.z; }
      fast = 0; fastest = 0f; highest = -1e9f; freeN = 0;
      for (int i = 0; i < hw; i++) {
        if ((st[i] & 1u) == 0u) continue; freeN++;
        float sp = new Vector3(vel[i].x, vel[i].y, vel[i].z).magnitude; if (sp > 3f) fast++; if (sp > fastest) fastest = sp;
        float h = pos[i].y - WinH(pos[i].x, pos[i].z); if (h > highest) highest = h;
      }
    }
    /// <summary>Spray measure from the latest completed readback (never stalls): awake grains faster than 3 m/s, the fastest, the highest above the ground under it (grains inside the ground window only), awake count.</summary>
    public void SprayLatest(out int fast, out float fastest, out float highest, out int freeN) {
      fast = 0; fastest = 0f; highest = -1e9f; freeN = 0; snapWanted = true;
      if (snapState == null) return;
      for (int i = 0; i < snapState.Length; i++) {
        uint st = snapState[i]; if ((st & 1u) == 0u || (st & 2u) != 0u) continue;
        Vector4 v = snapVel[i], p = snapPos[i];
        bool withTool = false; foreach (var t in tools) if (t.active && t.Near(new Vector3(p.x, p.y, p.z), 0.35f)) { withTool = true; break; }      // riding in or pushed along by the steel: not spray
        if (withTool) continue; freeN++;
        // spray = dirt thrown sideways or upward; dirt falling (out of a lifted bucket, off a heap) is not spray, whatever its speed
        float sideways = new Vector2(v.x, v.z).magnitude, up = Mathf.Max(0f, v.y), sp = Mathf.Sqrt(sideways * sideways + up * up);
        if (sp > 3f) fast++; if (sp > fastest) fastest = sp;
        // the highest rise counts only dirt going up or sideways (a grain still falling from a lifted bucket is not thrown)
        if ((up > 0.5f || sideways > 1.5f) && Covers(new Vector3(p.x, p.y, p.z), 0f)) { float h = p.y - WinH(p.x, p.z); if (h > highest) highest = h; }
      }
    }
    public void ForceRefresh() { if (!WindowValid) return; RefreshRows(0, GN - 1); UploadGround(); }
    /// <summary>The ground changed here (a dig, a deposit): re-read the nodes round it now.</summary>
    public void RefreshAround(Vector3 p, float r) {
      if (!WindowValid) return;
      int x0 = Mathf.Max(0, Mathf.FloorToInt((p.x - r - gx0) / GrainGround.FC)), x1 = Mathf.Min(GN - 1, Mathf.CeilToInt((p.x + r - gx0) / GrainGround.FC));
      int z0 = Mathf.Max(0, Mathf.FloorToInt((p.z - r - gz0) / GrainGround.FC)), z1 = Mathf.Min(GN - 1, Mathf.CeilToInt((p.z + r - gz0) / GrainGround.FC));
      for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) SetGh(z * GN + x, GrainGround.Height(gx0 + x * GrainGround.FC, gz0 + z * GrainGround.FC));
    }
    public float WinHeight(float x, float z) { return WinH(x, z); }
    float WinH(float x, float z) {
      float fx = Mathf.Clamp((x - gx0) / GrainGround.FC, 0f, GN - 1.001f), fz = Mathf.Clamp((z - gz0) / GrainGround.FC, 0f, GN - 1.001f);
      int ix = (int)fx, iz = (int)fz; float tx = fx - ix, tz = fz - iz; int k = iz * GN + ix;
      return Mathf.Lerp(Mathf.Lerp(gh[k], gh[k + 1], tx), Mathf.Lerp(gh[k + GN], gh[k + GN + 1], tx), tz);
    }

    // ------------------------------------------------------------ grains in and out
    int AllocSlot() {
      if (free.Count > 0) return free.Pop();
      if (hw < Capacity) return hw++;
      return -1;
    }
    public int FreeSlots { get { return free.Count + (Capacity - hw); } }
    /// <summary>(FPS-BaseBuilder) Grains put somewhere else by Relocate so far (tests).</summary>
    public int Relocated;
    /// <summary>(tests) Clods cut at the lip that were put short of where they'd have gone, the steel in the way.</summary>
    public static int LipHeld;
    /// <summary>(tests) The step a slot's grain was made on: a slot freed and used again holds another grain.</summary>
    public int SlotBorn(int i) => slotStep != null && i >= 0 && i < slotStep.Length ? slotStep[i] : 0;
    /// <summary>(tests) With a tool set: where each new grain is put, in that tool's frame as it is then.</summary>
    public static GrainTool EmitLogTool; public static readonly List<Vector3> EmitLog = new List<Vector3>();
    /// <summary>(tests) Every grain's place as drawn this frame (DrawnStamp: the frame it was drawn in), and a call when they're all in.</summary>
    public bool KeepDrawn; public Vector3[] DrawnAll = new Vector3[0]; public int[] DrawnStamp = new int[0]; public System.Action OnDrawn;
    public int[] DrawnHow = new int[0]; public int DrawnCopyStep => drawStep; public float DrawnAhead; public string[] DrawnDbg = new string[0];
    /// <summary>(FPS-BaseBuilder) The grain in `slot` (at `from`) is put at `p` moving at `v` instead: the same dirt, its soil and its gold, as a
    /// fresh grain (nothing dug, nothing settled: the books don't change). False if it can't be done this step.</summary>
    public bool Relocate(int slot, Vector3 from, Vector3 p, Vector3 v) {
      if (!inited || slot < 0 || slot >= hw || !alive[slot] || spawnData.Count >= 8192) return false;
      int s = AllocSlot(); if (s < 0) return false;
      int mat = slotSoil[slot]; float gold = slotGold[slot];
      Kill(slot, from);
      spawnData.Add(new Vector4(p.x, p.y, p.z, mat)); spawnData.Add(new Vector4(v.x, v.y, v.z, 0)); spawnSlots.Add((uint)s);
      alive[s] = true; slotStep[s] = stepNo + 1; slotSoil[s] = (byte)mat; slotGold[s] = gold; AliveCount++;
      Relocated++;
      return true;
    }
    /// <summary>Queue one grain. Returns its slot, or -1 when the pool is full.</summary>
    public int SpawnRaw(Vector3 p, Vector3 v, int mat, bool bornHeld = false, float gold = 0f) {
      if (spawnData.Count >= 8192) return -1;
      int s = AllocSlot(); if (s < 0) return -1;
      spawnData.Add(new Vector4(p.x, p.y, p.z, mat + (bornHeld ? 4 : 0) + (Mathf.Clamp(EmitDamp, 0, 3) << 3))); spawnData.Add(new Vector4(v.x, v.y, v.z, 0)); spawnSlots.Add((uint)s);
      alive[s] = true; slotStep[s] = stepNo + 1; slotSoil[s] = (byte)Mathf.Clamp(mat, 0, 3); slotGold[s] = gold; AliveCount++; SpawnedGrains++; spawnedV += Vg;
      return s;
    }

    /// <summary>Ground of volume `vol` (bank m3) was just cut away over a square of half-width `half` centred at `at` (at.y = the new surface, `surf` = the old one): it becomes
    /// grains inside the removed slab, on a fixed staggered lattice (spacing 1.25 diameters, layers 0.8 diameter apart, every other layer shifted half a spacing, +/-0.1 radius
    /// jitter), each pushed out of any tool steel through the nearest allowed face, added at rest. No check against live grains, no queue, no refusal: overlap is the solver's to ease
    /// apart. Only a full grain pool makes fewer; the shortfall stays in the per-material remainder (the ledger counts it).</summary>
    public void Emit(Vector3 at, float half, float surf, float vol, int mat, float goldPerM3 = 0f) {
      if (vol <= 0f) return;
      long pTe = GrainPerf.T(); long pPo = 0;
      mat = Mathf.Clamp(mat, 0, 3);
      digV += vol;
      float v = vol + remainder[mat]; remainder[mat] = 0f;
      int want = Mathf.FloorToInt(v / Vg + 0.001f);
      float d = 2f * GrainR, sp = 1.25f * d;
      int n = Mathf.Max(1, Mathf.FloorToInt(2f * half / sp) + 1), perLayer = n * n;
      var into = EmitInto != null && EmitInto.active && EmitInto.hasLid && EmitInto.lidTab != null && EmitInto.lidTab.Length >= GrainTool.LidN ? EmitInto : null;
      int intoNx = 1, intoNz = 1; float intoX = 0f, intoZ = 0f;
      if (into != null) {
        float wx = (into.capMax.x - into.capMin.x) - 5f * GrainR, lz = into.lid.y - into.lid.x;
        intoNx = Mathf.Max(1, Mathf.FloorToInt(wx / sp) + 1); intoNz = Mathf.Clamp(Mathf.RoundToInt(0.3f * lz / sp), 3, 8); perLayer = intoNx * intoNz;
        intoX = 0.5f * (into.capMin.x + into.capMax.x) - 0.5f * (intoNx - 1) * sp - 0.125f * sp; intoZ = into.lid.x + 0.78f * lz;
      }
      Vector3 lipW = Vector3.zero, lipBack = Vector3.zero, lipAcross = Vector3.zero; int lipLayers = 1; Vector3 lipIn = Vector3.zero; bool lipInOk = false, lipClear = false;
      if (into != null && EmitAtLip) {
        Vector3 tl = new Vector3(0.5f * (into.capMin.x + into.capMax.x), into.lid.z, into.lid.y);   // (the cutting edge's middle, in the tool's frame)
        lipW = into.pos + into.rot * tl;
        // (the way the edge is going, level: over the last step; standing still or placed, the way the teeth point)
        Vector3 tv = (lipW - (into.stepFromPos + into.stepFromRot * tl)) / Mathf.Max(1e-3f, lastStepDt); tv.y = 0f;
        Vector3 teeth = into.rot * Vector3.forward; teeth.y = 0f;
        Vector3 trav = tv.sqrMagnitude > 0.0025f && tv.sqrMagnitude < 900f ? tv.normalized : teeth.sqrMagnitude > 1e-4f ? teeth.normalized : Vector3.forward;
        lipBack = -trav; lipAcross = into.rot * Vector3.right;
        // (back along the bucket's own length, never across it: swung sideways while cutting, the rows went off across the bucket, and the
        // outermost clods came loose in the seam where a side meets the floor and fell out through it)
        lipBack -= Vector3.Dot(lipBack, lipAcross) * lipAcross;
        if (lipBack.sqrMagnitude < 0.04f) { lipBack = -(into.rot * Vector3.forward); lipBack -= Vector3.Dot(lipBack, lipAcross) * lipAcross; }
        lipBack = lipBack.sqrMagnitude > 1e-6f ? lipBack.normalized : -(into.rot * Vector3.forward);
        float uncut = GrainGround.Height(lipW.x + trav.x * 4f * sp, lipW.z + trav.z * 4f * sp);
        lipLayers = Mathf.Clamp(Mathf.FloorToInt((uncut - lipW.y) / (0.8f * d)), 1, 16);
        // (a clod's width and more clear of the sides: the outermost ones touched the side plates, and now and then one went out where a side meets the floor)
        intoNx = Mathf.Max(1, Mathf.FloorToInt(((into.capMax.x - into.capMin.x) - 8f * GrainR) / sp) + 1);
        perLayer = intoNx * lipLayers;   // (here: the clods of one row, a curtain as tall as the bite)
        // (a place just inside the mouth, clear of the steel: each clod is reached from there, so none is put inside a plate or beyond it)
        Vector3 cc = 0.5f * (into.capMin + into.capMax);
        for (float f = 0.12f; f <= 0.61f && !lipInOk; f += 0.07f) { lipIn = Vector3.Lerp(tl, cc, f); lipInOk = into.DrawFree(lipIn, lipIn, GrainR); }
      }
      float bottom = at.y + GrainR, top = Mathf.Max(surf - GrainR, bottom);
      int made = 0;
      for (int i = 0; i < want; i++) {
        if (FreeSlots == 0) break;
        int layer = i / perLayer, k = i % perLayer, ix = k % n, iz = k / n;
        float off = (layer & 1) == 1 ? 0.5f * sp : 0f;
        float x = at.x + (ix - 0.5f * (n - 1)) * sp + off + (UnityEngine.Random.value - 0.5f) * 0.2f * GrainR;
        float z = at.z + (iz - 0.5f * (n - 1)) * sp + (UnityEngine.Random.value - 0.5f) * 0.2f * GrainR;
        float y = Mathf.Clamp(at.y + GrainR + layer * 0.8f * d, bottom, top);
        y = Mathf.Max(y, GrainGround.Height(x, z) + GrainR + 0.005f + layer * 0.8f * d);   // the ground between cells is blended from its corners: never start a grain under the surface at its own spot (it would be taken as pressed-in dirt and settle at once)
        if (into != null && EmitAtLip) {
          int row = i / perLayer, lay = k / intoNx, ixx = k % intoNx; float stag = (lay & 1) == 1 ? 0.5f * sp : 0f;
          Vector3 w = lipW + lipAcross * ((ixx - 0.5f * (intoNx - 1)) * sp + 0.5f * stag + (UnityEngine.Random.value - 0.5f) * 0.2f * GrainR)
            + lipBack * ((0.75f + row) * sp + stag + (UnityEngine.Random.value - 0.5f) * 0.2f * GrainR) + Vector3.up * (GrainR + lay * 0.8f * d);
          x = w.x; z = w.z; y = Mathf.Max(w.y, GrainGround.Height(x, z) + GrainR + 0.005f);
          {
            // (and across, inside the bucket's width with a clod's width to spare)
            Vector3 lc = Quaternion.Inverse(into.rot) * (new Vector3(x, y, z) - into.pos);
            float cx = Mathf.Clamp(lc.x, into.capMin.x + 3f * GrainR, into.capMax.x - 3f * GrainR);
            if (cx != lc.x) { lc.x = cx; Vector3 wc = into.pos + into.rot * lc; x = wc.x; y = wc.y; z = wc.z; }
          }
          // (a clod whose place is clear stays there, in the bucket or out of it, where it was cut: pushed out of the steel near the floor's
          // outside, it went through the plate. One in a plate goes out of it the nearest way, and if that still leaves it in the steel, to
          // the last clear place on the way to it from just inside the mouth. Sent there whenever a plate stood between, most of a cut was
          // put in one place deep inside, a teleport, and the heap of them burst)
          lipClear = false;
          if (lipInOk) {
            Vector3 l = Quaternion.Inverse(into.rot) * (new Vector3(x, y, z) - into.pos);
            lipClear = into.DrawFree(l, l, 0.6f * GrainR);
          }
        } else if (into != null) {
          float lz = intoZ - (k / intoNx) * sp + (UnityEngine.Random.value - 0.5f) * 0.2f * GrainR;
          float lx = intoX + (k % intoNx) * sp + 0.5f * off + (UnityEngine.Random.value - 0.5f) * 0.2f * GrainR;
          Vector3 w = into.pos + into.rot * new Vector3(lx, into.LidY(lz) - 2.5f * GrainR - layer * 0.8f * d, lz);
          x = w.x; z = w.z; y = Mathf.Max(w.y, GrainGround.Height(x, z) + GrainR + 0.005f);
        }
        pPo = GrainPerf.T(); Vector3 p = lipClear ? new Vector3(x, y, z) : PushOutOfSteel(new Vector3(x, y, z)); GrainPerf.Add(GrainPerf.PushOut, pPo);
        if (!lipClear && lipInOk) {
          Vector3 lp = Quaternion.Inverse(into.rot) * (p - into.pos);
          if (!into.DrawFree(lp, lp, 0f)) { p = into.pos + into.rot * into.DrawUpTo(lipIn, lp, GrainR); LipHeld++; }
        }
        if (EmitLogTool != null) EmitLog.Add(Quaternion.Inverse(EmitLogTool.rot) * (p - EmitLogTool.pos));
        if (SpawnRaw(p, Vector3.zero, mat, false, goldPerM3 * Vg) < 0) break; made++;   // (a full spawn queue: the rest waits in the remainder, it was lost)
      }
      v -= made * Vg; remainder[mat] += Mathf.Max(0f, v);
      RefreshAround(at, half + 0.6f);
      GrainPerf.Add(GrainPerf.Emit, pTe);
    }
    public float PendingVolume { get { float v = 0f; for (int i = 0; i < 4; i++) v += remainder[i]; return v; } }

    /// <summary>Up to three passes over every tool box: a point inside a box (half extents + 5 cm) leaves through the nearest allowed face (+1 cm). Not allowed: a face pointing down
    /// (normal y < -0.3), the face trailing the box's motion (normal . direction of motion < -0.85), the outward side of a shell plate (so the dirt goes into the cavity).</summary>
    Vector3 PushOutOfSteel(Vector3 p) {
      for (int pass = 0; pass < 3; pass++) {
        bool moved = false;
        foreach (var t in tools) {
          if (!t.active) continue;
          // (perf) a tool whose steel can't reach this point: a dig by the 150 t spawned thousands of grains a frame, each tried against every box of every tool three times
          if (t.reach > 0f && (p - t.pos).sqrMagnitude > (t.reach + 0.1f) * (t.reach + 0.1f)) continue;
          Quaternion inv = Quaternion.Inverse(t.rot);
          Vector3 cc = 0.5f * (t.capMin + t.capMax);
          foreach (var b in t.boxes) {
            Vector3 l = inv * (p - t.pos);
            Quaternion qi = Quaternion.Inverse(b.q);
            Vector3 bl = qi * (l - b.c);
            Vector3 h = b.h + Vector3.one * 0.05f;
            if (Mathf.Abs(bl.x) >= h.x || Mathf.Abs(bl.y) >= h.y || Mathf.Abs(bl.z) >= h.z) continue;
            // a shell plate: thin along one axis; its outward side faces away from the cavity centre
            int thin = b.h.x <= b.h.y && b.h.x <= b.h.z ? 0 : (b.h.y <= b.h.z ? 1 : 2);
            float hmin = b.h[thin], hmid = Mathf.Max(b.h[(thin + 1) % 3], b.h[(thin + 2) % 3]);
            bool plate = hmin < 0.5f * hmid;
            Vector3 outward = Vector3.zero;
            if (plate) { Vector3 ax = Vector3.zero; ax[thin] = 1f; Vector3 axTool = b.q * ax; outward = Vector3.Dot(axTool, cc - b.c) > 0f ? -axTool : axTool; }
            Vector3 vel = t.PointVel(t.pos + t.rot * b.c, 1f / 60f); Vector3 vdir = vel.magnitude > 0.05f ? vel.normalized : Vector3.zero;
            float best = 1e9f; int bestAxis = -1; float bestSign = 0f;
            for (int a = 0; a < 3; a++) for (int sgn = -1; sgn <= 1; sgn += 2) {
              Vector3 ax = Vector3.zero; ax[a] = sgn;
              Vector3 nTool = b.q * ax; Vector3 nWorld = t.rot * nTool;
              if (nWorld.y < -0.3f) continue;
              if (vdir != Vector3.zero && Vector3.Dot(nWorld, vdir) < -0.85f) continue;
              if (plate && Vector3.Dot(nTool, outward) > 0.7f) continue;
              float dist = h[a] - sgn * bl[a];
              if (dist < best) { best = dist; bestAxis = a; bestSign = sgn; }
            }
            if (bestAxis < 0) continue;
            bl[bestAxis] = bestSign * (h[bestAxis] + 0.01f);
            p = t.pos + t.rot * (b.c + b.q * bl); moved = true;
          }
        }
        if (!moved) break;
      }
      return p;
    }

    // ------------------------------------------------------------ the step
    void FixedUpdate() { if (ManualStepping || !inited) return; long t0 = Core.LagParts.T(); StepOnce(Time.fixedDeltaTime); Core.LagParts.GrainStepMs += Core.LagParts.Since(t0); }

    float stepTimer; int stepsThisFrame; int lastFrame = -1;
    /// <summary>Physics steps skipped because a slow frame ran more than 4 of them: the machines moved during those, so the next grain step
    /// covers their time too (more substeps of the same length). Without this the bucket's motion over several steps reached the grains as
    /// one step: steel two to four times faster than it really moved, grains thrown and pushed through plates.</summary>
    int owedSteps; public int OwedStepsMax, CatchUps;
    /// <summary>The grains step every time the machines do (Unity already limits physics steps per frame with maximumDeltaTime); skipping
    /// grain steps while the steel kept moving made the bucket jump through the dirt. Kept as a setting only as a last-resort guard.</summary>
    /// <summary>(perf2) -gtick 1: sort the grains and search their contacts once per physics step (substep 0) instead of every substep; the later substeps predict, re-seed the warm start, solve and integrate.
    /// The search band is widened by TickV x the step (own speed + TickV) so a contact that forms during the step is still in the list. -gtickv sets TickV (m/s).</summary>
    public static bool TickSort = ArgF("-gtick", 0f) > 0.5f; public static float TickV = ArgF("-gtickv", 0.5f);
    /// <summary>(perf2) Idle step skip: with nothing awake, no machine active, nothing spawned or removed and the ground still, a physics step does only the sleepers' rest count, the settle scan and the readbacks. -pnoidle = always run the solver.</summary>
    public static bool IdleSkip = !GrainArgs.Flag("-pnoidle"); public int IdleSkips; int lastBusyStep = -1, statsStepSeen = -1; bool prevSynced; float curStepDt = 1f / 60f;
    public static int MaxStepsPerFrame = (int)ArgF("-gmaxsteps", 1000f);
    /// <summary>(perf2) -gcatch 1: a frame that Unity gives several physics steps runs the grain solver once; the steps after the first are owed and run with the next frame's step as one longer step with the SAME number of substeps (longer substeps, so a slow frame costs the solver no more than a fast one). -gcatch 0 = every step runs in full, as before.</summary>
    public static bool CatchMerge = ArgF("-gcatch", 0f) > 0.5f;
    /// <summary>One physics step of the grains (normally from FixedUpdate; tests may call it directly with ManualStepping).</summary>
    public void StepOnce(float stepDt) {
      if (inited) GrainPushers.Step(this);   // (FPS-BaseBuilder) the other machines' steel, where it is now
      if (!inited) return;
      if (Time.frameCount != lastFrame) { lastFrame = Time.frameCount; stepsThisFrame = 0; }
      if (!ManualStepping && ++stepsThisFrame > (CatchMerge ? 1 : MaxStepsPerFrame)) { owedSteps = Mathf.Min(owedSteps + 1, 8); OwedStepsMax = Mathf.Max(OwedStepsMax, owedSteps); return; }      // never more than 4 grain steps in one frame (a slow frame must not make the next one slower); the time is caught up below
      curStepDt = stepDt;
      int mult = 1;
      if (owedSteps > 0) { mult = 1 + Mathf.Min(owedSteps, 3); owedSteps = 0; CatchUps++; stepDt *= mult; }   // the tools moved over this much time since the last grain step
      var sw = System.Diagnostics.Stopwatch.StartNew(); long pT = GrainPerf.T(), pS = pT; GrainPerf.PhysSteps++; GrainPerf.StepsTotal++;
      stepNo++; if (graceSteps > 0) graceSteps--;
      foreach (var t in tools) if (t.active && t.hasOwner && t.owner == null) t.active = false;
      StepRestore();
      int S = Mathf.Clamp(CatchMerge ? Substeps : Substeps * mult, 1, MaxSub);   // same substep length, more of them (-gcatch 1: the same number, longer)
      float dt = stepDt / S;
      // ground: re-read a band of rows each step, upload it all
      ghChanges0 = ghChanges;
      if (WindowValid) {
        pT = GrainPerf.T();
        // (Dec 8 2026, "i still drop to 20 fps ... 90 to 100 when driving") with every grain asleep, none coming or going and no steel at
        // work, the slow sweep of the ground under them waits: a change there is still read where it's made (RefreshDirty). Driving away
        // from a dig the sweep read ground the far side of the map, 11.5 ms a frame (35 fps in the pickup)
        bool toolOn = false; foreach (var t in tools) if (t.active) { toolOn = true; break; }
        // (and with you far off: parked machines' steel stays "at work" and a few grains on it never sleep)
        var qc = Mining.TuftRenderer.ActiveCamera(); bool qFar = qc != null && new Vector2(qc.transform.position.x - WindowCenter.x, qc.transform.position.z - WindowCenter.z).sqrMagnitude > QuietFar * QuietFar;
        bool quietRows = QuietRows && (qFar || ((AwakeCount == 0 || AliveCount == 0) && spawnSlots.Count == 0 && killData.Count == 0 && !toolOn));
        if (quietRows) QuietRowSteps++;
        int rows = quietRows ? 0 : BandRows; int r0 = bandRow, r1 = Mathf.Min(GN - 1, bandRow + rows - 1);
        long pR = GrainPerf.T(); if (rows > 0) { RefreshRows(r0, r1); bandRow = r1 + 1 >= GN ? 0 : r1 + 1; } GrainPerf.Add(GrainPerf.RefRows, pR); pR = GrainPerf.T();
        RefreshDirty(); GrainPerf.Add(GrainPerf.RefDirty, pR);
        CheckRebase();
        UploadGround(stepDt);
        GrainPerf.Add(GrainPerf.Ground, pT);
      }
      // idle step (perf2): nothing awake, no machine active, nothing spawned or removed, the ground did not move this step: only the sleepers' rest count advances
      bool idle = false;
      if (IdleSkip && hw > 0 && WindowValid) {
        bool busy = spawnSlots.Count > 0 || killData.Count > 0 || upAct.Count > 0 || dirtyNodes.Count > 0 || ghChanges != ghChanges0 || AwakeCount != 0 && AliveCount > 0 || mult != 1; // (Nov 29 2026: with none left, the last count of awake ones never came down, so it never went idle)
        foreach (var t in tools) if (t.active) { busy = true; break; }
        if (busy) lastBusyStep = stepNo;
        idle = !busy && statsStepSeen > lastBusyStep;      // a step after the last busy one has been read back with nothing awake
      }
      // keep where every grain was before this step, for drawing between the two
      if (hw > 0 && !(idle && prevSynced)) { prevSynced = idle; cs.SetInt("count", hw); cs.SetBuffer(kCopyPrev, "copySrc", bPos[cur]); cs.SetBuffer(kCopyPrev, "copyDst", bPrevPos); cs.Dispatch(kCopyPrev, (hw + 255) / 256, 1, 1); }
      if (idle) {
        IdleSkips++; GrainPerf.IdleSteps++;
        cs.SetInt("count", hw); cs.SetInt("ageSteps", Substeps); cs.Dispatch(kAge, (hw + 255) / 256, 1, 1);
        RequestStats();
        if (SettleEnabled && (GRef || stepNo % 2 == 0) && settleReqPending == 0) RequestSettle(Substeps);
        foreach (var t in tools) { t.posPrev = t.pos; t.rotPrev = t.rot; t.subOk = false; }
        SnapStep();
        GrainPerf.Add(GrainPerf.Readback, pT); GrainPerf.Add(GrainPerf.Step, pS);
        sw.Stop(); StepMs = (float)sw.Elapsed.TotalMilliseconds;
        if (Stepped != null) Stepped(this);
        return;
      }
      pT = GrainPerf.T();
      UploadTools(S);
      SetParams(dt, S);
      GrainPerf.Add(GrainPerf.Tools, pT); pT = GrainPerf.T();
      int nSpawn = Mathf.Min(spawnSlots.Count, 4096), nKill = Mathf.Min(killData.Count, 4096);
      cs.Dispatch(kToolClear, (MaxTools * 32 + 255) / 256, 1, 1);
      if (nSpawn > 0) {
        var sd = Scratch(ref spawnBuf, nSpawn * 2); for (int q = 0; q < nSpawn; q++) { Vector4 a0 = spawnData[q * 2]; sd[q * 2] = new Vector4(a0.x - origin.x, a0.y - origin.y, a0.z - origin.z, a0.w); sd[q * 2 + 1] = spawnData[q * 2 + 1]; }
        bSpawnData.SetData(sd, 0, 0, nSpawn * 2); bSpawnSlot.SetData(spawnSlots, 0, 0, nSpawn);
        cs.SetInt("spawnN", nSpawn);
        cs.SetBuffer(kSpawn, "posOut", bPos[cur]); cs.SetBuffer(kSpawn, "posOut2", bPos[1 - cur]); cs.SetBuffer(kSpawn, "velOut", bVel[cur]); cs.SetBuffer(kSpawn, "velOut2", bVel[1 - cur]);
        cs.Dispatch(kSpawn, (nSpawn + 63) / 64, 1, 1);
        spawnData.RemoveRange(0, nSpawn * 2); spawnSlots.RemoveRange(0, nSpawn);
      }
      if (nKill > 0) {
        var kd = Scratch(ref killBuf, nKill); for (int q = 0; q < nKill; q++) { Vector4 k0 = killData[q]; kd[q] = new Vector4(k0.x - origin.x, k0.y - origin.y, k0.z - origin.z, k0.w); }
        bKillData.SetData(kd, 0, 0, nKill);
        cs.SetInt("killN", nKill);
        cs.Dispatch(kKill, (nKill + 63) / 64, 1, 1);
      } else cs.SetInt("killN", 0);
      GrainPerf.Add(GrainPerf.Spawn, pT); pT = GrainPerf.T();
      if (hw > 0 && !GrainPerf.SkipSolve) for (int s = 0; s < S; s++) Substep(s, s == S - 1, nKill);
      if (nKill > 0) {
        // (FPS-BaseBuilder) the slots are free only now the kill has gone to the GPU: a slot freed and spawned into in the same step was spawned, then killed by the
        // kill dispatch that follows the spawn one (the new grain gone on the GPU, alive here for ever: the ledger's missing grains)
        for (int q = 0; q < nKill; q++) free.Push(BitConverter.SingleToInt32Bits(killData[q].w));
        killData.RemoveRange(0, nKill);
      }
      GrainPerf.Add(GrainPerf.Subs, pT); pT = GrainPerf.T();
      // read back what the tools felt
      var accDt = stepDt;
      AsyncGPUReadback.Request(bToolAcc, (req) => OnToolAcc(req, accDt));
      RequestStats();
      if (SettleEnabled && (GRef || stepNo % 2 == 0) && hw > 0 && settleReqPending == 0) RequestSettle(S);
      foreach (var t in tools) { t.stepFromPos = t.posPrev; t.stepFromRot = t.rotPrev; t.posPrev = t.pos; t.rotPrev = t.rot; }
      lastStepDt = stepDt;
      SnapStep(); RequestDraw();
      GrainPerf.Add(GrainPerf.Readback, pT); GrainPerf.Add(GrainPerf.Step, pS);
      sw.Stop(); StepMs = (float)sw.Elapsed.TotalMilliseconds;
      if (Stepped != null) Stepped(this);
    }

    void RequestStats() {
      if (!(stepNo % 8 == 0 || IdleSkip)) return;
      int rs = stepNo;
      AsyncGPUReadback.Request(bStats, (r) => { OnStats(r); if (!r.hasError) statsStepSeen = Mathf.Max(statsStepSeen, rs); });
    }
    void RequestSettle(int S) {
      if (hw <= 0) return;
      bSettleCnt.SetData(zero1);
      cs.SetBuffer(kSettle, "posInR", bPos[cur]);
      cs.SetInt("settleCap", 2048); cs.SetInt("settleSteps", Mathf.RoundToInt(SettleSecs * 60f * S));
      cs.Dispatch(kSettle, (hw + 255) / 256, 1, 1);
      settleReqPending = 1; settleOrigin = origin; int reqStep = stepNo;
      AsyncGPUReadback.Request(bSettleCnt, (rc) => OnSettleCount(rc, reqStep));
    }

    // (perf4) the three upload arrays were new every physics step (about 25 KB of garbage a step, 90 % of what the game allocated per frame); now kept and cleared (SetData copies at once). `-pnoupreuse` = new arrays as before
    static readonly bool ReuseUp = !GrainArgs.Flag("-pnoupreuse"); TI[] upTi; BL[] upBl; TP[] upTp; readonly Vector4[] upLid = new Vector4[MaxTools * 6];
    void UploadTools(int S) {
      TI[] ti; BL[] bl; TP[] tp;
      if (ReuseUp) { if (upTi == null) { upTi = new TI[MaxTools]; upBl = new BL[MaxBoxes]; upTp = new TP[MaxSub * MaxTools]; } ti = upTi; bl = upBl; tp = upTp; System.Array.Clear(ti, 0, ti.Length); System.Array.Clear(bl, 0, bl.Length); System.Array.Clear(tp, 0, tp.Length); }
      else { ti = new TI[MaxTools]; bl = new BL[MaxBoxes]; tp = new TP[MaxSub * MaxTools]; }
      int nb = 0;
      for (int t = 0; t < tools.Count; t++) {
        var tool = tools[t];
        bool on = tool.active && tool.boxes.Count > 0 && nb + tool.boxes.Count <= MaxBoxes;
        int start = nb;
        float reach = 0f;
        if (on) {
          foreach (var b in tool.boxes) {
            bl[nb++] = new BL { c = b.c, h = b.h, q = new Vector4(b.q.x, b.q.y, b.q.z, b.q.w) };
            reach = Mathf.Max(reach, b.c.magnitude + b.h.magnitude);
          }
          reach = Mathf.Max(reach, Mathf.Max(tool.capMin.magnitude, tool.capMax.magnitude) + tool.heapAbove);
        }
        tool.reach = reach;
        bool stir = false;
        if (on && FrameSleep > 0f) { Vector3 gl = Quaternion.Inverse(tool.rot) * Vector3.down; if (Vector3.Angle(gl, tool.tiltRef) > FrameTiltWake) { tool.tiltRef = gl; stir = true; } }
        ti[t] = new TI {
          capMin = new Vector4(tool.capMin.x, tool.capMin.y, tool.capMin.z, tool.friction),
          capMax = new Vector4(tool.capMax.x, tool.capMax.y, tool.capMax.z, tool.heapAbove),
          misc = new Vector4(start, on ? tool.boxes.Count : 0, reach, ((on && tool.carry) ? 1f : 0f) + (on && tool.hold ? 4f : 0f) + (on && tool.shed ? 8f : 0f) + (on && tool.hasLid ? 16f : 0f) + (on && tool.hasLid && tool.lidTab != null && tool.lidTab.Length >= GrainTool.LidN ? 1024f : 0f) + (stir ? 2048f : 0f) + (on && tool.noSupport ? 32f : 0f) + (on && tool.letGo ? 64f : 0f) + (on && tool.packed ? 128f : 0f) + (on && tool.mound ? 256f : 0f) + (on && tool.resist ? 512f : 0f) + (on && tool.settle && SettleBeds ? 4096f : 0f)),
          lid = new Vector4(tool.lid.x, tool.lid.y, tool.lid.z, tool.mound ? tool.rimY : tool.lid.w),
          soft = new Vector4(on && tool.resist ? Mathf.Max(0f, tool.resistAcc) : 0f, t, 0f, 0f)
        };
        Vector3 pp = tool.posPrev - origin, pc = tool.pos - origin; Quaternion qp = tool.rotPrev, qc = tool.rot;
        if ((pc - pp).sqrMagnitude > 0.36f || Quaternion.Angle(qp, qc) > 40f) { pp = pc; qp = qc; if (tool.active && !tool.first) TeleportsSeen++; }       // a jump (the arm placed by a test or a teleport; 0.6 m in one tick is 36 m/s, no real arm does that): not motion
        Vector3 last = pp; Quaternion lastQ = qp;
        // (the start of the step before's last substep; none known, or the tool jumped: it stood where this step starts)
        { Vector3 sp = tool.subOk ? tool.subPos - origin : pp; Quaternion sq = tool.subOk ? tool.subRot : qp;
          if ((sp - pp).sqrMagnitude > 0.36f) { sp = pp; sq = qp; }
          ti[t].pp = sp; ti[t].pq = new Vector4(sq.x, sq.y, sq.z, sq.w); }
        for (int s = 0; s < S; s++) {
          float f = (s + 1f) / S;
          Vector3 pos = Vector3.Lerp(pp, pc, f); Quaternion q = Quaternion.Slerp(qp, qc, f);
          tp[s * MaxTools + t] = new TP { p0 = last, p1 = pos, q0 = new Vector4(lastQ.x, lastQ.y, lastQ.z, lastQ.w), q1 = new Vector4(q.x, q.y, q.z, q.w) };
          if (s == S - 1) { tool.subPos = last + origin; tool.subRot = lastQ; tool.subOk = true; }
          last = pos; lastQ = q;
        }
      }
      // (a drawn bucket's floor: its table of depths, at its tool's number)
      for (int t = 0; t < tools.Count && t < MaxTools; t++) {
        var lt = tools[t].lidTab; if (lt == null || lt.Length < GrainTool.LidN) continue;
        for (int k = 0; k < 6; k++) upLid[t * 6 + k] = new Vector4(lt[k * 4], lt[k * 4 + 1], lt[k * 4 + 2], lt[k * 4 + 3]);
      }
      cs.SetVectorArray("lidTab", upLid);
      bTools.SetData(ti); bBoxes.SetData(bl); bPoses.SetData(tp);
    }

    void SetParams(float dt, int S) {
      cs.SetInt("count", hw); cs.SetInt("toolCount", tools.Count); cs.SetInt("gridN", GN);
      cs.SetFloat("dt", dt); cs.SetFloat("invDt", 1f / dt); cs.SetFloat("rad", GrainR); cs.SetFloat("grav", 9.81f);
      cs.SetFloat("relaxK", Relax); cs.SetFloat("compliance", Compliance); cs.SetFloat("warm", Warm); cs.SetFloat("margin", Margin);
      cs.SetFloat("maxCorr", MaxCorr); cs.SetFloat("wallCorr", WallCorr); cs.SetFloat("maxSpeed", MaxSpeed);
      cs.SetFloat("sleepMove", SleepMove); cs.SetFloat("sleepWake", SleepWake); cs.SetFloat("holdSleepV", HoldSleepV); cs.SetFloat("frameDamp", FrameDamp); cs.SetFloat("frameCarry", FrameCarry); cs.SetFloat("frameSleep", FrameSleep); cs.SetFloat("frameStop", FrameStop); cs.SetVector("cohWet", CohWet);
      cs.SetInt("sleepSteps", Mathf.Max(2, Mathf.RoundToInt(SleepSecs / dt))); cs.SetInt("sleepContacts", SleepContacts);
      cs.SetFloat("capCum", CapCum); cs.SetFloat("steelKeep", SteelKeep); cs.SetFloat("toolRelMax", ToolRelMax); cs.SetFloat("plateRule", PlateRule); cs.SetFloat("steelWins", SteelWins); cs.SetFloat("deepExit", DeepExit); cs.SetFloat("groundWins", GroundWins); cs.SetFloat("restStop", RestStop); cs.SetFloat("restDamp", RestDamp); cs.SetFloat("corrMaxSpeed", CorrMaxSpeed); cs.SetFloat("speedGain", SpeedGain); cs.SetFloat("contactDamp", ContactDamp); cs.SetFloat("carryShare", CarryShare); cs.SetFloat("carrySpeed", CarrySpeed); cs.SetInt("SupGate", SupportGate ? 1 : 0); cs.SetInt("OverflowNear", OverflowNear ? 1 : 0);
      cs.SetFloat("anchorMax", AnchorMax); cs.SetFloat("grainMass", GrainMass); cs.SetFloat("restThresh", RestThresh); cs.SetFloat("rollV", RollV); cs.SetFloat("sleepW", SleepW);
      cs.SetFloat("gridX0", gx0 - origin.x); cs.SetFloat("gridZ0", gz0 - origin.z); cs.SetFloat("gridCell", GrainGround.FC);
      cs.SetInt("gref", GRef ? 1 : 0); cs.SetFloat("slipDiv", 1f + SlipK); cs.SetFloat("rollK", RollK); cs.SetFloat("settleReach", SettleReach);
      cs.SetInt("tickMode", TickSort ? 1 : 0); cs.SetFloat("tickDt", curStepDt); cs.SetFloat("tickV", TickV);
      cs.SetVectorArray("mat0", Mat0); cs.SetVectorArray("mat1", Mat1);
    }

    void Substep(int s, bool last, int nKill) {
      cs.SetInt("subIdx", s); cs.SetInt("lastSub", last ? 1 : 0);
      int g = (hw + 255) / 256;
      int a = cur, b = 1 - cur;
      int m = GrainPerf.SkipMask;      // (perf test) kernels left out to time them: 1 clear, 2 predict, 4 scan, 8 scatter, 16 build, 32 solve, 64 velocity; 0 = everything (always, outside the benchmark)
      bool sortNow = !TickSort || s == 0;      // tick mode: the sort and the contact search happen at substep 0 only
      if (sortNow && (m & 1) == 0) cs.Dispatch(kClear, KEYS / 256, 1, 1);
      cs.SetBuffer(kPredict, "posInR", bPos[a]); cs.SetBuffer(kPredict, "velInR", bVel[a]); cs.SetBuffer(kPredict, "posOut", bPos[b]); cs.SetBuffer(kPredict, "velOut", bVel[b]);
      if ((m & 2) == 0) cs.Dispatch(kPredict, g, 1, 1);
      if (sortNow) {
        if ((m & 4) == 0) { cs.Dispatch(kScanBlocks, KEYS / 1024, 1, 1); cs.Dispatch(kScanSums, 1, 1, 1); }
        if ((m & 8) == 0) cs.Dispatch(kScatter, g, 1, 1);
        if (s == 0 && nKill > 0 && !NoWakeSettle) cs.Dispatch(kWakeNear, (nKill + 63) / 64, 1, 1);
        if (GrainPerf.RepeatUnit >= 1 && GrainPerf.RepeatUnit <= 4) for (int rp = 0; rp < GrainPerf.RepeatN; rp++) {
          int ru = GrainPerf.RepeatUnit;
          cs.Dispatch(kClear, KEYS / 256, 1, 1);
          if (ru >= 2) cs.Dispatch(kPredict, g, 1, 1);
          if (ru >= 3) { cs.Dispatch(kScanBlocks, KEYS / 1024, 1, 1); cs.Dispatch(kScanSums, 1, 1, 1); }
          if (ru >= 4) cs.Dispatch(kScatter, g, 1, 1);
        }
        cs.SetBuffer(kBuild, "velInR", bVel[b]);
        if ((m & 16) == 0) cs.DispatchIndirect(kBuild, bArgs, 0);
        if (GrainPerf.RepeatUnit == 5) for (int rp = 0; rp < GrainPerf.RepeatN; rp++) cs.DispatchIndirect(kBuild, bArgs, 0);
      } else if ((m & 16) == 0) cs.DispatchIndirect(kReseed, bArgs, 0);
      int src = 0;
      for (int it = 0; it < Iters; it++) {
        cs.SetBuffer(kSolve, "iterSrc", bIter[src]); cs.SetBuffer(kSolve, "iterDst", bIter[1 - src]); cs.SetBuffer(kSolve, "posInR", bPos[a]);
        if ((m & 32) == 0) cs.DispatchIndirect(kSolve, bArgs, 0);
        src = 1 - src;
      }
      if (GrainPerf.RepeatUnit == 6) for (int rp = 0; rp < GrainPerf.RepeatN; rp++) for (int it = 0; it < Iters; it++) {
        cs.SetBuffer(kSolve, "iterSrc", bIter[it & 1]); cs.SetBuffer(kSolve, "iterDst", bIter[1 - (it & 1)]); cs.SetBuffer(kSolve, "posInR", bPos[a]); cs.DispatchIndirect(kSolve, bArgs, 0);
      }
      cs.SetBuffer(kVelocity, "iterFin", bIter[src]); cs.SetBuffer(kVelocity, "posInR", bPos[a]); cs.SetBuffer(kVelocity, "velInR", bVel[a]);
      cs.SetBuffer(kVelocity, "posOut", bPos[b]); cs.SetBuffer(kVelocity, "velOut", bVel[b]);
      if ((m & 64) == 0) cs.DispatchIndirect(kVelocity, bArgs, 0);
      if (GrainPerf.RepeatUnit == 7) for (int rp = 0; rp < GrainPerf.RepeatN; rp++) cs.DispatchIndirect(kVelocity, bArgs, 0);
      cur = b;
    }

    // ------------------------------------------------------------ readbacks
    const float AccScale = 4096f;
    void OnToolAcc(AsyncGPUReadbackRequest req, float stepDt) {
      if (req.hasError || !inited) return;
      long pT = GrainPerf.T();
      var d = req.GetData<int>();
      for (int t = 0; t < tools.Count && t < MaxTools; t++) {
        var tool = tools[t]; int o = t * 32;
        // what the grains did to the tool this step: the carry-assist impulses (offset 0) plus the contact impulses on its boxes (offset 8), no smoothing
        var F = new Vector3(d[o] + d[o + 8], d[o + 1] + d[o + 9], d[o + 2] + d[o + 10]) / (AccScale * stepDt);
        var T = new Vector3(d[o + 3] + d[o + 11], d[o + 4] + d[o + 12], d[o + 5] + d[o + 13]) / (AccScale * stepDt);
        if (d[o + 7] > tool.Inside + 2 && tool.owner is Mining.IGrainCatch) FPSBase.World.DigDust.Caught(tool, d[o + 7] - tool.Inside); // (dirt landing in a truck's box: a puff)
        tool.Force = F; tool.Torque = T; tool.Inside = d[o + 7]; tool.Updates++;
      }
      GrainPerf.Add(GrainPerf.ToolAcc, pT);
    }
    public int LaunchesLogged;
    void OnStats(AsyncGPUReadbackRequest req) {
      if (req.hasError || !inited) return;
      var d = req.GetData<uint>();
      if (d.Length > 43 && d[23] != 0u && LaunchesLogged < 12) {
        float F(int k) { return BitConverter.Int32BitsToSingle((int)d[k]); }
        Vector3 x = new Vector3(F(24), F(25), F(26)), p0 = new Vector3(F(27), F(28), F(29)), pc = new Vector3(F(30), F(31), F(32)), v = new Vector3(F(33), F(34), F(35));
        float ground = F(40);
        string near = "";
        foreach (var t in tools) if (t.active) { Vector3 w = x + origin; near += " tool " + (w - t.pos).magnitude.ToString("0.00") + " m away"; }
        Debug.Log("[GRAIN] LAUNCH " + (++LaunchesLogged) + ": speed " + F(36).ToString("0.00") + " -> " + v.magnitude.ToString("0.00") + " m/s, v " + v.ToString("0.00")
          + " | moved by prediction " + (pc - p0).magnitude.ToString("0.0000") + " m, by corrections " + (x - pc).magnitude.ToString("0.0000") + " m (dir " + (x - pc).normalized.ToString("0.00") + ")"
          + " | contacts " + F(37).ToString("0") + ", tool push sum " + F(38).ToString("0.0000") + ", ground push " + F(39).ToString("0.0000") + ", height above ground " + (x.y - ground).ToString("0.000")
          + " | state " + d[41].ToString("x") + ", substep " + d[42] + ", lift " + F(43).ToString("0.000") + near);
        bStats.SetData(new uint[] { 0u }, 0, 23, 1);
      }
      LastRescue = new Vector4(BitConverter.Int32BitsToSingle((int)d[10]) + origin.x, BitConverter.Int32BitsToSingle((int)d[8]) + origin.y, BitConverter.Int32BitsToSingle((int)d[11]) + origin.z, BitConverter.Int32BitsToSingle((int)d[9]) + origin.y); LastRescuePrevY = BitConverter.Int32BitsToSingle((int)d[12]) + origin.y; LastRescueState = d[13]; LastRescueSpeed = BitConverter.Int32BitsToSingle((int)d[14]); LastRescueContacts = BitConverter.Int32BitsToSingle((int)d[15]); Rescued = (int)d[0]; ToolDeep = (int)d[1]; AwakeCount = (int)d[3]; AliveGpu = (int)d[4]; NotStillSpeed = (int)d[5]; NotStillContacts = (int)d[6]; Wakes = (int)d[7]; PlateFixes = (int)d[18]; ContactOverflow = (int)d[16]; ContactTotal = (int)d[17];
    }

    /// <summary>Test: grains whose centre is below the interpolated surface at their own x/z (count) and the deepest one (m below the surface).</summary>
    public void BelowGround(out int count, out float worstDepth) {
      Snapshot(out var pos, out var st); count = 0; worstDepth = 0f;
      for (int i = 0; i < hw; i++) { if ((st[i] & 1u) == 0u || !Covers(pos[i], 0f)) continue; float dpt = WinH(pos[i].x, pos[i].z) - pos[i].y; if (dpt > 0f) { count++; if (dpt > worstDepth) worstDepth = dpt; } }
    }
    int settleReqPending; Vector3 settleOrigin;
    // (Nov 28 2026) kept from step to step: new arrays every grain step (50 a second) had the memory cleaned up about once a second
    static readonly uint[] zero1 = new uint[1]; int[] ordBuf = new int[0]; Vector4[] spawnBuf = new Vector4[0], killBuf = new Vector4[0];
    static Vector4[] Scratch(ref Vector4[] b, int n) { if (b.Length < n) b = new Vector4[Mathf.Max(n, 256, b.Length * 2)]; return b; }
    void OnSettleCount(AsyncGPUReadbackRequest req, int reqStep) {
      if (req.hasError || !inited) { settleReqPending = 0; return; }
      int n = (int)req.GetData<uint>()[0];
      n = Mathf.Min(n, 2048);
      if (n == 0) { settleReqPending = 0; return; }
      AsyncGPUReadback.Request(bSettleList, n * 16, 0, (rl) => OnSettleList(rl, n, reqStep));
    }
    readonly Dictionary<long, int> perCell = new Dictionary<long, int>();
    void OnSettleList(AsyncGPUReadbackRequest req, int n, int reqStep) {
      settleReqPending = 0;
      if (req.hasError || !inited) return;
      long pT = GrainPerf.T();
      var d = req.GetData<Vector4>();
      int done = 0; perCell.Clear();
      // GREF: lowest grains first (as the reference hands them over), and more per scan
      if (ordBuf.Length < n) ordBuf = new int[Mathf.Max(n, 2048)]; int[] ord = ordBuf; for (int i = 0; i < n; i++) ord[i] = i;
      if (GRef) { var ys = new float[n]; for (int i = 0; i < n; i++) ys[i] = d[i].y; Array.Sort(ys, ord, 0, n); }
      int maxDone = GRef ? 1000 : 300;
      for (int oi = 0; oi < n && done < maxDone; oi++) {
        int i = ord[oi];
        Vector4 e = d[i]; e.x += settleOrigin.x; e.y += settleOrigin.y; e.z += settleOrigin.z; int slot = (int)BitConverter.SingleToInt32Bits(e.w);
        bool wasBuried = (slot & (1 << 30)) != 0; slot &= ~(1 << 30);
        if (slot < 0 || slot >= Capacity || !alive[slot] || slotStep[slot] > reqStep) continue;
        long ck = ((long)Mathf.FloorToInt((e.x - GrainGround.MinX) / GrainGround.FC) << 32) ^ (uint)Mathf.FloorToInt((e.z - GrainGround.MinZ) / GrainGround.FC);
        perCell.TryGetValue(ck, out int pc); if (pc >= 4) continue;      // at most three grains into one ground cell at a time (a cell must not jump up under the grains above)
        perCell[ck] = pc + 1;
        if (!wasBuried) FPSBase.World.DigDust.Settled(new Vector3(e.x, e.y, e.z), slotSoil[slot]); // (many at once in one place: a dump landing, a puff)
        Settle(slot, new Vector3(e.x, e.y, e.z)); done++; if (wasBuried) SettledBuried++; else SettledRest++;
      }
      GrainPerf.Add(GrainPerf.SettleRb, pT);
    }
    /// <summary>A grain at rest on the ground becomes loose dirt in the grid (through GrainGround.DropLoose, so co-op replays it) and its slot is freed.</summary>
    void Settle(int slot, Vector3 p) {
      Kill(slot, p);
      // the dirt keeps its own soil when it turns back into ground (it took the soil of whatever was cut last, or of the ground under it: settled sand went red on clay)
      long pT = GrainPerf.T();
      GrainGround.Land(new Vector3(p.x, p.y - GrainR, p.z), Vg, slotSoil[slot], slotGold[slot]);      // (FPS-BaseBuilder: with the gold it carries)
      GrainPerf.Add(GrainPerf.DropLoose, pT);
      SettledGrains++; settledV += Vg;
    }
    void Kill(int slot, Vector3 p) {
      alive[slot] = false; AliveCount--;   // (the slot goes back on the free list once the kill is dispatched: StepOnce)
      killData.Add(new Vector4(p.x, p.y, p.z, BitConverter.Int32BitsToSingle(slot)));
    }

    // ------------------------------------------------------------ whole-pool operations (tests, switching off, moving the window)
    public void SnapshotVel(out Vector4[] vel) { vel = new Vector4[Capacity]; bVel[cur].GetData(vel); }
    public void Snapshot(out Vector4[] pos, out uint[] state) {
      pos = new Vector4[Capacity]; state = new uint[Capacity];
      bPos[cur].GetData(pos); bState.GetData(state);
      for (int i = 0; i < hw; i++) { pos[i].x += origin.x; pos[i].y += origin.y; pos[i].z += origin.z; }
    }
    /// <summary>Forget every grain without putting its dirt anywhere (tests).</summary>
    public void ClearAll() {
      bState.SetData(new uint[Capacity]);
      Array.Clear(alive, 0, alive.Length); free.Clear(); hw = 0; AliveCount = 0;
      spawnData.Clear(); spawnSlots.Clear(); killData.Clear(); Array.Clear(remainder, 0, 4);
    }
    // ------------------------------------------------------------ banked loads (worker bank, Nov 25 2026)
    // One rule for every container (buckets, truck boxes): when the window leaves a machine, the grains inside the container's cavity are counted per soil into GrainTool.Banked and removed from the
    // sim (FlushWhere, below); the machine keeps the count (its own number, so its weight still acts). When the window covers it again the machine hands the count to QueueRestore: the grains are
    // re-emitted inside the cavity, packed from the floor up on a lattice just wider than a grain, at rest with the steel, a few hundred per step (SpawnRaw takes at most 4096 a step).
    sealed class RestoreJob { public GrainTool tool; public int[] left = new int[4]; public Vector3[] pts; public int next, nIn, total; public float gold; }
    readonly List<RestoreJob> restoreJobs = new List<RestoreJob>();
    public static int RestorePerStep = 1500;
    /// <summary>Re-emit `counts` grains (per soil) into the tool's container. The tool's pose must be set. The counts array is emptied.</summary>
    public void QueueRestore(GrainTool t, int[] counts) {
      int total = 0; for (int k = 0; k < 4; k++) total += counts[k];
      if (t == null || total <= 0) return;
      RestoreJob job = null; foreach (var j in restoreJobs) if (j.tool == t) job = j;
      if (job == null) { job = new RestoreJob { tool = t }; restoreJobs.Add(job); }
      for (int k = 0; k < 4; k++) { job.left[k] += counts[k]; counts[k] = 0; }
      job.gold += t.BankedGold; t.BankedGold = 0f; job.total += total;
      int need = 0; for (int k = 0; k < 4; k++) need += job.left[k];
      job.pts = BankLattice(t, need, out job.nIn); job.next = 0; t.RestoreLeft = need;
      Debug.Log("[GRAIN] restore queued: " + need + " grains, lattice " + job.pts.Length + " points, cavity " + t.capMin.ToString("0.00") + ".." + t.capMax.ToString("0.00") + " heapAbove " + t.heapAbove.ToString("0.00") + ", tool +y world " + (t.rot * Vector3.up).ToString("0.00"));
    }
    /// <summary>The tool goes (or the job is dropped): what was not yet re-emitted goes back into the tool's Banked count for its machine to keep.</summary>
    void CancelRestore(GrainTool t) {
      for (int i = restoreJobs.Count - 1; i >= 0; i--) if (restoreJobs[i].tool == t) { var jb = restoreJobs[i]; int lf = 0; for (int k = 0; k < 4; k++) { t.Banked[k] += jb.left[k]; lf += jb.left[k]; } t.BankedGold += jb.gold * lf / Mathf.Max(1, jb.total); restoreJobs.RemoveAt(i); }
      t.RestoreLeft = 0;
    }
    /// <summary>(bank2) Lattice points (tool frame) of the region the solver carries: the cavity box, under the lid of a curved container, a grain radius clear of the steel. Filled from the deepest
    /// point (world height) upward in the tool's current pose, the top layer as one mound; the first nIn points are in that region (born asleep, held, supported), the rest (only if the region is
    /// too small for the load) are a heap standing on the mouth side of the box.</summary>
    Vector3[] BankLattice(GrainTool t, int need, out int nIn) {
      float r = GrainR, d = 2f * r;
      Quaternion q = t.rot, inv = Quaternion.Inverse(q); Vector3 up = inv * Vector3.up; bool yUp = up.y >= 0f;
      float sp = 1.005f * d, dy = 0.816f * sp, rowSp = 0.866f * sp;
      var inReg = new List<Vector3>(need + 64); var over = new List<Vector3>();
      Vector3 mn0 = t.capMin + new Vector3(r, r, r), mx0 = t.capMax - new Vector3(r, r, r);
      float cx = 0.5f * (mn0.x + mx0.x), cz = 0.5f * (mn0.z + mx0.z);
      for (int attempt = 0; attempt < 6; attempt++) {
        Vector3 mn = mn0, mx = mx0;
        if (yUp) mx.y += attempt * 0.8f; else mn.y -= attempt * 0.8f;
        var pts = new List<Vector3>(need + 64); var inside = new List<bool>(need + 64);
        for (int layer = 0; layer < 600; layer++) {
          float yl = mn.y + 0.5f * r + layer * dy; if (yl > mx.y) break;
          float offX = (layer & 1) == 1 ? 0.5f * sp : 0f, offZ = (layer & 1) == 1 ? rowSp / 3f : 0f; int row = 0;
          for (float z = mn.z + offZ; z <= mx.z; z += rowSp, row++) for (float x = mn.x + offX + ((row & 1) == 1 ? 0.5f * sp : 0f); x <= mx.x; x += sp) {
            Vector3 l = new Vector3(x, yl, z);
            if (t.hasLid && l.y > t.LidY(l.z) - r) continue;       // under the lid, a radius clear of it
            if (t.Near(t.pos + q * l, 1.0f * r)) continue;                                        // a radius clear of the steel
            pts.Add(l); inside.Add(l.y <= t.capMax.y && l.y >= t.capMin.y);
          }
        }
        // order: world height (bands of half a layer), then nearest the centre of the cavity (the top band is one mound)
        // (Dec 8 2026, "whenever yuou buy a material it falls into the truck and then teleports to the left front corner and could cause it to
        // spill out") a box parked a little nose down and leaning filled from its lowest corner up: the whole load stood in that corner. Nearly
        // level, it fills in layers along its own floor
        Vector3 ax = up; if (LayersAlongFloor && Mathf.Abs(up.y) > 0.94f) ax = new Vector3(0f, Mathf.Sign(up.y), 0f);
        float wmin = float.MaxValue; foreach (var l in pts) wmin = Mathf.Min(wmin, Vector3.Dot(l, ax));
        var order = new List<int>(pts.Count); for (int i = 0; i < pts.Count; i++) order.Add(i);
        var key = new float[pts.Count]; var band = new int[pts.Count];
        for (int i = 0; i < pts.Count; i++) { band[i] = Mathf.FloorToInt((Vector3.Dot(pts[i], ax) - wmin) / (0.5f * dy)); key[i] = (pts[i].x - cx) * (pts[i].x - cx) + (pts[i].z - cz) * (pts[i].z - cz); }
        order.Sort((a1, b1) => band[a1] != band[b1] ? band[a1].CompareTo(band[b1]) : key[a1].CompareTo(key[b1]));
        inReg.Clear(); over.Clear();
        foreach (int i in order) { if (inReg.Count + over.Count >= need) break; (inside[i] ? inReg : over).Add(pts[i]); }
        if (inReg.Count + over.Count >= need) break;
      }
      nIn = inReg.Count; var res = new List<Vector3>(inReg); res.AddRange(over);
      return res.ToArray();
    }
    /// <summary>(tests) false: a container's load is put back filling from its lowest point in the world (the way before).</summary>
    public static bool LayersAlongFloor = System.Environment.GetEnvironmentVariable("OLD_BANK_LAYERS") != "1";
    void StepRestore() {
      foreach (var tt in tools) if (tt != null) { tt.rs2 = tt.rs1; tt.rs1 = tt.rs0; tt.rs0 = 0; }   // (bank2) the in-flight window must run down also when no job is left: it stayed at the last steps' counts for ever and was added to the load number (the 2.0x)
      for (int ji = restoreJobs.Count - 1; ji >= 0; ji--) {
        var job = restoreJobs[ji]; var t = job.tool;
        if (!t.active) { CancelRestore(t); continue; }
        int budget = RestorePerStep, soil = 0;
        while (budget > 0 && FreeSlots > 0) {
          while (soil < 4 && job.left[soil] <= 0) soil++;
          if (soil >= 4) break;
          Vector3 l;
          if (job.next < job.pts.Length) l = job.pts[job.next++];
          else l = job.pts.Length > 0 ? job.pts[(job.next++) % job.pts.Length] + Quaternion.Inverse(t.rot) * new Vector3(0f, 0.12f * (job.next / Mathf.Max(1, job.pts.Length)), 0f) : Vector3.zero;   // out of room (not expected): stack the rest over the top, in world up
          Vector3 w = t.pos + t.rot * l; w += new Vector3((UnityEngine.Random.value - 0.5f) * 0.1f * GrainR, 0f, (UnityEngine.Random.value - 0.5f) * 0.1f * GrainR);
          bool held = job.next <= job.nIn && t.hold && t.carry;   // (bank2) inside the carried region: born asleep, held and supported, so nothing moves in the first steps
          float gEach = job.gold / Mathf.Max(1, job.total); if (SpawnRaw(w, t.first ? Vector3.zero : t.PointVel(w, 1f / 60f), soil, held, gEach) < 0) { job.next--; break; }
          job.left[soil]--; t.rs0++; budget--;
        }
        int left = 0; for (int k = 0; k < 4; k++) left += job.left[k];
        t.RestoreLeft = left; if (left == 0) restoreJobs.RemoveAt(ji);
      }
    }

    /// <summary>(Dec 8 2026, "after driving like a couple meters i lost like 90% of my load of gravel") every grain in the box or over it, `pad` m past
    /// its sides and up to 1.5 m over its heap, leaves with it, settled or not: only those resting in the carried region did, and driving, the top of
    /// the load bounces about in it, so a good part of a load was left behind on the road as the truck drove out of the window.</summary>
    public void BankToolAll(GrainTool t, float pad) {
      if (t == null || !inited || AliveCount == 0) return;
      Snapshot(out var pos, out var st);
      Quaternion inv = Quaternion.Inverse(t.rot);
      for (int i = 0; i < hw; i++) {
        if (!alive[i] || (st[i] & 1u) == 0u) continue;
        Vector3 p = pos[i], l = inv * (p - t.pos);
        if (l.x < t.capMin.x - pad || l.x > t.capMax.x + pad || l.z < t.capMin.z - pad || l.z > t.capMax.z + pad || l.y < t.capMin.y - t.heapAbove - 1.5f || l.y > t.capMax.y + 0.1f) continue;
        int soil = (int)((st[i] >> 3) & 3u);
        if (t.KeepBankedPts) t.BankedPts.Add((p, (byte)soil, i));
        t.Banked[soil]++; t.BankedGold += slotGold[i]; Kill(i, p); BankedGrains++;
      }
    }
    /// <summary>(FPS-BaseBuilder) The grains in this container leave the sim with it: counted per soil into its Banked (a dump box driven out of the window).</summary>
    public void BankTool(GrainTool t) { if (t != null && inited) FlushWhere(p => HeldBy(p) == t); }
    /// <summary>(FPS-BaseBuilder) Grains of each soil in this container (and their gold) in the latest read-back copy. Never stalls.</summary>
    public int CountHeld(GrainTool t, int[] soils, out float gold) {
      System.Array.Clear(soils, 0, 4); gold = 0f; int n = 0;
      if (t == null || !t.active) return 0;
      Quaternion inv = Quaternion.Inverse(t.rot);
      for (int i = 0; i < drawN; i++) {
        if ((drawState[i] & 1u) == 0u || !alive[i] || slotStep[i] > drawStep) continue;
        Vector3 l = inv * ((Vector3)drawPos[i] - t.pos);
        if (l.x < t.capMin.x || l.x > t.capMax.x || l.z < t.capMin.z || l.z > t.capMax.z || l.y < t.capMin.y - t.heapAbove || l.y > t.capMax.y || !t.UnderMound(l)) continue;
        soils[slotSoil[i]]++; gold += slotGold[i]; n++;
      }
      return n;
    }
    /// <summary>Every grain turns back into ground where it lies (the option was switched off).</summary>
    public void FlushAll() { FlushWhere(null); }
    /// <summary>(FPS-BaseBuilder: saving) Every grain not riding in a bucket or a truck box turns back into ground now, so the ground the save writes has it. The containers keep theirs (their load number is what's saved).</summary>
    /// <summary>(Dec 2026, "during auto save buckets get emptied") A save used to leave a bucket's load alone only where the bucket was carrying it at
    /// that moment: upright, and the load where the bucket was a frame or two before (the grains' places are read back late). Swinging, curling
    /// out of the cut or starting to tip, the autosave turned the load into ground under the bucket. Now anything in or just round a container's
    /// box, and the heap over its mouth, is left as it is, whichever way the container is turned.</summary>
    public static float SaveKeepMargin = 0.35f;
    bool InToolBox(Vector3 p, float m) {
      if (m < 0f) return false;
      foreach (var t in tools) {
        if (t == null || !t.active || t.first || t.capMax.x <= t.capMin.x) continue;
        Vector3 l = Quaternion.Inverse(t.rot) * (p - t.pos);
        if (l.x >= t.capMin.x - m && l.x <= t.capMax.x + m && l.z >= t.capMin.z - m && l.z <= t.capMax.z + m && l.y >= t.capMin.y - t.heapAbove - m && l.y <= t.capMax.y + m) return true;
      }
      return false;
    }
    public void SettleLoose() {
      if (!inited || AliveCount == 0) return;
      Snapshot(out var pos, out var st);
      for (int i = 0; i < hw; i++) {
        if (!alive[i] || (st[i] & 1u) == 0u) continue;
        Vector3 p = pos[i];
        if (HeldBy(p) != null || InToolBox(p, SaveKeepMargin)) continue;
        Settle(i, p); FlushedGrains++;
      }
    }
    public int FlushedGrains, SettledBuried, SettledRest, Recentres;
    public int BankedGrains;
    /// <summary>The carrying container (if any) whose cavity, grown by its heap, holds this world point, from the tool's last pose.</summary>
    GrainTool HeldBy(Vector3 p) {
      foreach (var t in tools) {
        if (t == null || !t.active || !t.carry || t.first) continue;
        Vector3 l = Quaternion.Inverse(t.rot) * (p - t.pos);
        if (l.x >= t.capMin.x && l.x <= t.capMax.x && l.z >= t.capMin.z && l.z <= t.capMax.z && l.y >= t.capMin.y - t.heapAbove && l.y <= t.capMax.y && (!t.hasLid || l.y <= t.LidY(l.z)) && t.UnderMound(l)) return t;   // (bank2: under the lid, the region the solver carries)   // (bank: the heap reaches out of the mouth, the -y side, only; it also reached under the floor)
      }
      return null;
    }
    void FlushOutside(float nx, float nz) {
      Recentres++;
      float lo = 3f, hi = GN * GrainGround.FC - 3f;
      FlushWhere((p) => p.x < nx + lo || p.x > nx + hi || p.z < nz + lo || p.z > nz + hi);
    }
    void FlushWhere(Func<Vector3, bool> pred) {
      if (AliveCount == 0) return;
      Snapshot(out var pos, out var st);
      // anything still queued goes first
      for (int i = 0; i < hw; i++) {
        if (!alive[i] || (st[i] & 1u) == 0u) continue;
        Vector3 p = pos[i];
        if (pred != null && !pred(p)) continue;
        var holder = HeldBy(p);
        if (holder != null && holder.KeepBankedPts) holder.BankedPts.Add((p, (byte)((st[i] >> 3) & 3u), i));
        if (holder != null) { holder.Banked[(int)((st[i] >> 3) & 3u)]++; holder.BankedGold += slotGold[i]; Kill(i, p); BankedGrains++; continue; }   // in a container: it leaves with the container
        Settle(i, p); FlushedGrains++;
      }
    }

    // ------------------------------------------------------------ debug dump (F8)
    bool snapWanted, snapBusy; Vector4[] snapPos, snapVel; uint[] snapState; float snapTime = -1f, lastBenchMs = -1f;
    void SnapStep() {
      if (!snapWanted || snapBusy || AliveCount == 0 || stepNo % 30 != 0) return;
      snapBusy = true; int pend = 3; int hwNow = hw; Vector3 so = origin;
      var pp = new Vector4[hwNow]; var vv = new Vector4[hwNow]; var ss = new uint[hwNow]; int cnt = 0;
      Action done = () => { if (++cnt == pend) { snapPos = pp; snapVel = vv; snapState = ss; snapTime = Time.time; snapBusy = false; } };
      AsyncGPUReadback.Request(bPos[cur], hwNow * 16, 0, (r) => { if (!r.hasError && inited) { r.GetData<Vector4>().CopyTo(pp); for (int q = 0; q < pp.Length; q++) { pp[q].x += so.x; pp[q].y += so.y; pp[q].z += so.z; } } done(); });
      AsyncGPUReadback.Request(bVel[cur], hwNow * 16, 0, (r) => { if (!r.hasError && inited) r.GetData<Vector4>().CopyTo(vv); done(); });
      AsyncGPUReadback.Request(bState, hwNow * 4, 0, (r) => { if (!r.hasError && inited) r.GetData<uint>().CopyTo(ss); done(); });
    }
    /// <summary>Text block of `key value` lines for the debug dump; "off" when grain dirt is not running. Never stalls the frame.</summary>
    public static string DumpText() {
      var g = I; if (g == null || !g.inited) return "off";
      g.snapWanted = true;
      var sb = new System.Text.StringBuilder();
      int awake = g.AwakeCount, alive = g.AliveCount, sleeping = Mathf.Max(0, alive - awake);
      sb.AppendLine("grain_dirt on");
      sb.AppendLine("grains_alive " + alive); sb.AppendLine("grains_awake " + awake); sb.AppendLine("grains_sleeping " + sleeping);
      int[] bySoil = new int[4]; int moving = 0, free = 0; float fastest = 0f;
      if (g.snapState != null) {
        for (int i = 0; i < g.snapState.Length; i++) {
          uint st = g.snapState[i]; if ((st & 1u) == 0u) continue;
          bySoil[(st >> 3) & 3]++;
          if ((st & 2u) == 0u) { Vector4 v = g.snapVel[i]; float sp = new Vector3(v.x, v.y, v.z).magnitude; if (sp > 0.2f) moving++; if (sp > fastest) fastest = sp; free++; }
        }
      }
      sb.AppendLine("grains_moving " + moving); sb.AppendLine("grains_awake_free " + free);
      sb.AppendLine("fastest_speed_m_s " + fastest.ToString("0.0")); sb.AppendLine("snapshot_age_s " + (g.snapTime < 0 ? -1f : Time.time - g.snapTime).ToString("0.0"));
      for (int i = 0; i < 4; i++) sb.AppendLine("grains_" + GrainSoil.Names[i] + " " + bySoil[i]);
      sb.AppendLine("grain_diameter_m " + (2f * GrainR).ToString("0.000")); sb.AppendLine("grain_volume_l " + (Vg * 1000f).ToString("0.00"));
      sb.AppendLine("substeps " + Substeps); sb.AppendLine("iterations " + Iters);
      sb.AppendLine("tick_cpu_ms " + g.StepMs.ToString("0.00")); sb.AppendLine("tick_gpu_ms " + (g.lastBenchMs < 0 ? "n/a" : g.lastBenchMs.ToString("0.0")));
      sb.AppendLine("window_centre " + g.WindowCenter.x.ToString("0") + " " + g.WindowCenter.z.ToString("0")); sb.AppendLine("window_size_m " + (GN * GrainGround.FC).ToString("0"));
      sb.AppendLine("ledger_dug_m3 " + g.DigVolume.ToString("0.000")); sb.AppendLine("ledger_spawned_grains " + g.SpawnedGrains); sb.AppendLine("ledger_settled_m3 " + g.SettledVolume.ToString("0.000"));
      sb.AppendLine("ledger_grains_m3 " + (alive * Vg).ToString("0.000")); sb.AppendLine("ledger_pending_m3 " + g.PendingVolume.ToString("0.000"));
      sb.AppendLine("ledger_error_m3 " + (g.DigVolume - g.SettledVolume - alive * Vg - g.PendingVolume - g.DigVolumeInGrainsAtStart).ToString("0.0000"));
      sb.AppendLine("rescues " + g.Rescued); sb.AppendLine("tool_deep_hits " + g.ToolDeep);
      for (int i = 0; i < g.tools.Count; i++) {
        var t = g.tools[i];
        sb.AppendLine("tool" + i + "_name " + (t.hasOwner && t.owner != null ? t.owner.name : "-")); sb.AppendLine("tool" + i + "_mode " + (t.active ? (t.carry ? "carry" : "push") : "inactive"));
        sb.AppendLine("tool" + i + "_pos " + t.pos.x.ToString("0.0") + " " + t.pos.y.ToString("0.0") + " " + t.pos.z.ToString("0.0"));
        sb.AppendLine("tool" + i + "_inside " + t.Inside); sb.AppendLine("tool" + i + "_carried_m3 " + (t.Inside * Vg).ToString("0.000"));
        sb.AppendLine("tool" + i + "_force_n " + t.Force.x.ToString("0") + " " + t.Force.y.ToString("0") + " " + t.Force.z.ToString("0"));
        sb.AppendLine("tool" + i + "_torque_nm " + t.Torque.x.ToString("0") + " " + t.Torque.y.ToString("0") + " " + t.Torque.z.ToString("0"));
      }
      return sb.ToString();
    }
    /// <summary>grains.csv: x,y,z,soil,speed,state for every live grain, from the latest completed async readback (no stall).</summary>
    public static void DumpGrains(string path) {
      var g = I; if (g == null || !g.inited) { try { System.IO.File.WriteAllText(path, "off" + System.Environment.NewLine); } catch (Exception) { } return; }
      g.snapWanted = true;
      try {
        using (var w = new System.IO.StreamWriter(path)) {
          w.WriteLine("x,y,z,soil,speed,state");
          if (g.snapState == null) return;
          for (int i = 0; i < g.snapState.Length; i++) {
            uint st = g.snapState[i]; if ((st & 1u) == 0u) continue;
            Vector4 p = g.snapPos[i], v = g.snapVel[i]; float sp = new Vector3(v.x, v.y, v.z).magnitude;
            string state = (st & 2u) != 0u ? ((st >> 16) >= (uint)Mathf.RoundToInt(SettleSecs * 60f * Substeps) ? "settle_candidate" : "asleep") : sp > 0.2f ? "moving" : "resting";
            w.WriteLine(p.x.ToString("0.00") + "," + p.y.ToString("0.00") + "," + p.z.ToString("0.00") + "," + GrainSoil.Names[(st >> 3) & 3] + "," + sp.ToString("0.00") + "," + state);
          }
        }
      } catch (Exception e) { Debug.LogWarning("DumpGrains: " + e.Message); }
    }
    public float DigVolumeInGrainsAtStart;

    // ------------------------------------------------------------ test helpers
    /// <summary>Run n steps back to back and wait for the GPU: milliseconds per step.</summary>
    public float Bench(int n) {
      bool m = ManualStepping; ManualStepping = true;
      for (int i = 0; i < 3; i++) StepOnce(1f / 60f);
      bStats.GetData(new uint[20]);
      var sw = System.Diagnostics.Stopwatch.StartNew();
      for (int i = 0; i < n; i++) StepOnce(1f / 60f);
      bStats.GetData(new uint[20]);
      sw.Stop(); ManualStepping = m;
      lastBenchMs = (float)sw.Elapsed.TotalMilliseconds / n; return lastBenchMs;
    }
    public void SyncGpu() { bStats.GetData(new uint[20]); }
    public string Ledger() {
      return string.Format("grains {0} ({1:0.000} m3) pending {2:0.000} m3 | dug {3:0.000} m3, spawned {4} grains, settled {5} grains ({6:0.000} m3)", AliveCount, AliveCount * Vg, PendingVolume, DigVolume, SpawnedGrains, SettledGrains, SettledVolume) + string.Format(", caught {0} grains ({1:0.000} m3)", CaughtGrains, CaughtVolume);
    }

    // ------------------------------------------------------------ drawing
    Mesh mesh;
    void BuildMesh() {
      // a flat angular chip (the reference's live dirt: many small flat-shaded shards that lie mostly flat): a five-sided slab, its rim corners at
      // different radii and heights, the top peaked a little off centre, a plain pentagon underneath. 18 flat facets, no spikes.
      var rnd = new System.Random(11);
      System.Func<float, float> J = k => 1f + k * (2f * (float)rnd.NextDouble() - 1f);
      const int N = 5;
      var top = new Vector3[N]; var bot = new Vector3[N];
      for (int i = 0; i < N; i++) {
        float ang = (i + 0.35f * (2f * (float)rnd.NextDouble() - 1f)) * 2f * Mathf.PI / N;
        float r = 0.78f + 0.22f * (float)rnd.NextDouble();
        top[i] = new Vector3(Mathf.Cos(ang) * r * 0.92f, 0.30f * J(0.5f), Mathf.Sin(ang) * r * 0.92f);
        bot[i] = new Vector3(Mathf.Cos(ang) * r, -0.28f * J(0.4f), Mathf.Sin(ang) * r);
      }
      var apex = new Vector3(0.12f, 0.46f, -0.08f);
      var verts = new List<Vector3>(); var tris = new List<int>();
      System.Action<Vector3, Vector3, Vector3, Vector3> T = (o, a, b2, c2) => {
        // wind so the facet faces away from the chip's centre
        if (Vector3.Dot(Vector3.Cross(b2 - a, c2 - a), (a + b2 + c2) / 3f - o) < 0f) { var tmp = b2; b2 = c2; c2 = tmp; }
        tris.Add(verts.Count); verts.Add(a); tris.Add(verts.Count); verts.Add(b2); tris.Add(verts.Count); verts.Add(c2);
      };
      Vector3 mid = Vector3.zero;
      for (int i = 0; i < N; i++) {
        int k = (i + 1) % N;
        T(mid, apex, top[i], top[k]);
        T(mid, top[i], bot[i], bot[k]); T(mid, top[i], bot[k], top[k]);
      }
      T(mid, bot[0], bot[1], bot[2]); T(mid, bot[0], bot[2], bot[3]); T(mid, bot[0], bot[3], bot[4]);
      mesh = new Mesh { name = "grainChip" };
      mesh.SetVertices(verts); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
      // (Nov 27 2026, "the grains look weird, more like clods") drawn as the clods were: the clods' lumpy mesh in the dig site's own dirt materials
      if (!ChipLook) { var cm = Mining.DirtGrains.ClodMesh; if (cm != null) mesh = cm; }
      // (FPS-BaseBuilder) this game draws with HDRP, which Nakusp's built-in-pipeline chip shader can't run in: the chips are drawn with the
      // game's own lit material, one per soil, from a copy of the grains read back from the graphics card (see DrawNow)
      mats = new Material[4];
      var lit = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
      int[] clodCat = { 0, 2, 1, 3 };   // topsoil, clay, sand, gravel -> the clods' dirt, clay, sand, gravel
      for (int i = 0; i < 4; i++) {
        var cmat = ChipLook ? null : Mining.DirtGrains.ClodMaterial(clodCat[i]);
        if (cmat != null) { mats[i] = new Material(cmat) { name = cmat.name + " (grain " + GrainSoil.Names[i] + ")", enableInstancing = true }; continue; }
        var m = new Material(lit) { name = "Grain " + GrainSoil.Names[i], enableInstancing = true };
        var c = GrainSoil.Tint[i]; m.color = c; if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.05f);
        mats[i] = m;
      }
      for (int k = 0; k < 4; k++) batches[k] = new List<Matrix4x4[]>();
    }
    Material[] mats;
    readonly Vector3[] bMin = new Vector3[4], bMax = new Vector3[4];
    /// <summary>(tests) false: the grains drawn with no bounds given, the old way.</summary>
    public static bool DrawBounds = System.Environment.GetEnvironmentVariable("GRAIN_BOUNDS") != "0";
    /// <summary>A grain's clod against its radius, and how much bigger the big clods are.</summary>
    public static float ClodSize = 1.3f, ClodBig = 1.6f;
    Matrix4x4[] baseM = new Matrix4x4[0]; int baseBuilt;
    GrainTool[] moveT = new GrainTool[0]; Quaternion[] moveInv = new Quaternion[0], moveRot = new Quaternion[0], movePrevQ = new Quaternion[0]; Vector3[] moveFrom = new Vector3[0], moveTo = new Vector3[0], movePrevP = new Vector3[0]; float[] moveDt = new float[0];
    /// <summary>How far a chip is drawn below its grain's centre (m): the chips are flatter than the grain is round, so drawn at the centre they hovered over the steel and the ground.</summary>
    public static float DrawDrop = -0.15f;
    /// <summary>Draw the grains as the old flat chips (not clods).</summary>
    public static bool ChipLook = false;
    float drawDrop => DrawDrop * GrainR;
    /// <summary>Each slot's chip turn and size (its matrix with no position), from the slot's number.</summary>
    void EnsureBase(int n) {
      if (n <= baseBuilt) return;
      if (baseM.Length < n) { var nb = new Matrix4x4[Mathf.Max(n, Mathf.Min(Capacity, baseM.Length * 2 + 1024))]; System.Array.Copy(baseM, nb, baseBuilt); baseM = nb; }
      if (ChipLook) {
        float sxz = GrainR * 1.25f, sy = GrainR * 2.0f;   // (thicker than the old 1.5: a pile of flat chips showed daylight between its layers)
        var scale = new Vector3(sxz, sy, sxz);
        for (int i = baseBuilt; i < baseM.Length; i++) {
          uint h = Hash((uint)i * 2654435761u + 17u);
          var rot = Quaternion.Euler((h & 31u) - 15f, (h >> 5) % 360u, ((h >> 14) & 31u) - 15f);
          float sz = 0.85f + 0.3f * ((h >> 20) & 255u) / 255f;
          baseM[i] = Matrix4x4.TRS(Vector3.zero, rot, scale * sz);
        }
      } else {
        // clods: round lumps a little bigger than the grain (so a heap reads as lumps of dirt, not a pile of chips), turned every which way,
        // sizes mixed, and about one in six a big clod that swallows its neighbours (the chunks in a scoop of dug dirt)
        for (int i = baseBuilt; i < baseM.Length; i++) {
          uint h = Hash((uint)i * 2654435761u + 17u), h2 = Hash(h ^ 0x9e3779b9u);
          var rot = Quaternion.Euler((h & 511u) * (360f / 512f), ((h >> 9) & 511u) * (360f / 512f), ((h >> 18) & 511u) * (360f / 512f));
          float sz = 0.8f + 0.45f * (h2 & 255u) / 255f;
          if (((h2 >> 8) % 6u) == 0u) sz *= ClodBig;
          float r = GrainR * ClodSize * sz;
          baseM[i] = Matrix4x4.TRS(Vector3.zero, rot, new Vector3(r * 1.1f, r * 0.85f, r));
        }
      }
      baseBuilt = baseM.Length;
    }
    // ---- what's drawn: the latest read-back copy of every grain, carried along with the steel that holds it since it was read
    Vector4[] drawPos = new Vector4[0]; uint[] drawState = new uint[0]; int drawN; bool drawBusy;
    // (Nov 28 2026, "the clods are still kinda falling in slow mo when dumped and like jitter frame by frame when falling") each grain's speed
    // with the copy and the physics time it's from: drawn moved on by its speed to the time the machines are drawn at (a step behind, as
    // their bodies are interpolated). The copies come back a frame or two late and unevenly, and the grains step 50 times a second, so at
    // 150 frames a second a falling clod hung for two or three frames then jumped.
    Vector4[] drawVel = new Vector4[0]; float drawT;
    /// <summary>(tests) false: drawn where the copy has them, the old way.</summary>
    public static bool SmoothFall = !GrainArgs.Flag("-gnosmoothfall");
    /// <summary>(tests: false, the old way) grains in the air drawn falling on between copies, not just carried on at the speed they had.</summary>
    public static bool FallGravity = true;
    /// <summary>How far on from the copy the grains are drawn at most (s): a copy later than that and they stand still till the next.</summary>
    public static float FallAhead = 0.1f;
    /// <summary>(tests) the grain slot whose drawn place is kept in TrackedDrawn each frame.</summary>
    public int TrackSlot = -1; public Vector3 TrackedDrawn; public int TrackedFrame; public float TrackedTime;
    /// <summary>(tests) and that grain's drawn place in this tool's frame as drawn (TrackedLocal).</summary>
    public GrainTool TrackTool; public Vector3 TrackedLocal;
    struct ToolSnap { public GrainTool t; public Vector3 p; public Quaternion q; public Vector3 pp; public Quaternion qp; public float dt; }
    float lastStepDt = 0.02f;
    /// <summary>(Dec 3 2026, "the dirt clods are still jittering when swinging ... especially when I first start dumping or when coming to a stop
    /// ... they just try to pop out the side of the bucket and phase through") The load is drawn riding in its bucket from where the clods'
    /// own bucket was when the copy was read (the steel they were solved against), not from where the bucket was drawn then. The clods see
    /// the arm a frame late and evenly (ArmSmooth); the drawn bucket is where this frame's angles put it. Between the two, in a swing, is
    /// a few centimetres sideways, more or less of it from frame to frame and as the swing starts and stops: the whole load was drawn that
    /// much out of place in the bucket, shaking, and through its side plate. (tests) false: the old way.</summary>
    public static bool DrawFromSimPose = true;
    /// <summary>And a bucket's load is drawn riding in it whether it's carrying or tipped to dump (what slides, slides on against the steel as
    /// drawn): let go as the bucket tipped, the load was drawn trailing the steel from that frame on. (tests) false: only while carrying.</summary>
    public static bool DrawRideTipped = true;
    /// <summary>(Dec 4 2026) A clod riding in a bucket is drawn sliding on from the copy only if it really is sliding (over SlideMin m/s
    /// against the steel, eased in up to twice that; under it, the speed is the solver's own tremor and the clod is drawn where the step
    /// left it), and never into or through the steel (GrainTool.DrawFree). (tests) false: the way before.</summary>
    public static bool DrawSlideSafe = true; public static float SlideMin = 0.25f;
    ToolSnap[] drawTools = new ToolSnap[0], netTools = new ToolSnap[0];
    readonly List<Matrix4x4[]>[] batches = new List<Matrix4x4[]>[4]; readonly int[] batchN = new int[4];
    /// <summary>(tests) read-backs that arrived for drawing, and grains in the last frame drawn.</summary>
    public int DrawReads, DrawnLast;
    void RequestDraw() {
      if (drawBusy || hw == 0) return;
      drawBusy = true; int n = hw; Vector3 so = origin; int pend = SmoothFall ? 3 : 2, got = 0, sn = stepNo; float tt = Time.fixedTime;
      // (Dec 2026) the arrays it's read into are kept and used again (three new ones of every grain each time was ~300 KB of garbage a frame)
      if (spPos == null || spPos.Length < n) spPos = new Vector4[Mathf.Max(n, n + n / 4)];
      if (spState == null || spState.Length < n) spState = new uint[Mathf.Max(n, n + n / 4)];
      if (SmoothFall && (spVel == null || spVel.Length < n)) spVel = new Vector4[Mathf.Max(n, n + n / 4)];
      var pp = spPos; var ss = spState; var vv = SmoothFall ? spVel : null;
      var ts = new List<ToolSnap>(); foreach (var t in tools) if (t.active && (t.carry || (DrawRideTipped && t.hasOwner && t.follow != null && t.capMax.x > t.capMin.x)) && !t.first) {
        t.DrawPose(out var dp, out var dq);
        bool jumped = (t.pos - t.stepFromPos).sqrMagnitude > 0.36f || Quaternion.Angle(t.stepFromRot, t.rot) > 40f;   // (placed, not moved: as the step takes it)
        if (DrawFromSimPose) ts.Add(new ToolSnap { t = t, p = t.pos, q = t.rot, pp = jumped ? t.pos : t.stepFromPos, qp = jumped ? t.rot : t.stepFromRot, dt = Mathf.Max(1e-3f, lastStepDt) });
        else ts.Add(new ToolSnap { t = t, p = dp, q = dq, pp = dp, qp = dq, dt = 0.02f });
      }
      // (multiplayer: every bucket and box a machine owns, carrying or not: an open bucket's load still rides in it on the friends' games,
      // or it hung in the air where the bucket had been. Nov 28 2026, "with the 70 ton the clods are super glitchy")
      var nts = new List<ToolSnap>(); foreach (var t in tools) if (t.active && !t.first && t.hasOwner && t.follow != null && t.capMax.x > t.capMin.x) { t.DrawPose(out var dp, out var dq); nts.Add(new ToolSnap { t = t, p = dp, q = dq }); }
      void Done() { if (++got < pend) return; spPos = drawPos; spState = drawState; spVel = drawVel; drawPos = pp; drawState = ss; drawVel = vv ?? noVel; drawT = tt; drawN = n; drawTools = ts.ToArray(); netTools = nts.ToArray(); drawStep = sn; drawBusy = false; DrawReads++; }
      if (vv != null) AsyncGPUReadback.Request(bVel[cur], n * 16, 0, (r) => { if (!r.hasError && inited) Unity.Collections.NativeArray<Vector4>.Copy(r.GetData<Vector4>(), 0, vv, 0, n); Done(); });
      AsyncGPUReadback.Request(bPos[cur], n * 16, 0, (r) => { if (!r.hasError && inited) { Unity.Collections.NativeArray<Vector4>.Copy(r.GetData<Vector4>(), 0, pp, 0, n); for (int q = 0; q < n; q++) { pp[q].x += so.x; pp[q].y += so.y; pp[q].z += so.z; } } Done(); });
      AsyncGPUReadback.Request(bState, n * 4, 0, (r) => { if (!r.hasError && inited) Unity.Collections.NativeArray<uint>.Copy(r.GetData<uint>(), 0, ss, 0, n); Done(); });
    }
    Vector4[] spPos, spVel; uint[] spState; static readonly Vector4[] noVel = new Vector4[0];
    /// <summary>(FPS-BaseBuilder) Any grain (from the latest read-back copy) within `margin` of these boxes, put on this tool where it is now? (Steel is only added where no dirt is: a box that appears round grains throws them.)</summary>
    public bool AnyIn(GrainTool t, List<GrainTool.Box> bx, float margin) {
      if (t == null || bx == null || bx.Count == 0) return false;
      Quaternion inv = Quaternion.Inverse(t.rot);
      for (int i = 0; i < drawN; i++) {
        if ((drawState[i] & 1u) == 0u || !alive[i]) continue;
        Vector3 l = inv * ((Vector3)drawPos[i] - t.pos);
        foreach (var b in bx) { Vector3 d = Quaternion.Inverse(b.q) * (l - b.c); if (Mathf.Abs(d.x) < b.h.x + margin && Mathf.Abs(d.y) < b.h.y + margin && Mathf.Abs(d.z) < b.h.z + margin) return true; }
      }
      return false;
    }
    static uint Hash(uint x) { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16; return x; }
    // ---- (Nov 28 2026, multiplayer: "i want every clod accurate if he sees it in his bucket i see it in his bucket") the latest copy of the
    // grains, for sending to friends (GrainNet), and how each slot's clod looks (so it's drawn the same on their game)
    /// <summary>The latest read-back copy: grains in it, their places, speeds and states, its physics time and how many copies so far.</summary>
    public int NetCopy(out Vector4[] pos, out Vector4[] vel, out uint[] state, out float t, out int reads) {
      pos = drawPos; vel = drawVel; state = drawState; t = drawT; reads = DrawReads; return inited ? drawN : 0;
    }
    /// <summary>The carrying containers in the latest copy, where they were when it was read.</summary>
    public void NetCopyTools(List<(GrainTool t, Vector3 p, Quaternion q)> into) {
      into.Clear(); foreach (var ts in netTools) if (ts.t != null && ts.t.active) into.Add((ts.t, ts.p, ts.q));
    }
    /// <summary>A slot holds a grain now (not one killed since the copy was read).</summary>
    public bool SlotAlive(int i) => alive != null && i >= 0 && i < alive.Length && alive[i];
    /// <summary>How the clod of grain slot `i` is turned and sized (its matrix with no place), as drawn.</summary>
    public static Matrix4x4 LookOf(int i) {
      uint h = Hash((uint)i * 2654435761u + 17u), h2 = Hash(h ^ 0x9e3779b9u);
      if (ChipLook) {
        float sxz = GrainR * 1.25f, sy = GrainR * 2.0f;
        var crot = Quaternion.Euler((h & 31u) - 15f, (h >> 5) % 360u, ((h >> 14) & 31u) - 15f);
        float csz = 0.85f + 0.3f * ((h >> 20) & 255u) / 255f;
        return Matrix4x4.TRS(Vector3.zero, crot, new Vector3(sxz, sy, sxz) * csz);
      }
      var rot = Quaternion.Euler((h & 511u) * (360f / 512f), ((h >> 9) & 511u) * (360f / 512f), ((h >> 18) & 511u) * (360f / 512f));
      float sz = 0.8f + 0.45f * (h2 & 255u) / 255f;
      if (((h2 >> 8) % 6u) == 0u) sz *= ClodBig;
      float r = GrainR * ClodSize * sz;
      return Matrix4x4.TRS(Vector3.zero, rot, new Vector3(r * 1.1f, r * 0.85f, r));
    }
    /// <summary>How far below its grain's centre a clod is drawn (m).</summary>
    public static float DrawDropM => DrawDrop * GrainR;
    void LateUpdate() { long t0 = Core.LagParts.T(); long pc = GrainPerf.T(); CatchStep(); GrainPerf.Add(7, pc); pc = GrainPerf.T(); DrawNow(); GrainPerf.Add(GrainPerf.Draw, pc); Core.LagParts.GrainDrawMs += Core.LagParts.Since(t0); }

    // ---- (FPS-BaseBuilder) trucks and hoppers: this game's beds and hoppers aren't steel the grains know, so a grain falling
    // through one (a truck bed, the wash plant's hopper) becomes that receiver's load there, as a falling clod does
    int drawStep, catchSeen = -1; float catchersAt = -9f;
    readonly List<Mining.IGrainCatch> catchers = new List<Mining.IGrainCatch>();
    /// <summary>(tests) grains that fell into a truck or hopper, and their dirt (m3).</summary>
    public int CaughtGrains; double caughtV; public float CaughtVolume => (float)caughtV;
    /// <summary>How far under a catch box a grain still counts as having fallen through it (they're read back every frame or two).</summary>
    public static float CatchBelow = 0.6f;
    void CatchStep() {
      if (!inited || drawN == 0 || DrawReads == catchSeen || AliveCount == 0) return;
      catchSeen = DrawReads;
      if (Time.time - catchersAt > 1.5f || catchersAt < 0f) {
        catchersAt = Time.time; catchers.Clear();
        // (Dec 8 2026, "dosent hitch or stutter when digging") by kind, not every script there is: going through all of them every
        // 1.5 s was a 10-20 ms frame while digging
        foreach (var mb in FindObjectsByType<FPSBase.Vehicles.DumpPickup>(FindObjectsSortMode.None)) if (mb.isActiveAndEnabled) catchers.Add(mb);
        foreach (var mb in FindObjectsByType<Mining.WashPlant>(FindObjectsSortMode.None)) if (mb.isActiveAndEnabled) catchers.Add(mb);
        foreach (var mb in FindObjectsByType<Mining.AggregateYard>(FindObjectsSortMode.None)) if (mb.isActiveAndEnabled) catchers.Add(mb);
      }
      if (catchers.Count == 0) return;
      foreach (var c in catchers) {
        var vol = c?.GrainCatchVolume; if (vol == null || !vol.gameObject.activeInHierarchy) continue;
        var rec = c as Mining.IMaterialReceiver; if (rec == null) continue;
        float free = rec.FreeSpace; if (free <= Vg * 0.5f) continue;
        var b = vol.bounds; if (!Covers(b.center, -2f)) continue;
        var w2l = vol.transform.worldToLocalMatrix; Vector3 h = vol.size * 0.5f;
        float below = CatchBelow / Mathf.Max(1e-3f, Mathf.Abs(vol.transform.lossyScale.y));
        var load = new Mining.MaterialLoad(); int n = 0;
        for (int i = 0; i < drawN && free > Vg * 0.5f; i++) {
          if ((drawState[i] & 1u) == 0u || !alive[i] || slotStep[i] > drawStep) continue;   // (a slot freed and used again since the copy was read: not that grain)
          Vector3 p = drawPos[i];
          if (p.y > b.max.y || p.y < b.min.y - CatchBelow || p.x < b.min.x || p.x > b.max.x || p.z < b.min.z || p.z > b.max.z) continue;
          Vector3 l = w2l.MultiplyPoint3x4(p) - vol.center;
          if (Mathf.Abs(l.x) > h.x || Mathf.Abs(l.z) > h.z || l.y > h.y || l.y < -h.y - below) continue;
          if (HeldBy(p) != null || !rec.AcceptsAt(p)) continue;   // (still in a bucket lowered into the bed: the bucket's)
          load.Add(GrainSoil.Load(slotSoil[i], Vg, slotGold[i]));
          Kill(i, p); n++; free -= Vg;
        }
        if (n == 0) continue;
        CaughtGrains += n; caughtV += n * (double)Vg;
        rec.Receive(load);
      }
    }
    /// <summary>Submit the grains for drawing.</summary>
    float[] drawW = new float[0]; int[] drawWF = new int[0]; int drawWStep;
    public void DrawNow() {
      if (!inited || mesh == null || drawN == 0 || AliveCount == 0 || GrainPerf.SkipDraw) { DrawnLast = 0; return; }
      for (int k = 0; k < 4; k++) batchN[k] = 0;
      // (perf, Nov 26 2026) each slot's turn and size come from its number: made once and kept (a quaternion and a matrix built for every
      // grain every frame were 4 ms a frame with the 150 t's 18 000 grains out); and only the containers that moved since the copy was read
      // are looked at, with their turn worked out once a frame, not once a grain
      EnsureBase(drawN);
      if (KeepDrawn && DrawnAll.Length < drawN) { DrawnAll = new Vector3[Capacity]; DrawnStamp = new int[Capacity]; DrawnHow = new int[Capacity]; DrawnDbg = new string[Capacity]; }
      int nm = 0;
      if (moveT.Length < drawTools.Length) { moveT = new GrainTool[drawTools.Length]; moveInv = new Quaternion[drawTools.Length]; moveRot = new Quaternion[drawTools.Length]; moveFrom = new Vector3[drawTools.Length]; moveTo = new Vector3[drawTools.Length]; movePrevP = new Vector3[drawTools.Length]; movePrevQ = new Quaternion[drawTools.Length]; moveDt = new float[drawTools.Length]; }
      for (int t = 0; t < drawTools.Length; t++) {
        var ts = drawTools[t]; var tl = ts.t; if (!tl.active) continue;
        tl.DrawPose(out var np, out var nq);
        if ((np - ts.p).sqrMagnitude < 1e-8f && Mathf.Abs(Quaternion.Dot(nq, ts.q)) > 0.9999999f) continue;   // (still where it was read: nothing to move)
        moveT[nm] = tl; moveInv[nm] = Quaternion.Inverse(ts.q); moveRot[nm] = nq; moveTo[nm] = np; moveFrom[nm] = ts.p; movePrevP[nm] = ts.pp; movePrevQ[nm] = ts.qp; moveDt[nm] = ts.dt; nm++;
      }
      int drawn = 0;
      for (int k = 0; k < 4; k++) { bMin[k] = new Vector3(1e9f, 1e9f, 1e9f); bMax[k] = -bMin[k]; }
      // (how far on from the copy's time: to a step before now, as the machines are drawn; at most a few frames' worth on, if the copy's late)
      float fdt = Time.fixedDeltaTime;
      float ahead = drawVel.Length >= drawN ? Mathf.Clamp(Time.time - fdt - drawT, -fdt, FallAhead) : 0f, gHalf = FallGravity ? 0.5f * Physics.gravity.y * ahead * ahead : 0f;
      for (int i = 0; i < drawN; i++) {
        // (a slot freed and used again since the copy was read holds another clod: drawn from the copy, the new clod showed for a frame or
        // two where the old one had lain, then jumped to its own place)
        uint st = drawState[i]; if ((st & 1u) == 0u || !alive[i] || slotStep[i] > drawStep) continue;
        Vector3 p = drawPos[i]; bool carried = false, worldDrawn = false;
        // in a bucket or a truck box that has moved on since the copy was read: moved with it (else the load trails the steel by a frame or two)
        for (int t = 0; t < nm; t++) {
          var tl = moveT[t];
          Vector3 l = moveInv[t] * (p - moveFrom[t]);
          float om = DrawSlideSafe ? 0.5f : 0.1f;
          if (l.x < tl.capMin.x - om || l.x > tl.capMax.x + om || l.z < tl.capMin.z - om || l.z > tl.capMax.z + om || l.y < tl.capMin.y - tl.heapAbove - om || l.y > tl.capMax.y + om) continue;
          // (Dec 4 2026, "MAKE SURE 100% that the clods do not phase through") a clod the bucket isn't carrying - beside it, or the step
          // has it outside the bucket's hollow and its heap: on the ground under the mouth of a bucket swung over it - is drawn where
          // it is, not carried: the drawn bucket can be 0.5 m on from the copy in a fast swing at 20 frames a second, and those clods
          // were drawn dragged 0.3 to 0.8 m after the bucket for a frame, then back. But never into or through the steel as drawn:
          // one the drawn steel has reached is pushed along by it (clods beside a bucket were drawn where the copy had them, inside
          // the side plate the drawn bucket had since swung onto them)
          // How much the clod goes with the steel says how it's drawn. All the way (the load riding in it): where the step had it in the
          // bucket, put in the bucket as it's drawn now, plus its slide. Not at all (on the ground under the mouth of a bucket swung
          // over it, or beside it): where it lies. In between, in between: there's no moment a clod is taken for the one and then the
          // other, and drawn first here, then a bucket's lead further on (0.3 to 0.8 m: clods jumping after the bucket and back).
          // And never into or through the steel as drawn: one the drawn steel has reached is pushed along by it
          worldDrawn = false;
          bool outside = l.x < tl.capMin.x - 0.1f || l.x > tl.capMax.x + 0.1f || l.z < tl.capMin.z - 0.1f || l.z > tl.capMax.z + 0.1f || l.y < tl.capMin.y - tl.heapAbove - 0.1f || l.y > tl.capMax.y + 0.1f;
          if (!DrawSlideSafe) {
            if (ahead != 0f && drawVel.Length >= drawN) { Vector4 v4 = drawVel[i]; Vector3 steelV = DrawFromSimPose ? (p - (movePrevP[t] + movePrevQ[t] * l)) / moveDt[t] : tl.PointVel(p, fdt); l += moveInv[t] * ((new Vector3(v4.x, v4.y, v4.z) - steelV) * ahead); }
          } else {
            bool haveV = ahead != 0f && drawVel.Length >= drawN, asleep = (st & 2u) != 0u;
            Vector3 cv = Vector3.zero; if (haveV) { Vector4 v4 = drawVel[i]; cv = new Vector3(v4.x, v4.y, v4.z); }
            float w = outside ? 1f : 0f; Vector3 lIn = l;
            if (!outside && haveV) {
              if (asleep) w = (st & 192u) == 64u ? 1f : 0f;   // (asleep, its speed reads zero: riding as one piece with the bucket, unless the step has it outside the hollow and touching nothing of it)
              else {
                Vector3 steelV = DrawFromSimPose ? (p - (movePrevP[t] + movePrevQ[t] * l)) / moveDt[t] : tl.PointVel(p, fdt);
                Vector3 rel = cv - steelV; float rs = rel.magnitude, sv = steelV.magnitude;
                // (the slide: a clod asleep has none; under SlideMin it's the solver's own tremor)
                if (rs > SlideMin) lIn = l + moveInv[t] * (rel * (ahead * Mathf.Clamp01((rs - SlideMin) / SlideMin)));
                if (sv > 1f) w = Mathf.Clamp01((rs / sv - 0.3f) * 2f) * Mathf.Clamp01((sv - 1f) / 1.5f);
                // (with the steel slow there's no telling by speed: then the step's own word for it, outside the hollow and its heap
                // and touching nothing of the bucket's)
                if ((st & 192u) == 64u) w = 1f;
              }
            }
            // (and a clod goes from the one to the other over a few frames, not in one: a load the bucket is jerked out from under was
            // drawn with it one frame and where it was the next, the bucket's lead apart)
            if (drawW.Length < drawN) { drawW = new float[Capacity]; drawWF = new int[Capacity]; }
            if (drawWF[i] == Time.frameCount - 1 && slotStep[i] <= drawWStep) w = Mathf.MoveTowards(drawW[i], w, 0.2f);
            drawW[i] = w; drawWF[i] = Time.frameCount;
            Vector3 to = lIn;
            if (w > 0f) {
              Vector3 pw = p + cv * ahead;
              if (gHalf != 0f && !asleep) { float sp2 = cv.sqrMagnitude; if (sp2 > 0.09f) pw.y += gHalf * Mathf.Clamp01((sp2 - 0.09f) / 0.6f); }
              to = Vector3.Lerp(lIn, Quaternion.Inverse(moveRot[t]) * (pw - moveTo[t]), w); worldDrawn = w > 0.5f;
            }
            if (to != l) l = tl.DrawUpTo(l, to, 0.6f * GrainR);
          }
          if (KeepDrawn) { Vector3 q0 = moveTo[t] + moveRot[t] * l; if ((q0 - p).sqrMagnitude > 0.04f) DrawnDbg[i] = $"tool {t} of {nm} from {moveFrom[t]:0.00} to {moveTo[t]:0.00}, sim now {tl.pos:0.00}, clod {p:0.00} to {q0:0.00}, l {l:0.00}, f{Time.frameCount}"; }
          p = moveTo[t] + moveRot[t] * l; carried = true; break;
        }
        if (!carried && ahead != 0f) {
          Vector4 v = drawVel[i]; p.x += v.x * ahead; p.y += v.y * ahead; p.z += v.z * ahead;
          // (Dec 2026, "make sure that the dirt clods fall smoothly and match frame rate") a clod in the air keeps falling faster between copies:
          // drawn on at the speed it had, it fell short and caught up with a jerk when the next copy came (every frame or two, unevenly). Moving
          // grains get the fall too (eased in from rest, so a clod lying still doesn't sink)
          if (gHalf != 0f && (st & 2u) == 0u) { float sp2 = v.x * v.x + v.y * v.y + v.z * v.z; if (sp2 > 0.09f) p.y += gHalf * Mathf.Clamp01((sp2 - 0.09f) / 0.6f); }
        }
        if (KeepDrawn) { DrawnAll[i] = p; DrawnStamp[i] = Time.frameCount; DrawnHow[i] = (carried ? 1 : 0) | (int)((st & 0xffu) << 1) | (worldDrawn ? 0x10000 : 0); DrawnAhead = ahead; }
        if (i == TrackSlot) { TrackedDrawn = p; TrackedFrame = Time.frameCount; TrackedTime = Time.time; if (TrackTool != null) { TrackTool.DrawPose(out var tp, out var tq); TrackedLocal = Quaternion.Inverse(tq) * (p - tp); } }
        int k = (int)((st >> 3) & 3u);
        int bi = batchN[k] / 1023, bj = batchN[k] % 1023;
        if (bi >= batches[k].Count) batches[k].Add(new Matrix4x4[1023]);
        Matrix4x4 m = baseM[i]; m.m03 = p.x; m.m13 = p.y + drawDrop; m.m23 = p.z;
        batches[k][bi][bj] = m;
        bMin[k] = Vector3.Min(bMin[k], p); bMax[k] = Vector3.Max(bMax[k], p);
        batchN[k]++; drawn++;
      }
      for (int k = 0; k < 4; k++) {
        if (batchN[k] == 0) continue;
        var rp = new RenderParams(mats[k]) { shadowCastingMode = GrainPerf.NoChipShadow ? ShadowCastingMode.Off : ShadowCastingMode.On, receiveShadows = true };
        // (where they are: without it the draw has no bounds and goes into every shadow map there is)
        if (DrawBounds) { var bb = new Bounds(); bb.SetMinMax(bMin[k] - Vector3.one * 0.5f, bMax[k] + Vector3.one * 0.5f); rp.worldBounds = bb; }
        for (int b = 0; b * 1023 < batchN[k]; b++) Graphics.RenderMeshInstanced(rp, mesh, 0, batches[k][b], Mathf.Min(1023, batchN[k] - b * 1023));
      }
      DrawnLast = drawn; drawWStep = drawStep;
      if (OnDrawn != null) OnDrawn();
    }
  }
}
