using System.Collections.Generic;
using UnityEngine;

namespace Bonedead
{
    /// A checkpoint: a box (its BoxCollider, a trigger - set the size there or scale the object). When the chimera
    /// walks into a checkpoint it has never touched, that one becomes the current checkpoint; going back into
    /// an older one changes nothing. After death the chimera respawns on the floor under the box's centre,
    /// facing the object's forward (blue arrow in the Scene view). Drop Assets/Bonedead/Checkpoint.prefab
    /// into the scene to add one. The server checks it (ChimeraHealth); it needs no networking itself.
    [RequireComponent(typeof(BoxCollider))]
    public class Checkpoint : MonoBehaviour
    {
        public static readonly List<Checkpoint> All = new List<Checkpoint>();

        BoxCollider box;
        BoxCollider Box => box != null ? box : box = GetComponent<BoxCollider>();

        void Awake()
        {
            Box.isTrigger = true;
            gameObject.layer = 2; // Ignore Raycast: never blocks sight lines, swords or fireballs
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public Vector3 Center => transform.TransformPoint(Box.center);
        public float Yaw => transform.eulerAngles.y;

        /// Is a world point inside the box (rotation and scale included)?
        public bool Contains(Vector3 world) => BoxContains(Box, world);

        public static bool BoxContains(BoxCollider box, Vector3 world)
        {
            Vector3 local = box.transform.InverseTransformPoint(world) - box.center, half = box.size * 0.5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z;
        }

        /// The floor under the box's centre (the centre itself if there is none), skipping `ignore` (the body).
        public Vector3 SpawnPosition(Collider ignore)
        {
            Vector3 from = Center, best = from;
            float nearest = float.PositiveInfinity;
            foreach (var hit in Physics.RaycastAll(from, Vector3.down, 50f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (hit.collider != ignore && hit.distance < nearest) { nearest = hit.distance; best = hit.point + Vector3.up * 0.05f; }
            return best;
        }

        /// The rule: only a checkpoint never touched before takes over. Returns true if `touched` became current.
        public static bool Reach(ref Checkpoint current, HashSet<Checkpoint> visited, Checkpoint touched)
        {
            if (touched == null || !visited.Add(touched)) return false;
            current = touched;
            return true;
        }

        /// Test aid (server): "-checkpointAt 0,0;0,4" adds 4 x 3 x 4 m checkpoints x m right, z m ahead of the player spawn.
        public static void CreateFromArgs()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-checkpointAt");
            var spawn = SessionController.Instance != null ? SessionController.Instance.SpawnPoint : null;
            if (i < 0 || i + 1 >= args.Length || spawn == null) return;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var pair in args[i + 1].Split(';'))
            {
                var xz = pair.Split(',');
                if (xz.Length != 2 || !float.TryParse(xz[0], System.Globalization.NumberStyles.Float, inv, out float x)
                                   || !float.TryParse(xz[1], System.Globalization.NumberStyles.Float, inv, out float z)) continue;
                var go = new GameObject($"TestCheckpoint {pair}");
                go.transform.SetPositionAndRotation(spawn.position + spawn.rotation * new Vector3(x, 0f, z), spawn.rotation);
                var collider = go.AddComponent<BoxCollider>();
                collider.size = new Vector3(4f, 3f, 4f);
                collider.center = new Vector3(0f, 1.5f, 0f);
                go.AddComponent<Checkpoint>();
            }
        }

        void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.12f);
            Gizmos.DrawCube(Box.center, Box.size);
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.9f);
            Gizmos.DrawWireCube(Box.center, Box.size);
            Gizmos.matrix = Matrix4x4.identity;
            Vector3 c = Center, forward = transform.forward;
            Gizmos.DrawWireSphere(c, 0.25f);
            Gizmos.color = Color.cyan; // where the respawned chimera will look
            Gizmos.DrawLine(c, c + forward * 1.5f);
            Gizmos.DrawLine(c + forward * 1.5f, c + forward * 1.1f + transform.right * 0.3f);
            Gizmos.DrawLine(c + forward * 1.5f, c + forward * 1.1f - transform.right * 0.3f);
        }
    }
}
