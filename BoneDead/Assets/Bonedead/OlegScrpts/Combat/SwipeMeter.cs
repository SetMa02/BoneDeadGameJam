using System.Collections.Generic;
using UnityEngine;

namespace Bonedead
{
    /// Measures a hand swing from timestamped poses: how far it got from where it started (a wiggle in
    /// place does not add up) and the peak speed over a fixed
    /// time window (pose units per second). The window, not the frame, sets the scale, so the result is
    /// the same at 30 or 300 FPS and one mouse spike cannot fake a fast swing.
    public sealed class SwipeMeter
    {
        const int Capacity = 256;
        readonly List<(double time, Vector2 pose)> samples = new List<(double, Vector2)>(Capacity);
        Vector2 start;

        public float Distance { get; private set; }
        public float PeakSpeed { get; private set; }

        public void Reset()
        {
            samples.Clear();
            Distance = 0f;
            PeakSpeed = 0f;
        }

        public void Add(double time, Vector2 pose, float window)
        {
            if (samples.Count > 0 && time <= samples[samples.Count - 1].time) return;
            if (samples.Count == 0) start = pose;
            Distance = Mathf.Max(Distance, (pose - start).magnitude);
            if (samples.Count == Capacity) samples.RemoveAt(0);
            samples.Add((time, pose));
            if (time - samples[0].time >= window)
                PeakSpeed = Mathf.Max(PeakSpeed, (pose - PoseAt(time - window)).magnitude / window);
        }

        /// Peak windowed speed among the samples newer than `since` (server-side check of a claimed swing).
        public float PeakSince(double since, float window)
        {
            float peak = 0f;
            for (int i = samples.Count - 1; i >= 0 && samples[i].time >= since; i--)
                if (samples[i].time - samples[0].time >= window)
                    peak = Mathf.Max(peak, (samples[i].pose - PoseAt(samples[i].time - window)).magnitude / window);
            return peak;
        }

        Vector2 PoseAt(double time)
        {
            for (int i = samples.Count - 1; i > 0; i--)
            {
                var (t0, p0) = samples[i - 1];
                if (t0 > time) continue;
                var (t1, p1) = samples[i];
                return Vector2.Lerp(p0, p1, (float)((time - t0) / (t1 - t0)));
            }
            return samples[0].pose;
        }
    }
}
