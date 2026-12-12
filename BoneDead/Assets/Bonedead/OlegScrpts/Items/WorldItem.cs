using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// An item lying in the world (spawned by the server). Shows the item's icon as a floating billboard.
    /// Picking up despawns it; dropping spawns a new one carrying the same instance id.
    public class WorldItem : NetworkBehaviour
    {
        public static readonly List<WorldItem> All = new List<WorldItem>();

        [SerializeField] InventoryConfig config;
        [SerializeField] SpriteRenderer icon;

        public readonly NetworkVariable<ItemInstance> Item = new NetworkVariable<ItemInstance>();

        public ItemDefinition Definition => config.Find(Item.Value.Def);
        public string DisplayName => Definition != null ? Definition.DisplayName : "Item";

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            Item.OnValueChanged += OnItemChanged;
            OnItemChanged(default, Item.Value);
        }

        public override void OnNetworkDespawn()
        {
            Item.OnValueChanged -= OnItemChanged;
            All.Remove(this);
        }

        void OnItemChanged(ItemInstance _, ItemInstance now)
        {
            var def = config.Find(now.Def);
            icon.sprite = def != null ? def.Icon : null;
            if (icon.sprite != null) icon.transform.localScale = Vector3.one * (0.7f / icon.sprite.bounds.size.y); // ~0.7 m tall
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) icon.transform.rotation = Quaternion.LookRotation(icon.transform.position - cam.transform.position);
            icon.transform.localPosition = new Vector3(0f, Mathf.Sin(Time.time * 2f + Item.Value.Id) * 0.05f, 0f);
        }
    }
}
