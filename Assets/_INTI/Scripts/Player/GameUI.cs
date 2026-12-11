namespace INTI.Player
{
    /// <summary>
    /// Estado compartido de la interfaz local. Si hay un menú abierto (inventario),
    /// la cámara no bloquea el cursor y no se ataca ni se construye.
    /// </summary>
    public static class GameUI
    {
        public static bool MenuOpen;
    }
}
