using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace INTI.Tribe
{
    /// <summary>Tipos de hechos que la tribu recuerda (Sprint 12).</summary>
    public enum DeedKind : byte
    {
        Regalo, Comercio, AyniCumplido, AyniRoto, Defensa, Ataque, Asesinato, Robo, Caida, Conversacion,
        Ayuda   // la tribu te prestó un trabajador (Sprint 15) — siempre al final para no romper partidas guardadas
    }

    /// <summary>Actitud de la tribu hacia UN jugador, calculada con su confianza y su temor.</summary>
    public enum Attitude : byte { Hostil, Temeroso, Desconfiado, Neutral, Amistoso, Aliado }

    /// <summary>Un hecho concreto que la tribu recuerda de un jugador.</summary>
    [Serializable]
    public class Deed
    {
        public DeedKind kind;
        public string text;   // ej. "nos regalaste Papa asada"
    }

    /// <summary>
    /// Lo que una tribu sabe y siente de un jugador. Vive en el servidor; el dueño recibe una copia.
    /// </summary>
    [Serializable]
    public class TribeRecord
    {
        public const int MemorySize = 5;

        public string playerKey;
        public string playerName;
        public float trust;        // -100 .. 100
        public float fear;         // 0 .. 100
        public int languageXp;     // 0-29 nada · 30-99 palabras sueltas · 100+ fluido
        public int ayniBalance;    // favores que la tribu te debe (+) o que tú le debes (-)
        public List<Deed> memory = new List<Deed>();

        // Favor (ayni) pedido por la tribu y aún sin cumplir — no se guarda en disco
        [NonSerialized] public FavorRequest activeFavor;

        public Attitude Attitude => Attitudes.From(trust, fear);
        public int LanguageLevel => Language.LevelFromXp(languageXp);

        public void Remember(DeedKind kind, string text, bool mergeWithLastOfSameKind = false)
        {
            INTI.Tools.PlaytestLog.Event($"[{playerName}] la tribu recuerda que {text}");
            if (mergeWithLastOfSameKind && memory.Count > 0 && memory[memory.Count - 1].kind == kind)
            {
                memory[memory.Count - 1].text = text;
                return;
            }
            memory.Add(new Deed { kind = kind, text = text });
            while (memory.Count > MemorySize) memory.RemoveAt(0);
        }

        public void Change(float trustDelta, float fearDelta)
        {
            trust = Mathf.Clamp(trust + trustDelta, -100f, 100f);
            fear = Mathf.Clamp(fear + fearDelta, 0f, 100f);
        }
    }

    /// <summary>Favor que la tribu le pide a un jugador (ayni).</summary>
    public class FavorRequest
    {
        public string description;
        public ushort item;        // si es entregar objetos
        public int amount;
        public int killsNeeded;    // si es matar caníbales
        public int killsDone;
        public bool IsKillTask => killsNeeded > 0;
    }

    public static class Attitudes
    {
        public static Attitude From(float trust, float fear)
        {
            if (fear >= 50f && trust < 40f) return Attitude.Temeroso;
            if (trust <= -40f) return Attitude.Hostil;
            if (trust < 10f) return Attitude.Desconfiado;
            if (trust < 40f) return Attitude.Neutral;
            if (trust < 75f) return Attitude.Amistoso;
            return Attitude.Aliado;
        }

        public static string Name(Attitude a)
        {
            switch (a)
            {
                case Attitude.Hostil: return "Hostil";
                case Attitude.Temeroso: return "Temeroso";
                case Attitude.Desconfiado: return "Desconfiado";
                case Attitude.Neutral: return "Neutral";
                case Attitude.Amistoso: return "Amistoso";
                default: return "Aliado";
            }
        }

        public static Color Color(Attitude a)
        {
            switch (a)
            {
                case Attitude.Hostil: return new Color(1f, 0.35f, 0.3f);
                case Attitude.Temeroso: return new Color(0.6f, 0.7f, 1f);
                case Attitude.Desconfiado: return new Color(1f, 0.75f, 0.4f);
                case Attitude.Neutral: return new Color(0.9f, 0.9f, 0.85f);
                case Attitude.Amistoso: return new Color(0.5f, 1f, 0.5f);
                default: return new Color(1f, 0.9f, 0.3f);
            }
        }

        /// <summary>Gesto o frase corta cuando un aldeano te ve de cerca.</summary>
        public static string Emote(Attitude a)
        {
            switch (a)
            {
                case Attitude.Hostil: return "¡Fuera de nuestra aldea!";
                case Attitude.Temeroso: return "(retrocede, asustado)";
                case Attitude.Desconfiado: return "(te mira con recelo)";
                case Attitude.Neutral: return "(te saluda con la cabeza)";
                case Attitude.Amistoso: return "¡Hola, amigo!";
                default: return "¡Hermano! Esta es tu casa.";
            }
        }
    }

    /// <summary>
    /// Sprint 13: el idioma. Wiracocha te dio el don, pero hay que practicarlo.
    /// Nivel 0: casi no entiendes · 1: palabras sueltas · 2: fluido.
    /// Las palabras que no entiendes se muestran en un "idioma" inventado (no es tallán real).
    /// </summary>
    public static class Language
    {
        public const int Level1Xp = 30;
        public const int Level2Xp = 100;

        public static int LevelFromXp(int xp) => xp >= Level2Xp ? 2 : xp >= Level1Xp ? 1 : 0;

        public static string LevelName(int level) =>
            level >= 2 ? "Fluido" : level == 1 ? "Palabras sueltas" : "No entiendes";

        private static readonly string[] Syllables =
            { "ta", "ñu", "pa", "chi", "ka", "mo", "sek", "llu", "wa", "ri", "qan", "pu", "yu", "tum", "ma", "ki", "nan", "su" };

        /// <summary>
        /// Convierte un texto según tu nivel. Lo que va entre paréntesis (gestos) siempre se entiende,
        /// igual que los nombres propios (palabras con mayúscula que no inician la frase).
        /// </summary>
        public static string Garble(string text, int level)
        {
            if (string.IsNullOrEmpty(text) || level >= 2) return text;

            var sb = new StringBuilder();
            bool inParens = false;
            int wordStart = -1;
            bool sentenceStart = true;

            for (int i = 0; i <= text.Length; i++)
            {
                char c = i < text.Length ? text[i] : ' ';
                bool isLetter = char.IsLetter(c);

                if (isLetter && wordStart < 0) wordStart = i;
                if (!isLetter && wordStart >= 0)
                {
                    string word = text.Substring(wordStart, i - wordStart);
                    sb.Append(inParens ? word : GarbleWord(word, level, sentenceStart));
                    sentenceStart = false;
                    wordStart = -1;
                }
                if (!isLetter && i < text.Length)
                {
                    if (c == '(') inParens = true;
                    if (c == ')') inParens = false;
                    if (c == '.' || c == '!' || c == '?' || c == '¡' || c == '¿') sentenceStart = true;
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static string GarbleWord(string word, int level, bool sentenceStart)
        {
            // Nombres propios se entienden
            if (!sentenceStart && char.IsUpper(word[0])) return word;

            int hash = StableHash(word.ToLowerInvariant());
            // Nivel 1: las palabras cortas y ~la mitad de las demás se entienden
            if (level == 1 && (word.Length <= 3 || (hash & 1) == 0)) return word;

            int syllables = Mathf.Clamp(word.Length / 3, 1, 4);
            var sb = new StringBuilder();
            for (int s = 0; s < syllables; s++)
                sb.Append(Syllables[Mathf.Abs((hash >> (s * 4)) + s * 7) % Syllables.Length]);

            string result = sb.ToString();
            if (char.IsUpper(word[0])) result = char.ToUpper(result[0]) + result.Substring(1);
            return result;
        }

        private static int StableHash(string s)
        {
            unchecked
            {
                int h = 23;
                foreach (char c in s) h = h * 31 + c;
                return h;
            }
        }
    }

    /// <summary>Formato de guardado de una relación tribu-jugador (Sprint 10 + 12).</summary>
    [Serializable]
    public class TribeSave
    {
        public string villageId;
        public TribeRecord record;
    }
}
