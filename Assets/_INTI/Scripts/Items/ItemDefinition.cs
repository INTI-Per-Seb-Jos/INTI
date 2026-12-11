using UnityEngine;

namespace INTI.Items
{
    /// <summary>
    /// Sprint 22: objeto editable sin tocar código (para Sebastiam).
    /// Crear: Project → clic derecho → Create → INTI → Objeto.
    /// IMPORTANTE: guardarlo dentro de una carpeta  Resources/INTI/Items  para que el juego lo cargue.
    ///
    /// Si el Id coincide con un objeto que ya existe, lo REEMPLAZA (sirve para cambiar nombre,
    /// valor, color o ícono). Si es un Id nuevo, agrega un objeto nuevo.
    /// Ids que ya existen: 1 Madera, 2 Piedra, 3 Fibra, 4 Papa, 5 Papa asada, 6 Camote, 7 Camote asado,
    /// 8 Carne cruda, 9 Carne asada, 10 Mullu, 11 Hacha de cobre, 12 Pescado, 13 Pescado asado.
    /// Para objetos nuevos usar Ids desde 100. No cambiar el Id después: se usa en las partidas guardadas.
    /// </summary>
    [CreateAssetMenu(menuName = "INTI/Objeto", fileName = "NuevoObjeto")]
    public class ItemDefinition : ScriptableObject
    {
        [Header("Identidad")]
        [Tooltip("Número único. Nuevos: desde 100.")]
        public int id = 100;
        public string displayName = "Nuevo objeto";
        [TextArea] public string description = "";
        public Sprite icon;
        public Color color = Color.white;

        [Header("Inventario y comercio")]
        public int maxStack = 20;
        [Tooltip("Cuánto vale para regalos y trueque.")]
        public int value = 1;

        [Header("Cocina")]
        [Tooltip("Objeto en el que se convierte al cocinarlo en el fogón (vacío = no se cocina).")]
        public ItemDefinition cooksInto;
        [Tooltip("Alternativa a 'Cooks Into' para objetos del juego base: su Id (0 = no se cocina).")]
        public int cooksIntoId;

        [Header("Comida (déjalo en 'No' si no se come)")]
        public bool isFood;
        public float foodDuration = 120f;
        [Tooltip("Vida por segundo.")]
        public float healthRegen = 1f;
        [Tooltip("1 = normal, 1.5 = recupera resistencia 50% más rápido.")]
        public float staminaRegenMultiplier = 1f;
        public float maxStaminaBonus = 0f;

        /// <summary>Convierte este asset en una definición que usa el juego.</summary>
        public ItemDef ToDef()
        {
            ushort cooks = cooksInto != null ? (ushort)cooksInto.id : (ushort)Mathf.Max(0, cooksIntoId);
            return new ItemDef
            {
                Id = (ushort)Mathf.Clamp(id, 1, ushort.MaxValue),
                Name = displayName,
                Description = description,
                Icon = icon,
                Color = color,
                MaxStack = Mathf.Max(1, maxStack),
                Value = Mathf.Max(0, value),
                CooksInto = cooks,
                Food = isFood
                    ? new FoodEffect
                    {
                        Duration = foodDuration,
                        HealthRegen = healthRegen,
                        StaminaRegenMult = staminaRegenMultiplier,
                        MaxStaminaBonus = maxStaminaBonus
                    }
                    : null,
            };
        }
    }
}
