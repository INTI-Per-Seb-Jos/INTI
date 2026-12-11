using System;
using UnityEngine;

namespace INTI.Combat
{
    /// <summary>Un golpe de un arma: tiempos, daño y zona de impacto.</summary>
    [Serializable]
    public class AttackData
    {
        public string name = "Golpe";

        [Header("Daño")]
        public float damage = 10f;

        [Header("Tiempos (segundos)")]
        [Tooltip("Preparación antes de que el golpe haga daño.")]
        public float windup = 0.12f;
        [Tooltip("Tiempo en que el golpe puede impactar.")]
        public float active = 0.12f;
        [Tooltip("Tiempo para recuperarse después del golpe.")]
        public float recovery = 0.25f;

        [Header("Zona de impacto")]
        [Tooltip("Alcance desde el centro del personaje.")]
        public float range = 2f;
        [Tooltip("Ángulo del barrido frente al personaje.")]
        [Range(10f, 360f)] public float arc = 110f;

        [Header("Sensación")]
        [Tooltip("Velocidad de movimiento durante el golpe (1 = normal).")]
        [Range(0f, 1f)] public float moveMultiplier = 0.25f;
        [Tooltip("Ángulo inicial y final del barrido del arma placeholder.")]
        public float swingFrom = -70f;
        public float swingTo = 70f;
        [Tooltip("Trigger del Animator (opcional, para Sebastiam).")]
        public string animTrigger = "";

        public float Total => windup + active + recovery;
    }

    /// <summary>
    /// Datos de un arma (Sprint 4). Se crean desde Project: clic derecho → Create → INTI → Arma.
    /// Cada arma tiene su combo de golpes ligeros y un golpe fuerte.
    /// </summary>
    [CreateAssetMenu(menuName = "INTI/Arma", fileName = "NuevaArma")]
    public class WeaponData : ScriptableObject
    {
        public string displayName = "Espada de hierro";

        [Tooltip("Golpes ligeros en orden (clic izquierdo repetido).")]
        public AttackData[] lightCombo = Array.Empty<AttackData>();

        [Tooltip("Golpe fuerte (clic derecho).")]
        public AttackData heavy = new AttackData();

        [Tooltip("Tiempo extra tras un golpe para encadenar el siguiente del combo.")]
        public float comboWindow = 0.35f;

        /// <summary>Espada por defecto si el jugador no tiene un arma asignada.</summary>
        /// <summary>Sin arma: combo de puñetazos (menos daño y alcance, pero rápido).</summary>
        public static WeaponData CreateFists()
        {
            var w = CreateInstance<WeaponData>();
            w.name = "Punos";
            w.displayName = "Puños";
            w.comboWindow = 0.3f;
            w.lightCombo = new[]
            {
                new AttackData { name = "Directo", damage = 5f, windup = 0.08f, active = 0.08f, recovery = 0.18f,
                                 range = 1.4f, arc = 80f, moveMultiplier = 0.5f, swingFrom = -20f, swingTo = 20f, animTrigger = "Punch1" },
                new AttackData { name = "Cruzado", damage = 6f, windup = 0.08f, active = 0.08f, recovery = 0.20f,
                                 range = 1.4f, arc = 80f, moveMultiplier = 0.5f, swingFrom = 20f, swingTo = -20f, animTrigger = "Punch2" },
                new AttackData { name = "Gancho", damage = 9f, windup = 0.14f, active = 0.10f, recovery = 0.35f,
                                 range = 1.5f, arc = 70f, moveMultiplier = 0.3f, swingFrom = -10f, swingTo = 10f, animTrigger = "Punch3" },
            };
            w.heavy = new AttackData { name = "Golpe con todo el cuerpo", damage = 16f, windup = 0.35f, active = 0.15f, recovery = 0.5f,
                                       range = 1.6f, arc = 100f, moveMultiplier = 0.15f, swingFrom = -60f, swingTo = 60f, animTrigger = "PunchHeavy" };
            return w;
        }

        public static WeaponData CreateDefaultSword()
        {
            var w = CreateInstance<WeaponData>();
            w.name = "EspadaDeHierro (por defecto)";
            w.displayName = "Espada de hierro";
            w.comboWindow = 0.35f;
            w.lightCombo = new[]
            {
                new AttackData { name = "Corte 1", damage = 12f, windup = 0.12f, active = 0.12f, recovery = 0.22f,
                                 range = 2.0f, arc = 110f, moveMultiplier = 0.3f, swingFrom = -70f, swingTo = 70f, animTrigger = "Light1" },
                new AttackData { name = "Corte 2", damage = 14f, windup = 0.10f, active = 0.12f, recovery = 0.22f,
                                 range = 2.0f, arc = 110f, moveMultiplier = 0.3f, swingFrom = 70f, swingTo = -70f, animTrigger = "Light2" },
                new AttackData { name = "Estocada final", damage = 22f, windup = 0.18f, active = 0.14f, recovery = 0.45f,
                                 range = 2.4f, arc = 60f, moveMultiplier = 0.15f, swingFrom = -10f, swingTo = 10f, animTrigger = "Light3" },
            };
            w.heavy = new AttackData { name = "Golpe fuerte", damage = 35f, windup = 0.45f, active = 0.18f, recovery = 0.6f,
                                       range = 2.5f, arc = 160f, moveMultiplier = 0.1f, swingFrom = -100f, swingTo = 100f, animTrigger = "Heavy" };
            return w;
        }
    }
}
