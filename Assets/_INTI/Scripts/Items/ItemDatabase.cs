using System.Collections.Generic;
using UnityEngine;

namespace INTI.Items
{
    /// <summary>Efecto de una comida (Sprint 8). La comida da bonificaciones, no castiga.</summary>
    public class FoodEffect
    {
        public float Duration;          // segundos
        public float HealthRegen;       // vida por segundo
        public float StaminaRegenMult;  // 1 = normal; 1.5 = 50% más rápido
        public float MaxStaminaBonus;   // resistencia máxima extra
    }

    /// <summary>Definición de un objeto.</summary>
    public class ItemDef
    {
        public ushort Id;
        public string Name;
        public int MaxStack = 50;
        public Color Color = Color.white;
        public FoodEffect Food;          // null si no se come
        public ushort CooksInto;         // 0 si no se cocina
        public int Value = 1;            // valor para regalos y trueque (Sprint 14)
        public string Description = "";
        public Sprite Icon;              // opcional (Sprint 22)
        public bool IsFood => Food != null;
        public bool IsCookable => CooksInto != 0;
    }

    /// <summary>
    /// Catálogo de objetos del prototipo (Sprints 7-8).
    /// Más adelante (Sprint 22) se pasa a ScriptableObjects para que Sebastiam agregue objetos
    /// sin tocar código. Los Id NO se deben cambiar: se usan en las partidas guardadas.
    /// </summary>
    public static class ItemDatabase
    {
        public const ushort None = 0;
        public const ushort Madera = 1;
        public const ushort Piedra = 2;
        public const ushort Fibra = 3;
        public const ushort Papa = 4;
        public const ushort PapaAsada = 5;
        public const ushort Camote = 6;
        public const ushort CamoteAsado = 7;
        public const ushort CarneCruda = 8;
        public const ushort CarneAsada = 9;
        public const ushort Mullu = 10;
        public const ushort HachaCobre = 11;
        public const ushort Pescado = 12;
        public const ushort PescadoAsado = 13;
        // Amuletos de magia y fe (GDD 0.3)
        public const ushort Crucifijo = 20;
        public const ushort AmuletoIllapa = 21;
        public const ushort AmuletoQuilla = 22;
        public const ushort AmuletoInti = 23;
        // Armas (llevarla en la mano = seleccionarla en la barra rápida)
        public const ushort Espada = 14;

