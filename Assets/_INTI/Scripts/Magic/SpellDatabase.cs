using System.Collections.Generic;
using INTI.Items;

namespace INTI.Magic
{
    /// <summary>Escuelas de magia y fe (GDD 0.3). Los valores no se cambian: se guardan en la partida.</summary>
    public enum School : byte { FeCatolica = 0, Illapa = 1, MamaQuilla = 2, Inti = 3 }

    public enum SpellKind : byte { Activa, Pasiva, Definitivo }

    public class SpellDef
    {
        public byte Id;              // escuela * 10 + índice (0-2 activas, 3 pasiva, 9 definitivo)
        public School School;
        public SpellKind Kind;
        public string Name;
        public string Description;
        public float FaithCost;      // gasto de Fe (activas)
        public float Cooldown;       // segundos
    }

    /// <summary>
    /// Catálogo de hechizos — nivel 1 de amuleto: 3 activas + 1 pasiva por escuela, y el
    /// definitivo con efecto reducido (crece con el amuleto más adelante).
    /// La magia es un estilo de combate cuerpo a cuerpo: se usa junto a las armas.
    ///
    /// DECISIÓN PROVISIONAL (el GDD no lo define): las activas gastan "Fe", una barra propia
    /// que se recupera sola; el definitivo se carga peleando (golpeando y recibiendo golpes).
    /// </summary>
    public static class SpellDatabase
    {
        public const byte None = 255;

        private static readonly Dictionary<byte, SpellDef> _spells = new Dictionary<byte, SpellDef>();

        static SpellDatabase()
        {
            // ---------------- Fe católica — tanque: resistencia, curación y estamina
            Add(School.FeCatolica, 0, SpellKind.Activa, "Oración", "Curas 30 de vida a ti y a tus aliados cercanos.", 30, 12);
            Add(School.FeCatolica, 1, SpellKind.Activa, "Escudo de fe", "Recibes la mitad del daño durante 6 s.", 25, 15);
            Add(School.FeCatolica, 2, SpellKind.Activa, "Agua bendita", "Recuperas toda la estamina y se regenera más rápido 8 s.", 20, 14);
            Add(School.FeCatolica, 3, SpellKind.Pasiva, "Fe inquebrantable", "+20 de estamina máxima y 10% menos de daño recibido.", 0, 0);
            Add(School.FeCatolica, 9, SpellKind.Definitivo, "¡Santiago!", "Grito de guerra: tus aliados se curan, pegan más fuerte y resisten más; los enemigos cercanos quedan aturdidos.", 0, 0);

            // ---------------- Illapa (rayo) — asesino ágil: críticos en cadena y aturdir
            Add(School.Illapa, 0, SpellKind.Activa, "Salto del rayo", "Te lanzas 7 m hacia adelante, invulnerable, dañando y aturdiendo a quien atraviesas.", 20, 6);
            Add(School.Illapa, 1, SpellKind.Activa, "Honda de trueno", "Un rayo golpea al enemigo de enfrente y salta a otro cercano. Aturde.", 25, 8);
            Add(School.Illapa, 2, SpellKind.Activa, "Carga estática", "Tus próximos golpes (8 s) hacen 25% más de daño y aturden.", 20, 12);
            Add(School.Illapa, 3, SpellKind.Pasiva, "Chispa", "15% de probabilidad de golpe crítico (x1.75).", 0, 0);
            Add(School.Illapa, 9, SpellKind.Definitivo, "Furia del Trueno y la Honda", "Rayos caen sobre hasta 6 enemigos cercanos y los aturden.", 0, 0);

            // ---------------- Mama Quilla (luna) — duelista: sigilo, sangrado y robo de vida
            Add(School.MamaQuilla, 0, SpellKind.Activa, "Corte de plata", "Tajo frontal que hace sangrar a los enemigos.", 20, 7);
            Add(School.MamaQuilla, 1, SpellKind.Activa, "Velo nocturno", "Sigilo 5 s: los enemigos te pierden; tu siguiente golpe hace el doble.", 30, 18);
            Add(School.MamaQuilla, 2, SpellKind.Activa, "Beso de la luna", "Durante 8 s tus golpes te devuelven 30% del daño como vida.", 25, 14);
            Add(School.MamaQuilla, 3, SpellKind.Pasiva, "Luna menguante", "Robas 5% del daño como vida (10% de noche).", 0, 0);
            Add(School.MamaQuilla, 9, SpellKind.Definitivo, "Manto del Eclipse Plateado", "Sigilo, sangrado a todos los enemigos cercanos y gran robo de vida.", 0, 0);

            // ---------------- Inti (sol) — vanguardia pesada: daño en área y liderazgo
            Add(School.Inti, 0, SpellKind.Activa, "Golpe solar", "Onda de fuego a tu alrededor que daña y hace tambalear.", 25, 8);
            Add(School.Inti, 1, SpellKind.Activa, "Estandarte del sol", "Tus aliados cercanos hacen 20% más de daño durante 10 s.", 30, 20);
            Add(School.Inti, 2, SpellKind.Activa, "Calor del mediodía", "Quemas a los enemigos cercanos durante 6 s.", 25, 12);
            Add(School.Inti, 3, SpellKind.Pasiva, "Hijo del sol", "+15% de daño de día, +5% de noche.", 0, 0);
            Add(School.Inti, 9, SpellKind.Definitivo, "Cenit del Imperio", "Explosión solar: gran daño y aturdimiento alrededor; tus aliados pegan más fuerte.", 0, 0);
        }

        private static void Add(School s, int index, SpellKind kind, string name, string desc, float cost, float cd)
        {
            byte id = (byte)((int)s * 10 + index);
            _spells[id] = new SpellDef { Id = id, School = s, Kind = kind, Name = name, Description = desc, FaithCost = cost, Cooldown = cd };
        }

        public static SpellDef Get(byte id) => _spells.TryGetValue(id, out SpellDef d) ? d : null;
        public static byte UltimateOf(School s) => (byte)((int)s * 10 + 9);
        public static IEnumerable<SpellDef> All => _spells.Values;

        public static string SchoolName(School s)
        {
            switch (s)
            {
                case School.FeCatolica: return "Fe católica";
                case School.Illapa: return "Illapa (Rayo)";
                case School.MamaQuilla: return "Mama Quilla (Luna)";
                default: return "Inti (Sol)";
            }
        }

        /// <summary>Amuleto necesario para usar cada escuela.</summary>
        public static ushort AmuletOf(School s)
        {
            switch (s)
            {
                case School.FeCatolica: return ItemDatabase.Crucifijo;
                case School.Illapa: return ItemDatabase.AmuletoIllapa;
                case School.MamaQuilla: return ItemDatabase.AmuletoQuilla;
                default: return ItemDatabase.AmuletoInti;
            }
        }
    }
}
