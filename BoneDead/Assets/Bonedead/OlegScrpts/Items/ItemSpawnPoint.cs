using UnityEngine;

namespace Bonedead
{
    /// Scene marker: at every session start the server spawns a fresh instance of Item here.
    /// Move it in the scene, or change Item in the Inspector.
    public class ItemSpawnPoint : MonoBehaviour
    {
        public ItemDefinition Item;

        void OnDrawGizmos()
        {
            Gizmos.color = Item != null && Item.Kind == ItemKind.Shield ? Color.cyan : Color.yellow;
            Gizmos.DrawWireCube(transform.position, Vector3.one * 0.4f);
        }
    }
}
