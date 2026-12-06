using System.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>Test-only: the server brings an entity back after dying. M4 replaces this for players.</summary>
    [RequireComponent(typeof(Health))]
    public class Respawner : MonoBehaviour
    {
        [SerializeField] private float delay = 1.5f;

        private Health health;
        private Vector3 home;

        private void Awake() => health = GetComponent<Health>();
        private void Start() => home = transform.position;

        private void OnEnable() => health.Died += OnDied;
        private void OnDisable() => health.Died -= OnDied;

        private void OnDied()
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;
            // In a real match players stay dead; only the lobby (practice) and dummies respawn
            bool isPlayer = GetComponent<NetPlayer>() != null;
            if (isPlayer && MatchManager.Instance != null && MatchManager.Instance.State != MatchState.Lobby) return;
            StartCoroutine(Respawn());
        }

        private IEnumerator Respawn()
        {
            yield return new WaitForSeconds(delay);
            var player = GetComponent<NetPlayer>();
            if (player != null) player.RespawnAtSpawnPoint(); // the owner moves its own player
            else transform.position = home;                   // server-owned things move directly
            health.ResetHealth();
        }
    }
}
