using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// Server-confirmed pose of one hand. Pose is normalized: x right, y up, each -1..1.
    public struct HandPoseState : INetworkSerializable, IEquatable<HandPoseState>
    {
        public Vector2 Pose;
        public double ServerTime; // server time when this pose was accepted
        public int Seq;           // last accepted input sequence from the owning player (acts as an ack)

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Pose);
            serializer.SerializeValue(ref ServerTime);
            serializer.SerializeValue(ref Seq);
        }

        public bool Equals(HandPoseState o) => Pose == o.Pose && ServerTime == o.ServerTime && Seq == o.Seq;

        public static Vector2 Clamp(Vector2 pose) =>
            new Vector2(Mathf.Clamp(pose.x, -1f, 1f), Mathf.Clamp(pose.y, -1f, 1f));
    }

    /// Decides when the local player sends its hand pose: rate-limited, only on change,
    /// and re-sent if the server has not confirmed it (unreliable delivery may drop packets).
    public sealed class HandPoseSender
    {
        readonly HandControlConfig config;
        Vector2 lastSent;
        double lastSendTime = double.NegativeInfinity;
        bool hasSent;

        public HandPoseSender(HandControlConfig config) { this.config = config; }

        public int LastSentSeq { get; private set; }

        public void Reset()
        {
            hasSent = false;
            lastSendTime = double.NegativeInfinity;
            LastSentSeq = 0;
        }

        /// Returns true and the sequence to use when a message should go out now.
        public bool ShouldSend(Vector2 pose, double now, int ackedSeq, out int seq)
        {
            seq = 0;
            bool changed = !hasSent || (pose - lastSent).sqrMagnitude > config.SendThreshold * config.SendThreshold;
            bool rateOk = now - lastSendTime >= 1.0 / config.SendRate;
            bool unconfirmed = hasSent && ackedSeq < LastSentSeq && now - lastSendTime >= config.ResendAfter;
            if (!(changed && rateOk) && !unconfirmed) return false;

            hasSent = true;
            lastSent = pose;
            lastSendTime = now;
            seq = ++LastSentSeq;
            return true;
        }
    }

    /// Snapshot interpolation of a remote hand: samples stamped with server time, drawn a fixed delay
    /// in the past. No extrapolation: past the newest sample the hand holds still.
    public sealed class PoseInterpolator
    {
        const int Capacity = 32;
        readonly List<(double time, Vector2 pose)> samples = new List<(double, Vector2)>(Capacity);
        readonly double holdGap;

        /// holdGap: a pause longer than this between samples means the hand stood still,
        /// so the old pose is held until just before the new sample instead of blending over the pause.
        public PoseInterpolator(double holdGap) { this.holdGap = holdGap; }

        public int Count => samples.Count;

        public void Clear() => samples.Clear();

        public void Add(double time, Vector2 pose)
        {
            if (samples.Count > 0)
            {
                var last = samples[samples.Count - 1];
                if (time - last.time > holdGap) Insert(time - holdGap, last.pose);
            }
            Insert(time, pose);
        }

        void Insert(double time, Vector2 pose)
        {
            // Keep samples ordered; a late older sample is inserted, an equal time replaces.
            int i = samples.Count;
            while (i > 0 && samples[i - 1].time > time) i--;
            if (i > 0 && samples[i - 1].time == time) samples[i - 1] = (time, pose);
            else samples.Insert(i, (time, pose));
            if (samples.Count > Capacity) samples.RemoveAt(0);
        }

        public Vector2 Sample(double renderTime, Vector2 fallback)
        {
            if (samples.Count == 0) return fallback;
            if (renderTime <= samples[0].time) return samples[0].pose;
            for (int i = 1; i < samples.Count; i++)
            {
                var (t1, p1) = samples[i];
                if (renderTime > t1) continue;
                var (t0, p0) = samples[i - 1];
                float k = (float)((renderTime - t0) / (t1 - t0));
                return Vector2.Lerp(p0, p1, k);
            }
            return samples[samples.Count - 1].pose;
        }
    }
}
