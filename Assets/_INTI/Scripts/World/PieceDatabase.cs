using System.Collections.Generic;
using INTI.Items;
using UnityEngine;

namespace INTI.World
{
    /// <summary>Tipos de piezas del mundo. Los valores NO se cambian: se usan en las partidas guardadas.</summary>
    public enum PieceType : byte { Piso = 0, Pared = 1, Techo = 2, Fogon = 3, Cama = 4, Tumba = 5, Chacra = 6 }

    public struct Cost
    {
        public ushort Item;
        public int Amount;
        public Cost(ushort item, int amount) { Item = item; Amount = amount; }
    }

    public class PieceDef
    {
        public PieceType Type;
        public string Name;
        public Vector3 Size;      // con el pivote en la base
        public Color Color;
        public Cost[] Costs = new Cost[0];
        public bool Buildable = true;
    }

    /// <summary>
    /// Sprint 9: catálogo de piezas construibles y sus costos.
    /// Para cambiar un costo o un tamaño, se edita aquí.
    /// </summary>
    public static class PieceDatabase
    {
        private static readonly Dictionary<PieceType, PieceDef> _defs = new Dictionary<PieceType, PieceDef>
        {
            { PieceType.Piso,  new PieceDef { Type = PieceType.Piso,  Name = "Piso",  Size = new Vector3(2f, 0.2f, 2f),  Color = new Color(0.55f, 0.4f, 0.25f),
                                               Costs = new[] { new Cost(ItemDatabase.Madera, 2) } } },
            { PieceType.Pared, new PieceDef { Type = PieceType.Pared, Name = "Pared", Size = new Vector3(2f, 2.2f, 0.2f), Color = new Color(0.5f, 0.36f, 0.22f),
                                               Costs = new[] { new Cost(ItemDatabase.Madera, 3) } } },
            { PieceType.Techo, new PieceDef { Type = PieceType.Techo, Name = "Techo", Size = new Vector3(2.2f, 0.15f, 2.2f), Color = new Color(0.6f, 0.55f, 0.3f),
                                               Costs = new[] { new Cost(ItemDatabase.Madera, 2), new Cost(ItemDatabase.Fibra, 2) } } },
            { PieceType.Fogon, new PieceDef { Type = PieceType.Fogon, Name = "Fogón", Size = new Vector3(1.2f, 0.4f, 1.2f), Color = new Color(0.45f, 0.45f, 0.47f),
                                               Costs = new[] { new Cost(ItemDatabase.Piedra, 4), new Cost(ItemDatabase.Madera, 2) } } },
            { PieceType.Cama,  new PieceDef { Type = PieceType.Cama,  Name = "Cama",  Size = new Vector3(1.1f, 0.5f, 2.1f), Color = new Color(0.6f, 0.45f, 0.3f),
                                               Costs = new[] { new Cost(ItemDatabase.Madera, 4), new Cost(ItemDatabase.Fibra, 4) } } },
            { PieceType.Chacra, new PieceDef { Type = PieceType.Chacra, Name = "Chacra", Size = new Vector3(3f, 0.25f, 3f), Color = new Color(0.4f, 0.28f, 0.16f),
                                               Costs = new[] { new Cost(ItemDatabase.Madera, 4), new Cost(ItemDatabase.Fibra, 3) } } },
            { PieceType.Tumba, new PieceDef { Type = PieceType.Tumba, Name = "Tumba", Size = new Vector3(0.8f, 0.5f, 0.4f), Color = new Color(0.5f, 0.5f, 0.55f),
                                               Buildable = false } },
        };

        /// <summary>Piezas que aparecen en el modo construcción, en orden de tecla (1, 2, 3...).</summary>
        public static readonly PieceType[] BuildMenu = { PieceType.Piso, PieceType.Pared, PieceType.Techo, PieceType.Fogon, PieceType.Cama, PieceType.Chacra };

        public static PieceDef Get(PieceType t) => _defs[t];

        public static string CostText(PieceDef def)
        {
            var parts = new List<string>();
            foreach (Cost c in def.Costs) parts.Add($"{c.Amount} {ItemDatabase.NameOf(c.Item)}");
            return string.Join(", ", parts);
        }
    }
}
