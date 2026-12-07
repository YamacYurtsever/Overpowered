using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Riding Marx's tracks, for every agent. Stepping onto the end of a line from off the tracks puts a cart under you
    /// and carries you along the line to another end; at a junction it turns toward your cursor. A hit (or a pull or
    /// push) knocks you off, and so does a gap in the line, or anything that blocks the cart (a player, a wall, a
    /// mountain) for a moment. Riders cannot use abilities.
    /// Movement is owner-authoritative, so the rider's own machine runs the ride; everyone else only knows they ride.
    /// </summary>
    public class CartRider : NetworkBehaviour
    {
        [SerializeField] private Sprite cartSprite;
        [SerializeField] private float speed = 12f;

        private readonly NetworkVariable<bool> riding = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        private Health health;
        private StatusEffects status;
        private PlayerController move;
        private PlayerAim aim;
        private Rigidbody2D rb;
        private ScubaDive dive;
        private BubbleDash dash;
        private Displacement displacement;
        private SpriteRenderer cart;
        private float nextRoll;

        // the owner's ride
        private Vector2Int at, next;
        private bool lastWasTrack, frozeMove;
        private Vector2Int lastCell = new Vector2Int(int.MinValue, int.MinValue);
        private Vector2 sentTo;   // where the last step asked the body to go
        private float blockedFor; // how long the body has been falling short of it
        private const float BlockedDrop = 0.12f;
        private readonly List<Vector2Int> options = new List<Vector2Int>();

        public bool Riding => riding.Value;
        public float Speed => speed;

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            move = GetComponent<PlayerController>();
            aim = GetComponent<PlayerAim>();
            rb = GetComponent<Rigidbody2D>();
            dive = GetComponent<ScubaDive>();
            dash = GetComponent<BubbleDash>();
            displacement = GetComponent<Displacement>();
        }

        public override void OnNetworkSpawn()
        {
            health.Damaged += OnDamaged;
            if (cart == null && cartSprite != null)
            {
                var go = new GameObject("Cart", typeof(SpriteRenderer));
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(0f, -0.22f, 0f);
                cart = go.GetComponent<SpriteRenderer>();
                cart.sprite = cartSprite;
                cart.sortingOrder = 9; // under the body
                cart.enabled = false;
            }
        }

        public override void OnNetworkDespawn()
        {
            health.Damaged -= OnDamaged;
            if (status != null) status.Riding = false;
            if (frozeMove && move != null) move.Frozen = false;
            frozeMove = false;
        }

        private void OnDamaged(float damage, Vector2 dir) { if (IsOwner) KnockOff(); }

        /// <summary>Owner: off the cart, where they are.</summary>
        public void KnockOff() { if (IsOwner && riding.Value) Drop(); }

        private void Update()
        {
            if (!IsSpawned) return;
            bool on = riding.Value && !health.IsDead;
            if (status != null) status.Riding = on;
            if (cart != null && cart.enabled != on) cart.enabled = on;
            if (on && Time.time >= nextRoll)
            {
                nextRoll = Time.time + 0.34f;
                AudioManager.Play("cart", transform.position, IsOwner ? 0.45f : 0.3f, 1f, 0.08f);
            }
        }

        // ---------- the owner's ride ----------

        private bool CanBoard =>
            !health.IsDead && !MatchManager.Locked && (status == null || !status.IsStunned)
            && (dive == null || !dive.Diving) && (dash == null || !dash.Dashing)
            && (displacement == null || !displacement.Sliding) && (move == null || !move.Frozen);

        private void FixedUpdate()
        {
            if (!IsOwner || !IsSpawned) return;
            var world = TileWorld.Instance;
            if (world == null) return;

            if (!riding.Value)
            {
                var cell = TileWorld.CellOf(rb.position);
                bool isTrack = world.IsTrack(cell);
                // Board only at an end, stepping on from off the tracks (the middle of a line is plain ground).
                // It has to be a step into a new cell: a track laid under someone standing still does not carry them off.
                if (isTrack && !lastWasTrack && cell != lastCell && world.IsTrackEnd(cell) && CanBoard) Board(world, cell);
                lastWasTrack = isTrack;
                lastCell = cell;
                return;
            }

            if (health.IsDead || MatchManager.Locked || (status != null && status.IsStunned)) { Drop(); return; }
            Ride(world);
        }

        private void Board(TileWorld world, Vector2Int cell)
        {
            if (world.TrackNeighbours(cell, options) != 1) return;
            at = cell;
            next = options[0];
            riding.Value = true;
            if (move != null) { frozeMove = !move.Frozen; move.Frozen = true; }
            rb.linearVelocity = Vector2.zero;
            sentTo = rb.position;
            blockedFor = 0f;
            AudioManager.Play("tile_track", rb.position, 0.6f, 0.8f);
        }

        private void Ride(TileWorld world)
        {
            // Something in the way (a player, a dummy, a wall, a mountain) stops the body short of where the cart
            // sent it; if that lasts a moment, they get off rather than push against it forever
            if ((rb.position - sentTo).sqrMagnitude > 0.05f * 0.05f)
            {
                blockedFor += Time.fixedDeltaTime;
                if (blockedFor >= BlockedDrop) { Drop(); return; }
            }
            else blockedFor = 0f;

            float step = speed * Time.fixedDeltaTime;
            Vector2 pos = rb.position;
            for (int guard = 0; guard < 4 && step > 0f; guard++)
            {
                if (!world.IsTrack(next)) { Drop(); return; } // a gap: crushed, or blown up
                Vector2 target = TileWorld.CenterOf(next);
                float dist = Vector2.Distance(pos, target);
                if (dist > step) { pos = Vector2.MoveTowards(pos, target, step); step = 0f; break; }

                pos = target;
                step -= dist;
                // At the next cell: carry on, turn toward the cursor at a junction, or stop at an end
                Vector2Int came = at;
                at = next;
                world.TrackNeighbours(at, options);
                options.Remove(came);
                if (options.Count == 0) { rb.MovePosition(pos); Drop(); return; }
                next = options.Count == 1 ? options[0] : Toward(options, aim != null ? aim.AimDirection : Vector2.right);
            }
            rb.MovePosition(pos);
            sentTo = pos;
        }

        private Vector2Int Toward(List<Vector2Int> choices, Vector2 dir)
        {
            Vector2Int best = choices[0];
            float bestDot = float.MinValue;
            foreach (var c in choices)
            {
                Vector2 d = c - at;
                float dot = Vector2.Dot(d, dir);
                if (dot > bestDot) { bestDot = dot; best = c; }
            }
            return best;
        }

        private void Drop()
        {
            if (riding.Value) riding.Value = false;
            if (frozeMove && move != null) move.Frozen = false;
            frozeMove = false;
            rb.linearVelocity = Vector2.zero;
            lastWasTrack = true; // standing on the tracks now: stepping off and on again boards
        }
    }
}
