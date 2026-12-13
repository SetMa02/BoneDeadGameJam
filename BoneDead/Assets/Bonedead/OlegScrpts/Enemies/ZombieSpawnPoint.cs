using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// Scene marker: every session the server spawns a fresh enemy here - a zombie, a harpy (put those only
    /// in big rooms: it flies and dives from afar) or a witch (stands and shoots) - and removes them all when the session ends.
    public class ZombieSpawnPoint : MonoBehaviour
    {
        public Enemy Prefab;

        public static void SpawnAll()
        {
            ZombieAI zombie = null;
            HarpyAI harpy = null;
            WitchAI witch = null;
            foreach (var point in FindObjectsByType<ZombieSpawnPoint>())
                if (point.Prefab != null)
                {
                    if (point.Prefab is ZombieAI z) zombie = z;
                    if (point.Prefab is HarpyAI h) harpy = h;
                    if (point.Prefab is WitchAI w) witch = w;
                    Instantiate(point.Prefab, point.transform.position, point.transform.rotation).NetworkObject.Spawn(true);
                }
            // Test aids: "-zombieAt 0,3.5" / "-harpyAt 0,6" add one x m right, z m ahead of the player spawn point.
            SpawnAtArg("-zombieAt", zombie);
            SpawnAtArg("-harpyAt", harpy);
            SpawnAtArg("-witchAt", witch);
            SpawnAtArg("-bossAt", SessionController.Instance != null ? SessionController.Instance.BossPrefab : null);
        }

        static void SpawnAtArg(string flag, Enemy prefab)
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, flag);
            if (prefab == null || i < 0 || i + 1 >= args.Length) return;
            var xz = args[i + 1].Split(',');
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (xz.Length == 2 && float.TryParse(xz[0], System.Globalization.NumberStyles.Float, inv, out float x)
                               && float.TryParse(xz[1], System.Globalization.NumberStyles.Float, inv, out float z))
            {
                var spawn = SessionController.Instance != null ? SessionController.Instance.SpawnPoint : null;
                Vector3 at = spawn != null ? spawn.position + spawn.rotation * new Vector3(x, 0f, z) : new Vector3(x, 0f, z);
                Instantiate(prefab, at + Vector3.up * 0.05f, Quaternion.identity).NetworkObject.Spawn(true);
            }
        }

        public static void DespawnAll()
        {
            foreach (var enemy in new List<Enemy>(Enemy.All))
                if (enemy.IsSpawned) enemy.NetworkObject.Despawn(true);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.9f, new Vector3(0.6f, 1.8f, 0.6f));
        }
    }
}
