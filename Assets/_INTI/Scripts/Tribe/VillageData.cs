using System;
using System.Collections.Generic;
using INTI.Items;
using UnityEngine;

namespace INTI.Tribe
{
    /// <summary>Oferta de trueque editable. Los objetos se indican por Id (ver ItemDefinition).</summary>
    [Serializable]
    public class TradeOfferEntry
    {
        [Tooltip("Id del objeto que paga el jugador.")] public int payItemId = ItemDatabase.Madera;
        public int payAmount = 3;
        [Tooltip("Id del objeto que recibe el jugador.")] public int getItemId = ItemDatabase.Pescado;
        public int getAmount = 2;
        [Tooltip("Actitud mínima de la tribu para ofrecerlo.")] public Attitude minAttitude = Attitude.Temeroso;
    }

    /// <summary>Favor (ayni) editable: entregar objetos o matar caníbales.</summary>
    [Serializable]
    public class FavorEntry
    {
        public string description = "Tráenos 10 de Madera";
        [Tooltip("Id del objeto a entregar (0 si es de matar caníbales).")] public int itemId = ItemDatabase.Madera;
        public int amount = 10;
        [Tooltip("Caníbales a matar (0 si es de entregar).")] public int killsNeeded;
    }

    /// <summary>
    /// Sprint 22: datos de una aldea editables sin tocar código: nombre, líder, nombres de los
    /// aldeanos, trueques, favores de ayni y lo que dicen.
    /// Crear: Project → clic derecho → Create → INTI → Aldea, y arrastrarlo al campo "Data" del Village.
    /// Al crearlo ya viene con los textos y valores actuales para editarlos.
    /// Si el Village no tiene Data, usa estos mismos valores por defecto.
    /// </summary>
    [CreateAssetMenu(menuName = "INTI/Aldea", fileName = "DatosAldea")]
    public class VillageData : ScriptableObject
    {
        [Header("Identidad")]
        public string displayName = "Aldea tallán";
        public string leaderName = "Curaca Ñaupari";
        public string[] villagerNames;

        [Header("Trueque y ayni")]
        public List<TradeOfferEntry> offers = new List<TradeOfferEntry>();
        public List<FavorEntry> favors = new List<FavorEntry>();

        [Header("Saludo según la actitud")]
        [TextArea] public string greetHostil, greetTemeroso, greetDesconfiado, greetNeutral, greetAmistoso, greetAliado;

        [Header("Charla según el oficio (una frase al azar)")]
        [TextArea] public string[] chatCuraca;
        [TextArea] public string[] chatPescador;
        [TextArea] public string[] chatAgricultora;
        [TextArea] public string[] chatArtesano;
        [TextArea] public string[] chatTejedora;

        // Unity llama a Reset() al crear el asset: lo llenamos con los valores actuales
        private void Reset() => FillDefaults();

        public static VillageData CreateDefault()
        {
            var d = CreateInstance<VillageData>();
            d.name = "DatosAldea (por defecto)";
            d.FillDefaults();
            return d;
        }

