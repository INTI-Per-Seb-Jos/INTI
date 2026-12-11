using UnityEngine;

namespace INTI.Combat
{
    /// <summary>
    /// Componentes que pueden reducir o anular el daño antes de que llegue a Health
    /// (esquiva, parry, armaduras, bendiciones...). Solo se usa en el servidor.
    /// </summary>
    public interface IDamageInterceptor
    {
        /// <summary>
        /// Puede modificar el daño. Devuelve true si el golpe quedó completamente anulado.
        /// </summary>
        bool Intercept(ref float damage, Transform attacker);
    }

    /// <summary>Puede quedar aturdido por magia o golpes especiales (enemigos, muñeco).</summary>
    public interface IStunnable
    {
        /// <summary>Solo en el servidor.</summary>
        void ServerStun(float seconds);
    }

    /// <summary>Construcciones que los caníbales pueden destruir en los asaltos (Sprint 16).</summary>
    public interface IDestructible
    {
        bool IsDestroyed { get; }
        /// <summary>Solo en el servidor.</summary>
        void ServerDamage(float amount, Transform attacker);
    }

    /// <summary>Algo que reacciona cuando le hacen parry (queda aturdido, pierde el combo...).</summary>
    public interface IParryable
    {
        /// <summary>Se llama en el servidor cuando un golpe suyo fue desviado.</summary>
        void OnParried(Transform byWhom);
    }
}
