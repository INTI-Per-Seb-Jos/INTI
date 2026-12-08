using System.Collections;
using System.Collections.Generic;
using FishNet.Object;
using INTI.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace INTI.Player
{
    /// <summary>
    /// Ataque básico de prueba (Sprint 2): clic izquierdo = golpe con espada placeholder.
    /// El dueño pide el golpe, el servidor decide a quién le pega y aplica el daño,
    /// y todos ven la animación del golpe.
    /// </summary>
    public class PlayerAttack : NetworkBehaviour
    {
        [SerializeField] private float damage = 20f;
        [SerializeField] private float range = 1.6f;
        [SerializeField] private float radius = 0.9f;
        [SerializeField] private float cooldown = 0.5f;

        private float _nextAttackTime;
        private float _serverNextAttackTime;
        private Transform _weaponPivot;
        private Coroutine _swing;
        private readonly Collider[] _hits = new Collider[16];

        private void Awake()
        {
            BuildPlaceholderWeapon();
        }

        private void Update()
        {
            if (!base.IsOwner) return;

            Mouse mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
            if (Time.time < _nextAttackTime) return;

            _nextAttackTime = Time.time + cooldown;
            PlaySwing(); // respuesta inmediata para el que ataca
            ServerAttack();
        }

        [ServerRpc]
        private void ServerAttack()
        {
            // Validación básica en el servidor
            if (Time.time < _serverNextAttackTime) return;
            _serverNextAttackTime = Time.time + cooldown * 0.9f;

            Vector3 center = transform.position + Vector3.up + transform.forward * range;
            int count = Physics.OverlapSphereNonAlloc(center, radius, _hits, ~0, QueryTriggerInteraction.Ignore);

            var alreadyHit = new HashSet<Health>();
            for (int i = 0; i < count; i++)
            {
                Health h = _hits[i].GetComponentInParent<Health>();
                if (h == null || alreadyHit.Contains(h)) continue;
                if (h.transform.root == transform.root) continue; // no golpearse a uno mismo
                alreadyHit.Add(h);
                h.TakeDamage(damage);
            }

            ObserversSwing();
        }

        [ObserversRpc(ExcludeOwner = true)]
        private void ObserversSwing()
        {
            PlaySwing();
        }

        // ---------- Visual placeholder ----------

        private void PlaySwing()
        {
            if (_weaponPivot == null) return;
            if (_swing != null) StopCoroutine(_swing);
            _swing = StartCoroutine(Swing());
        }

        private IEnumerator Swing()
        {
            const float duration = 0.2f;
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float angle = Mathf.Lerp(-70f, 70f, t / duration);
                _weaponPivot.localRotation = Quaternion.Euler(0f, angle, 0f);
                yield return null;
            }
            _weaponPivot.localRotation = Quaternion.Euler(0f, -70f, 0f);
        }

        private void BuildPlaceholderWeapon()
        {
            _weaponPivot = new GameObject("WeaponPivot").transform;
            _weaponPivot.SetParent(transform, false);
            _weaponPivot.localPosition = new Vector3(0f, 1.1f, 0f);
            _weaponPivot.localRotation = Quaternion.Euler(0f, -70f, 0f);

            var blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
            blade.name = "EspadaPlaceholder";
            Destroy(blade.GetComponent<Collider>());
            blade.transform.SetParent(_weaponPivot, false);
            blade.transform.localPosition = new Vector3(0f, 0f, 0.9f);
            blade.transform.localScale = new Vector3(0.08f, 0.08f, 1.2f);
            blade.GetComponent<Renderer>().material.color = new Color(0.75f, 0.75f, 0.8f);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position + Vector3.up + transform.forward * range, radius);
        }
    }
}
