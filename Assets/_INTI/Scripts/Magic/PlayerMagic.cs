using System.Collections;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using INTI.Combat;
using INTI.Enemies;
using INTI.Player;
using INTI.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace INTI.Magic
{
    /// <summary>
    /// Magia y fe (GDD 0.3): la magia es un estilo de combate cuerpo a cuerpo.
    ///
    ///  - 4 escuelas: Fe católica, Illapa, Mama Quilla e Inti. Para usar una escuela necesitas
    ///    su amuleto en el inventario.
    ///  - Set de magias: 1 definitivo + 2 ranuras libres (activas o pasivas de cualquier escuela).
    ///    Solo se cambia en un lugar sagrado (por ahora: rezando en tu cama).
    ///  - Z / X: activas de las ranuras 1 y 2.  V: definitivo (cuando la carga está llena).
    ///  - Las activas gastan Fe (se recupera sola). El definitivo se carga peleando.
    ///  - Usar una escuela sube tu afinidad con su lado (los finales la comprueban).
    ///
    /// Red: el dueño decide (Fe, tiempos) y avisa; el servidor valida y aplica daño, curas y efectos.
    /// </summary>
    public class PlayerMagic : NetworkBehaviour, IDamageInterceptor
    {
        [Header("Fe")]
        [SerializeField] private float maxFaith = 100f;
        [SerializeField] private float faithRegen = 6f;

        [Header("Carga del definitivo")]
        [SerializeField] private float chargePerHitDealt = 4f;
        [SerializeField] private float chargePerDamageTaken = 0.6f;

        // ---------- Sincronizado
        private readonly SyncVar<byte> _ultimate = new SyncVar<byte>(SpellDatabase.None);   // id del definitivo
        private readonly SyncVar<byte> _slot1 = new SyncVar<byte>(SpellDatabase.None);
        private readonly SyncVar<byte> _slot2 = new SyncVar<byte>(SpellDatabase.None);
        private readonly SyncVar<float> _charge = new SyncVar<float>(0f);                     // 0..100
        private readonly SyncVar<bool> _stealth = new SyncVar<bool>(false);
        private readonly SyncVar<int> _affFe = new SyncVar<int>(0);
        private readonly SyncVar<int> _affIllapa = new SyncVar<int>(0);
        private readonly SyncVar<int> _affQuilla = new SyncVar<int>(0);
        private readonly SyncVar<int> _affInti = new SyncVar<int>(0);

        // ---------- Dueño
        private float _faith;
        private readonly float[] _cooldownUntil = new float[2];
        private PlayerMovement _movement;
        private PlayerInventory _inventory;
        private PlayerStamina _stamina;
        private PlayerBuilder _builder;
        private Coroutine _staminaBoost;

        // ---------- Servidor
        private enum BuffType { DamageMult, DamageTaken, Lifesteal, StaticCharge, NextHitDouble }
        private class Buff { public BuffType Type; public float Value; public float Until; }
        private readonly List<Buff> _buffs = new List<Buff>();
        private readonly Dictionary<byte, float> _serverCooldown = new Dictionary<byte, float>();
        private float _sanctuaryUntil;
        private Health _health;
        private PlayerDefense _defense;
        private readonly Collider[] _overlap = new Collider[48];
        private CharacterAnimation _anim;
        private bool _stealthShown;
        private MaterialPropertyBlock _mpb;

        public float Faith => _faith;
        public float MaxFaith => maxFaith;
        public float Charge => _charge.Value;
        public bool IsStealthed => _stealth.Value;
        public byte Ultimate => _ultimate.Value;
        public byte Slot1 => _slot1.Value;
        public byte Slot2 => _slot2.Value;
        public float CooldownLeft(int slot) => Mathf.Max(0f, _cooldownUntil[slot] - Time.time);

        public int Affinity(School s)
        {
            switch (s)
            {
                case School.FeCatolica: return _affFe.Value;
                case School.Illapa: return _affIllapa.Value;
                case School.MamaQuilla: return _affQuilla.Value;
                default: return _affInti.Value;
            }
        }

        private void Awake()
        {
            _movement = GetComponent<PlayerMovement>();
            _inventory = GetComponent<PlayerInventory>();
            _stamina = GetComponent<PlayerStamina>();
            _builder = GetComponent<PlayerBuilder>();
            _health = GetComponent<Health>();
            _defense = GetComponent<PlayerDefense>();
            _anim = GetComponent<CharacterAnimation>();
            _faith = maxFaith;
        }

        public bool HasAmulet(School s) => _inventory != null && _inventory.Has(SpellDatabase.AmuletOf(s), 1);

        private bool IsEquipped(byte spellId) => _slot1.Value == spellId || _slot2.Value == spellId;

        // ================================================================== Dueño: entrada

        private void Update()
        {
            // Sigilo visible para todos (más oscuro), en la cápsula o en el avatar
            if (_stealth.Value != _stealthShown)
            {
                _stealthShown = _stealth.Value;
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                foreach (Renderer r in GetComponentsInChildren<Renderer>())
                {
                    if (_stealthShown)
                    {
                        _mpb.Clear();
                        _mpb.SetColor("_BaseColor", new Color(0.12f, 0.1f, 0.22f));
                        _mpb.SetColor("_Color", new Color(0.12f, 0.1f, 0.22f));
                        r.SetPropertyBlock(_mpb);
                    }
                    else r.SetPropertyBlock(null);
                }
            }

            if (base.IsServerInitialized) _buffs.RemoveAll(b => Time.time > b.Until);
            if (!base.IsOwner) return;

            _faith = Mathf.Min(maxFaith, _faith + faithRegen * Time.deltaTime);

            // Pasiva de Fe católica: más estamina máxima
            if (_stamina != null) _stamina.MagicMaxBonus = IsEquipped(3) ? 20f : 0f;

            Keyboard kb = Keyboard.current;
            if (kb == null || GameUI.MenuOpen || (_builder != null && _builder.IsBuilding)) return;
            if (Cursor.lockState != CursorLockMode.Locked) return;

            if (kb.zKey.wasPressedThisFrame) TryCastSlot(0);
            if (kb.xKey.wasPressedThisFrame) TryCastSlot(1);
            if (kb.vKey.wasPressedThisFrame) TryCastUltimate();
        }

        private void TryCastSlot(int slot)
        {
            byte id = slot == 0 ? _slot1.Value : _slot2.Value;
            SpellDef def = SpellDatabase.Get(id);
            if (def == null || def.Kind != SpellKind.Activa) return;
            if (!HasAmulet(def.School)) { _inventory?.LocalNotify($"Necesitas el amuleto: {SpellDatabase.SchoolName(def.School)}"); return; }
            if (Time.time < _cooldownUntil[slot]) return;
            if (_faith < def.FaithCost) { _inventory?.LocalNotify("No tienes suficiente Fe"); return; }

            _faith -= def.FaithCost;
            _cooldownUntil[slot] = Time.time + def.Cooldown;
            OwnerLocalEffect(def);
            _anim?.PlayAction("Cast", 0.6f);
            ServerCast(id, CameraYaw());
        }

        private void TryCastUltimate()
        {
            SpellDef def = SpellDatabase.Get(_ultimate.Value);
            if (def == null) return;
            if (!HasAmulet(def.School)) { _inventory?.LocalNotify($"Necesitas el amuleto: {SpellDatabase.SchoolName(def.School)}"); return; }
            if (_charge.Value < 100f) { _inventory?.LocalNotify("El definitivo aún no está cargado"); return; }
            _anim?.PlayAction("CastUlt", 1.1f);
            ServerCast(def.Id, CameraYaw());
        }

        private float CameraYaw() => _movement != null ? _movement.CameraYaw : transform.eulerAngles.y;

        /// <summary>Lo que el dueño hace al instante (movimiento), sin esperar al servidor.</summary>
        private void OwnerLocalEffect(SpellDef def)
        {
            if (def.Id == 10) StartCoroutine(Dash(Quaternion.Euler(0f, CameraYaw(), 0f) * Vector3.forward, 7f, 0.25f));
        }

        private IEnumerator Dash(Vector3 dir, float distance, float duration)
        {
            if (_movement == null) yield break;
            transform.rotation = Quaternion.LookRotation(dir);
            _movement.InputLocked = true;
            _movement.ExternalVelocity = dir * (distance / duration);
            yield return new WaitForSeconds(duration);
            _movement.ExternalVelocity = Vector3.zero;
            _movement.InputLocked = false;
        }

        // ================================================================== Servidor: lanzar

        [ServerRpc]
        private void ServerCast(byte spellId, float yaw)
        {
            SpellDef def = SpellDatabase.Get(spellId);
            if (def == null || _health == null || _health.IsDead) return;
            if (!HasAmulet(def.School)) return;

            if (def.Kind == SpellKind.Definitivo)
            {
                if (_ultimate.Value != spellId || _charge.Value < 100f) return;
                _charge.Value = 0f;
            }
            else
            {
                if (!IsEquipped(spellId) || def.Kind != SpellKind.Activa) return;
                if (_serverCooldown.TryGetValue(spellId, out float until) && Time.time < until) return;
                _serverCooldown[spellId] = Time.time + def.Cooldown * 0.8f; // margen por latencia
            }

            AddAffinity(def.School, def.Kind == SpellKind.Definitivo ? 5 : 1);
            ObserversCastAnim(def.Kind == SpellKind.Definitivo);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            Execute(def, yaw);
        }

        private void Execute(SpellDef def, float yaw)
        {
            Vector3 pos = transform.position;
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

            switch (def.Id)
            {
                // ---------------- Fe católica
                case 0: // Oración
                    foreach (Health a in AlliesInRadius(pos, 6f)) a.Heal(30f);
                    Fx(def, pos, 6f);
                    break;
                case 1: // Escudo de fe
                    AddBuff(BuffType.DamageTaken, 0.5f, 6f);
                    Fx(def, pos, 1.5f);
                    break;
                case 2: // Agua bendita
                    TargetStamina(base.Owner, true, 1.5f, 8f);
                    Fx(def, pos, 1.5f);
                    break;
                case 9: // ¡Santiago!
                    foreach (Health a in AlliesInRadius(pos, 12f))
                    {
                        a.Heal(40f);
                        PlayerMagic m = a.GetComponent<PlayerMagic>();
                        if (m != null) { m.AddBuff(BuffType.DamageMult, 1.3f, 10f); m.AddBuff(BuffType.DamageTaken, 0.7f, 10f); }
                    }
                    foreach (Health e in EnemiesInRadius(pos, 6f)) Stun(e, 1.5f);
                    Fx(def, pos, 12f);
                    break;

                // ---------------- Illapa
                case 10: // Salto del rayo
                    _defense?.ServerGrantInvulnerability(0.35f);
                    foreach (Health e in EnemiesInCapsule(pos, pos + fwd * 7f, 1.2f)) { Damage(e, 20f); Stun(e, 0.8f); }
                    INTI.World.WildlifeSystem.ServerHitRadius(pos + fwd * 3.5f, 3.5f, 20f, transform);
                    Fx(def, pos + fwd * 7f, 1f, pos);
                    break;
                case 11: // Honda de trueno
                {
                    Health first = FirstEnemyAhead(pos + Vector3.up, fwd, 18f);
                    if (first != null)
                    {
                        Damage(first, 30f); Stun(first, 1f);
                        Fx(def, first.transform.position, 1.5f, pos + Vector3.up * 1.3f + fwd * 0.6f);
                        Health second = null; float best = 6f;
                        foreach (Health e in EnemiesInRadius(first.transform.position, 6f))
                        {
                            if (e == first) continue;
                            float d = Vector3.Distance(e.transform.position, first.transform.position);
                            if (d < best) { best = d; second = e; }
                        }
                        if (second != null) { Damage(second, 18f); Stun(second, 0.6f); Fx(def, second.transform.position, 1.2f, first.transform.position + Vector3.up); }
                    }
                    else if (INTI.World.WildlifeSystem.ServerHitRay(pos, fwd, 18f, 30f, transform, out Vector3 prey))
                        Fx(def, prey, 1.5f, pos + Vector3.up * 1.3f + fwd * 0.6f);   // caza con rayo
                    break;
                }
                case 12: // Carga estática
                    AddBuff(BuffType.StaticCharge, 1.25f, 8f);
                    Fx(def, pos, 1.5f);
                    break;
                case 19: // Furia del Trueno y la Honda
                {
                    int n = 0;
                    INTI.World.WildlifeSystem.ServerHitRadius(pos, 14f, 45f, transform);
                    foreach (Health e in EnemiesInRadius(pos, 14f))
                    {
                        if (n++ >= 6) break;
                        Damage(e, 45f); Stun(e, 2f);
                        Fx(def, e.transform.position, 2f);
                    }
                    break;
                }

                // ---------------- Mama Quilla
                case 20: // Corte de plata
                    foreach (Health e in EnemiesInCone(pos, fwd, 3.2f, 110f)) { Damage(e, 15f); Dot(e, 4f, 6f); }
                    INTI.World.WildlifeSystem.ServerHitRadius(pos + fwd * 1.6f, 1.8f, 15f, transform);
                    Fx(def, pos + fwd * 1.5f, 2.5f);
                    break;
                case 21: // Velo nocturno
                    StartCoroutine(Stealth(5f));
                    AddBuff(BuffType.NextHitDouble, 2f, 8f);
                    Fx(def, pos, 1.5f);
                    break;
                case 22: // Beso de la luna
                    AddBuff(BuffType.Lifesteal, 0.3f, 8f);
                    Fx(def, pos, 1.5f);
                    break;
                case 29: // Manto del Eclipse Plateado
                    StartCoroutine(Stealth(6f));
                    AddBuff(BuffType.Lifesteal, 0.5f, 8f);
                    foreach (Health e in EnemiesInRadius(pos, 10f)) Dot(e, 6f, 8f);
                    Fx(def, pos, 10f);
                    break;

                // ---------------- Inti
                case 30: // Golpe solar
                    foreach (Health e in EnemiesInRadius(pos, 4f)) { Damage(e, 25f); Stun(e, 0.4f); }
                    INTI.World.WildlifeSystem.ServerHitRadius(pos, 4f, 25f, transform);
                    Fx(def, pos, 4f);
                    break;
                case 31: // Estandarte del sol
                    foreach (Health a in AlliesInRadius(pos, 10f)) a.GetComponent<PlayerMagic>()?.AddBuff(BuffType.DamageMult, 1.2f, 10f);
                    Fx(def, pos, 10f);
                    break;
                case 32: // Calor del mediodía
                    foreach (Health e in EnemiesInRadius(pos, 5f)) Dot(e, 6f, 6f);
                    Fx(def, pos, 5f);
                    break;
                case 39: // Cenit del Imperio
                    foreach (Health e in EnemiesInRadius(pos, 12f)) { Damage(e, 60f); Stun(e, 2f); }
                    INTI.World.WildlifeSystem.ServerHitRadius(pos, 12f, 60f, transform);
                    foreach (Health a in AlliesInRadius(pos, 12f)) a.GetComponent<PlayerMagic>()?.AddBuff(BuffType.DamageMult, 1.25f, 10f);
                    Fx(def, pos, 12f);
                    break;
            }
        }

        [ObserversRpc(ExcludeOwner = true)]
        private void ObserversCastAnim(bool ultimate) =>
            _anim?.PlayAction(ultimate ? "CastUlt" : "Cast", ultimate ? 1.1f : 0.6f);

        // ================================================================== Servidor: ganchos del combate

        /// <summary>PlayerAttack lo llama antes de aplicar daño cuerpo a cuerpo.</summary>
        public float ServerModifyOutgoing(Health target, float damage)
        {
            float mult = 1f;
            foreach (Buff b in _buffs)
                if (b.Type == BuffType.DamageMult || b.Type == BuffType.StaticCharge) mult *= b.Value;

            if (IsEquipped(33)) mult *= IsDay() ? 1.15f : 1.05f;                       // Hijo del sol
            if (IsEquipped(13) && Random.value < 0.15f) mult *= 1.75f;                 // Chispa (crítico)

            Buff next = _buffs.Find(b => b.Type == BuffType.NextHitDouble);
            if (next != null) { mult *= next.Value; _buffs.Remove(next); }
            if (_stealth.Value) _stealth.Value = false; // atacar rompe el sigilo
            return damage * mult;
        }

        /// <summary>PlayerAttack lo llama después de golpear.</summary>
        public void ServerOnHitDealt(Health target, float dealt)
        {
            _charge.Value = Mathf.Min(100f, _charge.Value + chargePerHitDealt);

            float lifesteal = 0f;
            foreach (Buff b in _buffs) if (b.Type == BuffType.Lifesteal) lifesteal += b.Value;
            if (IsEquipped(23)) lifesteal += IsDay() ? 0.05f : 0.10f;                  // Luna menguante
            if (lifesteal > 0f && _health != null) _health.Heal(dealt * lifesteal);

            if (_buffs.Exists(b => b.Type == BuffType.StaticCharge)) Stun(target, 0.5f);
        }

        /// <summary>Daño recibido: escudos y pasivas lo reducen; también carga el definitivo.</summary>
        public bool Intercept(ref float damage, Transform attacker)
        {
            float mult = 1f;
            foreach (Buff b in _buffs) if (b.Type == BuffType.DamageTaken) mult *= b.Value;
            if (IsEquipped(3)) mult *= 0.9f;                                           // Fe inquebrantable
            damage *= mult;
            _charge.Value = Mathf.Min(100f, _charge.Value + damage * chargePerDamageTaken);
            return false;
        }

        // ================================================================== Servidor: utilidades

        private static bool IsDay()
        {
            float h = GameWorld.Instance != null ? GameWorld.Instance.Hour : 12f;
            return h >= 6f && h < 19f;
        }

        private void AddBuff(BuffType type, float value, float seconds)
        {
            _buffs.RemoveAll(b => b.Type == type);
            _buffs.Add(new Buff { Type = type, Value = value, Until = Time.time + seconds });
        }

        private void AddAffinity(School s, int amount)
        {
            switch (s)
            {
                case School.FeCatolica: _affFe.Value += amount; break;
                case School.Illapa: _affIllapa.Value += amount; break;
                case School.MamaQuilla: _affQuilla.Value += amount; break;
                default: _affInti.Value += amount; break;
            }
        }

        private void Damage(Health target, float amount)
        {
            target.TakeDamage(amount, transform);
            _charge.Value = Mathf.Min(100f, _charge.Value + chargePerHitDealt * 0.5f);
        }

        private static void Stun(Health target, float seconds)
        {
            if (target == null) return;
            target.GetComponent<IStunnable>()?.ServerStun(seconds);
        }

        private void Dot(Health target, float perSecond, float seconds) => StartCoroutine(DotRoutine(target, perSecond, seconds));

        private IEnumerator DotRoutine(Health target, float perSecond, float seconds)
        {
            float end = Time.time + seconds;
            var wait = new WaitForSeconds(1f);
            while (Time.time < end && target != null && !target.IsDead)
            {
                yield return wait;
                if (target != null) target.TakeDamage(perSecond, transform);
            }
        }

        private IEnumerator Stealth(float seconds)
        {
            _stealth.Value = true;
            yield return new WaitForSeconds(seconds);
            _stealth.Value = false;
        }

        /// <summary>Enemigos válidos para la magia: caníbales y el muñeco (nunca aldeanos ni jugadores).</summary>
        private static bool IsHostile(Health h) =>
            h != null && !h.IsDead && (h.GetComponent<EnemyAI>() != null || h.GetComponent<TrainingDummy>() != null);

        private List<Health> EnemiesInRadius(Vector3 center, float radius)
        {
            var list = new List<Health>();
            int n = Physics.OverlapSphereNonAlloc(center, radius, _overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Health h = _overlap[i].GetComponentInParent<Health>();
                if (IsHostile(h) && !list.Contains(h)) list.Add(h);
            }
            return list;
        }

        private List<Health> EnemiesInCone(Vector3 origin, Vector3 fwd, float range, float angle)
        {
            var list = new List<Health>();
            foreach (Health h in EnemiesInRadius(origin, range + 0.5f))
            {
                Vector3 to = h.transform.position - origin; to.y = 0f;
                if (to.sqrMagnitude < 0.01f || Vector3.Angle(fwd, to) <= angle * 0.5f) list.Add(h);
            }
            return list;
        }

        private List<Health> EnemiesInCapsule(Vector3 a, Vector3 b, float radius)
        {
            var list = new List<Health>();
            int n = Physics.OverlapCapsuleNonAlloc(a + Vector3.up, b + Vector3.up, radius, _overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Health h = _overlap[i].GetComponentInParent<Health>();
                if (IsHostile(h) && !list.Contains(h)) list.Add(h);
            }
            return list;
        }

        private Health FirstEnemyAhead(Vector3 origin, Vector3 dir, float range)
        {
            RaycastHit[] hits = Physics.SphereCastAll(origin, 0.6f, dir, range, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (x, y) => x.distance.CompareTo(y.distance));
            foreach (RaycastHit hit in hits)
            {
                Health h = hit.collider.GetComponentInParent<Health>();
                if (IsHostile(h)) return h;
            }
            return null;
        }

        private static List<Health> AlliesInRadius(Vector3 center, float radius)
        {
            var list = new List<Health>();
            foreach (PlayerIdentity id in PlayerIdentity.All)
            {
                Health h = id.GetComponent<Health>();
                if (h != null && !h.IsDead && Vector3.Distance(id.transform.position, center) <= radius) list.Add(h);
            }
            return list;
        }

        // ================================================================== Respuestas al dueño

        [TargetRpc]
        private void TargetStamina(NetworkConnection conn, bool refill, float regenMult, float seconds)
        {
            if (_stamina == null) return;
            if (refill) _stamina.Refund(_stamina.Max);
            if (_staminaBoost != null) StopCoroutine(_staminaBoost);
            _staminaBoost = StartCoroutine(StaminaBoost(regenMult, seconds));
        }

        private IEnumerator StaminaBoost(float mult, float seconds)
        {
            _stamina.MagicRegenMultiplier = mult;
            yield return new WaitForSeconds(seconds);
            _stamina.MagicRegenMultiplier = 1f;
        }

        // ================================================================== Lugar sagrado: cambiar el set

        /// <summary>Servidor: el jugador rezó en un lugar sagrado; abre la ventana para cambiar el set.</summary>
        public void ServerOpenSanctuary()
        {
            _sanctuaryUntil = Time.time + 120f;
            TargetOpenSanctuary(base.Owner);
        }

        [TargetRpc]
        private void TargetOpenSanctuary(NetworkConnection conn) => MagicUI.Open(this);

        public void RequestLoadout(byte ultimate, byte slot1, byte slot2) => ServerSetLoadout(ultimate, slot1, slot2);

        [ServerRpc]
        private void ServerSetLoadout(byte ultimate, byte slot1, byte slot2)
        {
            if (Time.time > _sanctuaryUntil) return;
            _ultimate.Value = ValidFor(ultimate, SpellKind.Definitivo) ? ultimate : SpellDatabase.None;
            _slot1.Value = ValidFor(slot1, SpellKind.Activa) ? slot1 : SpellDatabase.None;
            _slot2.Value = ValidFor(slot2, SpellKind.Activa) && slot2 != _slot1.Value ? slot2 : SpellDatabase.None;
        }

        private bool ValidFor(byte id, SpellKind slotKind)
        {
            SpellDef d = SpellDatabase.Get(id);
            if (d == null || !HasAmulet(d.School)) return false;
            if (slotKind == SpellKind.Definitivo) return d.Kind == SpellKind.Definitivo;
            return d.Kind == SpellKind.Activa || d.Kind == SpellKind.Pasiva; // ranuras libres
        }

        /// <summary>Solo para el panel F1 del anfitrión.</summary>
        public void ServerDevFillCharge() => _charge.Value = 100f;

        // ================================================================== Guardado

        public void ServerLoad(byte ultimate, byte slot1, byte slot2, int[] affinity)
        {
            _ultimate.Value = ultimate; _slot1.Value = slot1; _slot2.Value = slot2;
            if (affinity != null && affinity.Length == 4)
            {
                _affFe.Value = affinity[0]; _affIllapa.Value = affinity[1];
                _affQuilla.Value = affinity[2]; _affInti.Value = affinity[3];
            }
        }

        public int[] AffinitySnapshot() => new[] { _affFe.Value, _affIllapa.Value, _affQuilla.Value, _affInti.Value };

        // ================================================================== Efectos visuales (placeholder)

        private void Fx(SpellDef def, Vector3 at, float radius) => ObserversFx(def.Id, at, radius, at);
        private void Fx(SpellDef def, Vector3 at, float radius, Vector3 from) => ObserversFx(def.Id, at, radius, from);

        [ObserversRpc]
        private void ObserversFx(byte spellId, Vector3 at, float radius, Vector3 from)
        {
            if (SpellDatabase.Get(spellId) == null) return;
            SpellFx.Play(spellId, transform, at, from, radius);
        }

        public static Color SchoolColor(School s)
        {
            switch (s)
            {
                case School.FeCatolica: return new Color(1f, 0.95f, 0.7f);
                case School.Illapa: return new Color(0.5f, 0.75f, 1f);
                case School.MamaQuilla: return new Color(0.75f, 0.7f, 0.95f);
                default: return new Color(1f, 0.65f, 0.15f);
            }
        }

    }
}