        public void FillDefaults()
        {
            displayName = "Aldea tallán";
            leaderName = "Curaca Ñaupari";
            villagerNames = new[] { "Quilla", "Amaru", "Sayri", "Wayra", "Kusi", "Illari", "Chaska", "Yaku", "Pariq", "Sumaq", "Tika", "Urpi" };

            offers = new List<TradeOfferEntry>
            {
                Offer(ItemDatabase.Madera, 3, ItemDatabase.Pescado, 2),
                Offer(ItemDatabase.Fibra, 2, ItemDatabase.PescadoAsado, 1),
                Offer(ItemDatabase.Piedra, 3, ItemDatabase.Papa, 2),
                Offer(ItemDatabase.CarneCruda, 2, ItemDatabase.Camote, 2),
                Offer(ItemDatabase.CarneAsada, 4, ItemDatabase.Mullu, 1, Attitude.Neutral),
                Offer(ItemDatabase.Mullu, 1, ItemDatabase.PescadoAsado, 4),
                Offer(ItemDatabase.Mullu, 3, ItemDatabase.HachaCobre, 1, Attitude.Amistoso),
                // Magia andina: solo a quien es amigo de la aldea
                Offer(ItemDatabase.Mullu, 2, ItemDatabase.AmuletoIllapa, 1, Attitude.Amistoso),
                Offer(ItemDatabase.Mullu, 2, ItemDatabase.AmuletoQuilla, 1, Attitude.Amistoso),
                Offer(ItemDatabase.Mullu, 2, ItemDatabase.AmuletoInti, 1, Attitude.Amistoso),
            };

            favors = new List<FavorEntry>
            {
                new FavorEntry { description = "Tráenos 10 de Madera para reparar las casas", itemId = ItemDatabase.Madera, amount = 10 },
                new FavorEntry { description = "Necesitamos 6 de Fibra para las redes", itemId = ItemDatabase.Fibra, amount = 6 },
                new FavorEntry { description = "Tráenos 3 de Carne cruda", itemId = ItemDatabase.CarneCruda, amount = 3 },
                new FavorEntry { description = "Tráenos 8 de Piedra para el fogón comunal", itemId = ItemDatabase.Piedra, amount = 8 },
                new FavorEntry { description = "Los caníbales nos acechan: mata a 2", itemId = 0, amount = 0, killsNeeded = 2 },
            };

            greetHostil = "No hablaremos contigo, extranjero. Vete de aquí.";
            greetTemeroso = "(tiembla) ¿Qué... qué quieres de nosotros?";
            greetDesconfiado = "Eres uno de los barbudos. ¿Qué buscas en nuestra aldea?";
            greetNeutral = "Te hemos visto por aquí. Habla.";
            greetAmistoso = "¡Bienvenido! Siéntate un rato junto al fuego.";
            greetAliado = "¡Hermano! Toda la aldea te debe mucho.";

            chatCuraca = new[] {
                "Los caníbales atacan de noche. Si nos ayudas, el ayni te devolverá el favor.",
                "El ayni es dar y recibir. Así vive nuestro pueblo.",
                "Hace muchas lunas que no veíamos hombres como tú en la costa." };
            chatPescador = new[] {
                "El mar da peces, pero a veces se lleva a los hombres.",
                "Con buen mullu, el mar está tranquilo.",
                "Si me traes madera, te doy pescado fresco." };
            chatAgricultora = new[] {
                "La papa y el camote crecen mejor cerca del río.",
                "La chacra es de todos. Lo que crece, se comparte.",
                "Si eres nuestro amigo, el curaca puede mandarte ayuda para tu chacra." };
            chatArtesano = new[] {
                "Con tres mullu te hago un hacha de cobre. Corta el doble.",
                "El cobre se trabaja con paciencia, como la amistad.",
                "Mis herramientas valen más que el oro de los barbudos." };
            chatTejedora = new[] {
                "Mis redes necesitan fibra. Si nos traes, te lo agradeceremos.",
                "Cada hilo cuenta una historia de nuestro pueblo.",
                "El algodón de la costa es el más suave de todos." };
        }

        private static TradeOfferEntry Offer(int pay, int payAmount, int get, int getAmount, Attitude min = Attitude.Temeroso) =>
            new TradeOfferEntry { payItemId = pay, payAmount = payAmount, getItemId = get, getAmount = getAmount, minAttitude = min };

        // ------------------------------------------------------------------ Lecturas para el juego

        public string Greeting(Attitude a)
        {
            switch (a)
            {
                case Attitude.Hostil: return greetHostil;
                case Attitude.Temeroso: return greetTemeroso;
                case Attitude.Desconfiado: return greetDesconfiado;
                case Attitude.Neutral: return greetNeutral;
                case Attitude.Amistoso: return greetAmistoso;
                default: return greetAliado;
            }
        }

        public string RandomChat(VillagerRole role)
        {
            string[] pool;
            switch (role)
            {
                case VillagerRole.Curaca: pool = chatCuraca; break;
                case VillagerRole.Pescador: pool = chatPescador; break;
                case VillagerRole.Agricultora: pool = chatAgricultora; break;
                case VillagerRole.Artesano: pool = chatArtesano; break;
                default: pool = chatTejedora; break;
            }
            return pool != null && pool.Length > 0 ? pool[UnityEngine.Random.Range(0, pool.Length)] : "...";
        }

        public TradeOffer[] BuildOffers()
        {
            var list = new List<TradeOffer>();
            foreach (TradeOfferEntry e in offers)
                if (e != null && e.payAmount > 0 && e.getAmount > 0)
                    list.Add(new TradeOffer
                    {
                        PayItem = (ushort)e.payItemId, PayAmount = e.payAmount,
                        GetItem = (ushort)e.getItemId, GetAmount = e.getAmount, MinAttitude = e.minAttitude
                    });
            return list.ToArray();
        }

        public FavorRequest[] BuildFavors()
        {
            var list = new List<FavorRequest>();
            foreach (FavorEntry f in favors)
                if (f != null)
                    list.Add(new FavorRequest { description = f.description, item = (ushort)f.itemId, amount = f.amount, killsNeeded = f.killsNeeded });
            return list.ToArray();
        }
    }
}
