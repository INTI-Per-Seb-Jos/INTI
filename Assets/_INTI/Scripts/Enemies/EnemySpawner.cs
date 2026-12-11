using System.Collections;
using FishNet.Object;
using INTI.Combat;
using UnityEngine;

namespace INTI.Enemies
{
    /// <summary>
    /// Sprint 6: aparece enemigos en este punto cuando arranca el servidor y los repone
    /// unos segundos después de que mueren. Sirve para probar el combate una y otra vez.
    /// Necesita un NetworkObject en el mismo objeto (es un objeto de escena).
    /// </summary>
    public class EnemySpawner : NetworkBehaviour
    {
        [Tooltip("Prefab del enemigo (con NetworkObject).")]
        [SerializeField] private NetworkObject enemyPrefab;
        [SerializeField] private int count = 1;
        [SerializeField] private float spreadRadius = 3f;
        [SerializeField] private float respawnDelay = 8f;

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (enemyPrefab == null)
            {
                Debug.LogError("[EnemySpawner] Falta asignar el prefab del enemigo.", this);
                return;
            }
            for (int i = 0; i < count; i++) SpawnOne();
        }

        private void SpawnOne()
        {
            Vector2 r = Random.insideUnitCircle * spreadRadius;
            Vector3 pos = transform.position + new Vector3(r.x, 0f, r.y);
            Quaternion rot = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

            NetworkObject enemy = Instantiate(enemyPrefab, pos, rot);
            base.ServerManager.Spawn(enemy);

            Health h = enemy.GetComponent<Health>();
            if (h != null) h.Died += () => StartCoroutine(RespawnLater());
        }

        private IEnumerator RespawnLater()
        {
            yield return new WaitForSeconds(respawnDelay);
            if (base.IsServerInitialized) SpawnOne();
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.4f, 0.1f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, spreadRadius);
        }
    }
}
