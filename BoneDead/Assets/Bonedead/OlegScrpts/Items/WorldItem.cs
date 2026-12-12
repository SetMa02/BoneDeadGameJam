using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// An item lying in the world (spawned by the server). A small physics sphere (simulated on the server,
    /// NetworkRigidbody keeps clients kinematic) with the item's icon floating above it as a billboard.
    /// Picking up despawns it; dropping spawns a new one carrying the same instance id.
    public class WorldItem : NetworkBehaviour
    {
        public static readonly List<WorldItem> All = new List<WorldItem>();

        [SerializeField] InventoryConfig config;
        [SerializeField] SpriteRenderer icon;
        [Tooltip("The item's physical size: drop spots are checked against this sphere.")]
        [SerializeField] SphereCollider shape;
        [SerializeField] Rigidbody body;
        [SerializeField] float iconHeight = 0.7f;
        [Tooltip("Icon centre above the sphere centre.")]
        [SerializeField] float iconLift = 0.45f;
        [SerializeField] float bobAmplitude = 0.05f;
        [SerializeField] float bobSpeed = 2f;

        public readonly NetworkVariable<ItemInstance> Item = new NetworkVariable<ItemInstance>();

        public ItemDefinition Definition => config.Find(Item.Value.Def);
        public string DisplayName => Definition != null ? Definition.DisplayName : "Item";
        public Collider Shape => shape;
        public Rigidbody Body => body;
        /// What players look at and reach for: the icon above the item (the sphere itself lies on the floor).
        public Vector3 AimPoint => transform.position + Vector3.up * iconLift;
        /// World radius of the physics sphere (prefab assets too, before spawning).
        public float Radius => shape.radius * Mathf.Abs(transform.lossyScale.x);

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
            if (icon.sprite != null) icon.transform.localScale = Vector3.one * (iconHeight / icon.sprite.bounds.size.y);
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) icon.transform.rotation = Quaternion.LookRotation(icon.transform.position - cam.transform.position);
            icon.transform.localPosition = Vector3.up * (iconLift + Mathf.Sin(Time.time * bobSpeed + Item.Value.Id) * bobAmplitude);
        }
    }
}
