using Unity.Netcode;
using UnityEngine;

namespace Bonedead
{
    /// Spellbook side of the hands: which spell each book hand has selected (RMB), casting it (LMB),
    /// paying mana and firing the effect. All decided on the server; the selection is synced for the HUD
    /// and the book's tint.
    public partial class InventoryNetwork
    {
        [SerializeField] Fireball fireballPrefab;
        [Tooltip("Where a fireball starts, relative to the view: x toward the casting hand, y up, z ahead.")]
        [SerializeField] Vector3 fireballOffset = new Vector3(0.25f, -0.25f, 0.6f);
        [Tooltip("Fireballs fly toward the centre of the view at this distance.")]
        [SerializeField] float fireballAimDistance = 20f;

        public readonly NetworkVariable<byte> LeftSpell = new NetworkVariable<byte>();
        public readonly NetworkVariable<byte> RightSpell = new NetworkVariable<byte>();

        /// The spells of the book in this hand (null: no book).
        public SpellConfig[] BookSpells(Side side)
        {
            var def = HandDef(side);
            return def != null && def.Kind == ItemKind.Spellbook && def.Behaviour != null && def.Behaviour.Spells.Length > 0 ? def.Behaviour.Spells : null;
        }

        public int SelectedSpellIndex(Side side)
        {
            var spells = BookSpells(side);
            return spells == null ? -1 : (side == Side.Left ? LeftSpell.Value : RightSpell.Value) % spells.Length;
        }

        public SpellConfig SelectedSpell(Side side)
        {
            int i = SelectedSpellIndex(side);
            return i < 0 ? null : BookSpells(side)[i];
        }

        public void RequestSelectSpell(int index) => SelectSpellRpc((byte)Mathf.Clamp(index, 0, 255));
        public void RequestCast() => CastRpc();

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void SelectSpellRpc(byte index, RpcParams p = default)
        {
            var side = Sender(p);
            var spells = BookSpells(side);
            if (Gate(side) != null || spells == null || index >= spells.Length) return;
            (side == Side.Left ? LeftSpell : RightSpell).Value = index;
            Debug.Log($"[Bonedead] {side} book: {spells[index].DisplayName} selected");
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void CastRpc(RpcParams p = default)
        {
            var side = Sender(p);
            var hand = Machine(side);
            var spell = SelectedSpell(side);
            var health = ChimeraHealth.Instance;
            string error = Gate(side) ?? (spell == null ? "No spellbook in this hand" : !hand.IsIdle ? "Hand is busy" : null);
            // Checked before paying, so a refused cast never costs mana.
            if (error == null && (health == null || !health.TrySpendMana(spell.ManaCost)))
                error = $"Not enough mana for {spell.DisplayName} ({spell.ManaCost:0})";
            if (error == null) error = hand.TryCast(body.ServerNow, spell);
            Finish(p, error, error == null ? $"{side} casts {spell.DisplayName} (-{spell.ManaCost:0} mana, {health.Mana.Value:0} left)" : null);
        }

        // Server, once when a cast's windup ends.
        void CastSpell(HandActionMachine hand, Side side)
        {
            var spell = hand.Spell;
            var health = ChimeraHealth.Instance;
            var cue = spell.Kind == SpellKind.Fireball ? FeelCue.FireballCast : spell.Kind == SpellKind.Heal ? FeelCue.HealCast : FeelCue.BarrierCast;
            FeelNetwork.Send(cue, body.Head.position, side, (float)spell.Kind);
            switch (spell.Kind)
            {
                case SpellKind.Fireball: LaunchFireball(spell, side); break;
                case SpellKind.ArcaneBarrier: health?.RaiseBarrier(spell.BarrierAmount, spell.BarrierDuration); break;
                case SpellKind.Heal: Debug.Log($"[Bonedead] {side} Heal channel: +{spell.HealAmount:0} HP over {spell.HealDuration:0.#} s from HP {health?.Health.Value:0}"); break;
            }
        }

        void LaunchFireball(SpellConfig spell, Side side)
        {
            Vector3 head = body.Head.position;
            var view = Quaternion.Euler(0f, body.Head.eulerAngles.y, 0f);
            var offset = new Vector3(fireballOffset.x * (side == Side.Left ? -1f : 1f), fireballOffset.y, fireballOffset.z);
            Vector3 origin = head + view * offset;
            // Never start on the far side of a wall the chimera stands against.
            if (Physics.Linecast(head, origin, config.ObstacleLayers, QueryTriggerInteraction.Ignore)) origin = head;
            Vector3 aim = head + view * Vector3.forward * fireballAimDistance;
            var ball = Instantiate(fireballPrefab, origin, Quaternion.identity);
            ball.Launch(spell, aim - origin, bodyCollider, config.ObstacleLayers, $"{side} fireball");
            ball.NetworkObject.Spawn(true);
        }

        // Heal pours in while the hand channels; HP damage breaks it (the mana stays spent).
        void TickChannel(HandActionMachine hand, Side side, float dt)
        {
            var spell = hand.Spell;
            var health = ChimeraHealth.Instance;
            if (hand.State != HandAction.Strike || spell == null || spell.Kind != SpellKind.Heal || health == null) return;
            if (spell.HealInterruptedByDamage && health.LastHealthDamageTime >= hand.StrikeStart)
            {
                hand.Interrupt(body.ServerNow);
                Debug.Log($"[Bonedead] {side} Heal interrupted by damage at HP {health.Health.Value:0}");
                return;
            }
            health.Heal(spell.HealAmount / Mathf.Max(0.01f, spell.HealDuration) * dt, false);
        }
    }
}