        private static readonly Dictionary<ushort, ItemDef> _items = new Dictionary<ushort, ItemDef>
        {
            { Madera, new ItemDef { Id = Madera, Name = "Madera", Color = new Color(0.55f, 0.36f, 0.2f) } },
            { Piedra, new ItemDef { Id = Piedra, Name = "Piedra", Color = new Color(0.6f, 0.6f, 0.62f) } },
            { Fibra,  new ItemDef { Id = Fibra,  Name = "Fibra",  Color = new Color(0.55f, 0.7f, 0.3f) } },

            // Bienes de valor (Sprint 14)
            { Mullu, new ItemDef { Id = Mullu, Name = "Mullu", MaxStack = 20, Value = 12, Color = new Color(0.95f, 0.45f, 0.45f),
                Description = "Concha sagrada. Muy valiosa para los pueblos." } },
            { HachaCobre, new ItemDef { Id = HachaCobre, Name = "Hacha de cobre", MaxStack = 1, Value = 30, Color = new Color(0.8f, 0.5f, 0.25f),
                Description = "Llevarla en el inventario duplica la madera al talar." } },

            { Espada, new ItemDef { Id = Espada, Name = "Espada de hierro", MaxStack = 1, Value = 30, Color = new Color(0.75f, 0.76f, 0.8f),
                Description = "Selecciónala en la barra rápida para pelear con ella. Sin arma, peleas a puñetazos." } },

            // Amuletos: tenerlos en el inventario permite usar la magia de su escuela
            { Crucifijo, new ItemDef { Id = Crucifijo, Name = "Crucifijo", MaxStack = 1, Value = 8, Color = new Color(0.85f, 0.8f, 0.55f),
                Description = "Fe católica: resistencia, curación y estamina." } },
            { AmuletoIllapa, new ItemDef { Id = AmuletoIllapa, Name = "Amuleto de Illapa", MaxStack = 1, Value = 25, Color = new Color(0.55f, 0.7f, 1f),
                Description = "El rayo: velocidad, críticos en cadena y aturdir." } },
            { AmuletoQuilla, new ItemDef { Id = AmuletoQuilla, Name = "Amuleto de Mama Quilla", MaxStack = 1, Value = 25, Color = new Color(0.8f, 0.82f, 0.95f),
                Description = "La luna: sigilo, sangrado y robo de vida." } },
            { AmuletoInti, new ItemDef { Id = AmuletoInti, Name = "Amuleto del Inti", MaxStack = 1, Value = 25, Color = new Color(1f, 0.8f, 0.25f),
                Description = "El sol: daño en área y liderazgo." } },

            // Comida de los pescadores tallanes
            { Pescado, new ItemDef { Id = Pescado, Name = "Pescado", MaxStack = 20, Value = 2, Color = new Color(0.55f, 0.65f, 0.75f), CooksInto = PescadoAsado,
                Food = new FoodEffect { Duration = 45f, HealthRegen = 0.4f, StaminaRegenMult = 1.1f, MaxStaminaBonus = 0f } } },
            { PescadoAsado, new ItemDef { Id = PescadoAsado, Name = "Pescado asado", MaxStack = 20, Value = 4, Color = new Color(0.75f, 0.6f, 0.4f),
                Food = new FoodEffect { Duration = 240f, HealthRegen = 2f, StaminaRegenMult = 1.3f, MaxStaminaBonus = 10f } } },

            { Papa, new ItemDef { Id = Papa, Value = 2, Name = "Papa", MaxStack = 20, Color = new Color(0.75f, 0.6f, 0.4f), CooksInto = PapaAsada,
                Food = new FoodEffect { Duration = 60f, HealthRegen = 0.5f, StaminaRegenMult = 1f, MaxStaminaBonus = 5f } } },
            { PapaAsada, new ItemDef { Id = PapaAsada, Value = 4, Name = "Papa asada", MaxStack = 20, Color = new Color(0.85f, 0.65f, 0.3f),
                Food = new FoodEffect { Duration = 240f, HealthRegen = 1.5f, StaminaRegenMult = 1.2f, MaxStaminaBonus = 25f } } },

            { Camote, new ItemDef { Id = Camote, Value = 2, Name = "Camote", MaxStack = 20, Color = new Color(0.8f, 0.4f, 0.35f), CooksInto = CamoteAsado,
                Food = new FoodEffect { Duration = 60f, HealthRegen = 0.5f, StaminaRegenMult = 1.1f, MaxStaminaBonus = 0f } } },
            { CamoteAsado, new ItemDef { Id = CamoteAsado, Value = 4, Name = "Camote asado", MaxStack = 20, Color = new Color(0.9f, 0.5f, 0.25f),
                Food = new FoodEffect { Duration = 240f, HealthRegen = 1f, StaminaRegenMult = 1.5f, MaxStaminaBonus = 10f } } },

            { CarneCruda, new ItemDef { Id = CarneCruda, Value = 3, Name = "Carne cruda", MaxStack = 20, Color = new Color(0.75f, 0.25f, 0.25f), CooksInto = CarneAsada,
                Food = new FoodEffect { Duration = 30f, HealthRegen = 0.2f, StaminaRegenMult = 1f, MaxStaminaBonus = 0f } } },
            { CarneAsada, new ItemDef { Id = CarneAsada, Value = 6, Name = "Carne asada", MaxStack = 20, Color = new Color(0.5f, 0.25f, 0.15f),
                Food = new FoodEffect { Duration = 300f, HealthRegen = 3f, StaminaRegenMult = 1f, MaxStaminaBonus = 15f } } },
        };

        private static bool _assetsLoaded;

        /// <summary>
        /// Sprint 22: carga los objetos creados como asset (Create → INTI → Objeto) desde
        /// Resources/INTI/Items. Reemplazan a los de código con el mismo Id o se agregan.
        /// </summary>
        private static void EnsureAssetsLoaded()
        {
            if (_assetsLoaded) return;
            _assetsLoaded = true;
            foreach (ItemDefinition def in Resources.LoadAll<ItemDefinition>("INTI/Items"))
            {
                if (def == null) continue;
                ItemDef d = def.ToDef();
                _items[d.Id] = d;
            }
        }

        public static ItemDef Get(ushort id)
        {
            EnsureAssetsLoaded();
            return _items.TryGetValue(id, out ItemDef d) ? d : null;
        }

        public static string NameOf(ushort id) => Get(id)?.Name ?? "?";

        public static IEnumerable<ItemDef> All
        {
            get { EnsureAssetsLoaded(); return _items.Values; }
        }
    }

    /// <summary>Un casillero del inventario. Id 0 = vacío.</summary>
    [System.Serializable]
    public struct ItemSlot
    {
        public ushort Id;
        public ushort Amount;

        public bool IsEmpty => Id == 0 || Amount == 0;
        public static ItemSlot Empty => new ItemSlot { Id = 0, Amount = 0 };
        public ItemSlot(ushort id, int amount) { Id = id; Amount = (ushort)Mathf.Clamp(amount, 0, ushort.MaxValue); }
    }
}
