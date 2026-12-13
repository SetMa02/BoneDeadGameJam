using System.Collections.Generic;
using UnityEngine;

namespace Bonedead
{
    /// A death box under a hole in the floor: the chimera dies the moment its middle enters it (shields do not
    /// help) and respawns at its checkpoint as after any death. Drop Assets/Bonedead/KillZone.prefab under the
    /// hole and size it with its BoxCollider (Size, Center) or the object's scale; the red box in the Scene view
    /// shows it. Put it low enough that the fall is seen first. The server checks it (ChimeraHealth).
    [RequireComponent(typeof(BoxCollider))]
    public class KillZone : MonoBehaviour
    {
        public static readonly List<KillZone> All = new List<KillZone>();

        BoxCollider box;
        BoxCollider Box => box != null ? box : box = GetComponent<BoxCollider>();

        void Awake()
        {
            Box.isTrigger = true;
            gameObject.layer = 2; // Ignore Raycast: never blocks sight lines, swords or fireballs
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// The kill zone a world point is in, if any.
        public static KillZone Touched(Vector3 world)
        {
            foreach (var zone in All)
                if (Checkpoint.BoxContains(zone.Box, world)) return zone;
            return null;
        }

        /// Test aid (server): "-killZoneAt 0,0" adds a 4 x 3 x 4 m kill zone x m right, z m ahead of the player spawn.
        public static void CreateFromArgs()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-killZoneAt");
            var spawn = SessionController.Instance != null ? SessionController.Instance.SpawnPoint : null;
            if (i < 0 || i + 1 >= args.Length || spawn == null) return;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var xz = args[i + 1].Split(',');
            if (xz.Length != 2 || !float.TryParse(xz[0], System.Globalization.NumberStyles.Float, inv, out float x)
                               || !float.TryParse(xz[1], System.Globalization.NumberStyles.Float, inv, out float z)) return;
            var go = new GameObject($"TestKillZone {args[i + 1]}");
            go.transform.SetPositionAndRotation(spawn.position + spawn.rotation * new Vector3(x, 0f, z), spawn.rotation);
            var collider = go.AddComponent<BoxCollider>();
            collider.size = new Vector3(4f, 3f, 4f);
            collider.center = new Vector3(0f, 1.5f, 0f);
            go.AddComponent<KillZone>();
        }

        void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.15f, 0.1f, 0.15f);
            Gizmos.DrawCube(Box.center, Box.size);
            Gizmos.color = new Color(1f, 0.15f, 0.1f, 0.9f);
            Gizmos.DrawWireCube(Box.center, Box.size);
        }
    }
}
