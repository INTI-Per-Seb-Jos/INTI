using System;
using System.IO;
using UnityEngine;

namespace INTI.Tools
{
    /// <summary>
    /// Sprint 18: registro de la sesión para la prueba de los 30 minutos.
    /// Lo escribe el anfitrión en:  [persistentDataPath]/playtest/sesion_AAAA-MM-DD_HH-mm.txt
    /// Anota: quién se une, primer contacto con la tribu, cada hecho que la tribu recuerda,
    /// cada cambio de actitud, muertes, asaltos y las opiniones del formulario (F2).
    /// Con ese archivo se responde la pregunta del GDD: ¿en 30 minutos el jugador nota
    /// que la tribu lo trata distinto según lo que hizo?
    /// </summary>
    public static class PlaytestLog
    {
        private static string _path;
        private static float _startTime = -1f;

        public static string Folder => Path.Combine(Application.persistentDataPath, "playtest");
        public static string CurrentFile => _path;

        public static void Event(string text)
        {
            try
            {
                EnsureFile();
                float t = Time.realtimeSinceStartup - _startTime;
                string line = $"[{(int)(t / 60):00}:{(int)(t % 60):00}] {text}";
                File.AppendAllText(_path, line + Environment.NewLine);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PlaytestLog] " + e.Message);
            }
        }

        public static void Feedback(string player, string text)
        {
            Event($"OPINIÓN de {player}:{Environment.NewLine}{text}{Environment.NewLine}----");
        }

        private static void EnsureFile()
        {
            if (_path != null) return;
            Directory.CreateDirectory(Folder);
            _path = Path.Combine(Folder, $"sesion_{DateTime.Now:yyyy-MM-dd_HH-mm}.txt");
            _startTime = Time.realtimeSinceStartup;
            File.AppendAllText(_path, $"INTI · registro de playtest · {DateTime.Now:yyyy-MM-dd HH:mm}{Environment.NewLine}{Environment.NewLine}");
        }
    }
}
