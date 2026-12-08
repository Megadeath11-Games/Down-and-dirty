using System.Globalization;
using System.IO;
using FPSBase.Grains;
using FPSBase.Mining;
using UnityEngine;

namespace FPSBase.Vehicles
{
    /// <summary>
    /// (Dec 2026, "i can show you how i dig") A record of how the excavator is dug with: ten times a second while the arm is being
    /// worked, the sticks, the arm's angles, where the teeth are in the ground and what the bucket has cut and holds, written to
    /// diglog.csv beside the saves. Started afresh each time the game starts, and it stops at 6000 lines (ten minutes of digging).
    /// </summary>
    public partial class MiniExcavator
    {
        /// <summary>Off: nothing is written.</summary>
        public static bool DigLogOn = true;
        static StreamWriter digLog; static int digLogLines; static bool digLogTried;
        float digLogAt, digLogIdle = 99f, digCut0, digPush0, digSpill0;
        public static string DigLogPath => Path.Combine(Application.persistentDataPath, "diglog.csv");

        /// <summary>How full the bucket is, for the panel: "62% full (0.84 of 1.35 m³) · ".</summary>
        string BucketFill()
        {
            if (bucketCapacity <= 0f) return "";
            float v = gMode && gTool != null ? gTool.Inside * GrainSim.Vg : bucketLoad.volume;
            // (grains: how full its room is, and the dirt that is; see GrainFullByRoom)
            if (gMode && gTool != null) return $"{GrainRoomFill * 100f:0}% full ({v:0.00} m³ of dirt) · ";
            return $"{v / bucketCapacity * 100f:0}% full ({v:0.00} of {bucketCapacity:0.00} m³) · ";
        }

        void DigLogTick(float dt)
        {
            if (!DigLogOn || testInputs != null || NetRemote || Application.isBatchMode) return;
            var i = LastInputs;
            bool busy = Mathf.Abs(i.boom) > 0.05f || Mathf.Abs(i.stick) > 0.05f || Mathf.Abs(i.bucket) > 0.05f || Mathf.Abs(i.swing) > 0.05f;
            digLogIdle = busy ? 0f : digLogIdle + dt;
            if (digLogIdle > 2f || Time.time - digLogAt < 0.1f || digLogLines > 6000 || bucketTip == null) return;
            digLogAt = Time.time;
            if (digLog == null)
            {
                if (digLogTried) return;
                digLogTried = true;
                try
                {
                    digLog = new StreamWriter(DigLogPath, false);
                    digLog.WriteLine("t,machine,ground,grains,boomIn,stickIn,bucketIn,swingIn,boomDeg,stickDeg,bucketDeg,swingDeg,tipBelowSurface,looseUnderTip,scooping,steep,cut,pushed,spilled,inBucket,capacity,fresh,spilt,heapDrag,digSlow,clodPush,holdG,clodsAlive,fps");
                }
                catch { digLog = null; return; }
            }
            Vector3 tip = bucketTip.position;
            var site = DigSite.At(tip);
            float below = 0f, loose = 0f; string ground = "none";
            if (site != null) { float sy = site.SurfaceY(tip); below = sy - tip.y; loose = sy - site.NativeY(tip); ground = site.countryTile ? "land" : "mine"; }
            float inB = gMode && gTool != null ? gTool.Inside * GrainSim.Vg : bucketLoad.volume;
            var c = CultureInfo.InvariantCulture;
            try
            {
                digLog.WriteLine(string.Format(c, "{0:0.00},{1},{2},{3},{4:0.00},{5:0.00},{6:0.00},{7:0.00},{8:0.0},{9:0.0},{10:0.0},{11:0.0},{12:0.00},{13:0.00},{14},{15:0.00},{16:0.000},{17:0.000},{18:0.000},{19:0.000},{20:0.00},{21:0.000},{22:0.000},{23:0.00},{24:0.00},{25:0.00},{26:0.0},{27},{28:0}",
                    Time.time, displayName, ground, gMode ? 1 : 0, i.boom, i.stick, i.bucket, i.swing, boom, stick, bucket, swing, below, loose, LastScooping ? 1 : 0, LastSteep,
                    GrainCut - digCut0, GrainPushed - digPush0, GrainSpilled - digSpill0, inB, bucketCapacity, gFresh, gSpilt, HeapDrag, DigSlow, GrainPush, HoldG,
                    GrainSim.I != null ? GrainSim.I.AliveCount : 0, 1f / Mathf.Max(0.001f, Time.unscaledDeltaTime)));
                digCut0 = GrainCut; digPush0 = GrainPushed; digSpill0 = GrainSpilled;
                if (++digLogLines % 10 == 0) digLog.Flush();
            }
            catch { }
        }
    }
}
