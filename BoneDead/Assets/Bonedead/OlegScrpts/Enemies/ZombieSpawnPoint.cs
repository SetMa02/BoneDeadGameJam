using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// Scene marker: every session the server spawns a fresh zombie here (and removes the rest when the session ends).
    public class ZombieSpawnPoint : MonoBehaviour
    {
        public ZombieAI Prefab;

        public static void SpawnAll()
        {
            ZombieAI prefab = null;
            foreach (var point in FindObjectsByType<ZombieSpawnPoint>())
                if (point.Prefab != null)
                {
                    prefab = point.Prefab;
                    Instantiate(prefab, point.transform.position, point.transform.rotation).NetworkObject.Spawn(true);
                }
            // Test aid: "-zombieAt 0,3.5" adds a zombie at x,z (on the floor) for scripted fights.
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-zombieAt");
            if (prefab == null || i < 0 || i + 1 >= args.Length) return;
            var xz = args[i + 1].Split(',');
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (xz.Length == 2 && float.TryParse(xz[0], System.Globalization.NumberStyles.Float, inv, out float x)
                               && float.TryParse(xz[1], System.Globalization.NumberStyles.Float, inv, out float z))
                Instantiate(prefab, new Vector3(x, 0.05f, z), Quaternion.identity).NetworkObject.Spawn(true);
        }

        public static void DespawnAll()
        {
            foreach (var zombie in new List<ZombieAI>(ZombieAI.All))
                if (zombie.IsSpawned) zombie.NetworkObject.Despawn(true);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.9f, new Vector3(0.6f, 1.8f, 0.6f));
        }
    }
}
