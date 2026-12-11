using INTI.Player;

namespace INTI.World
{
    /// <summary>
    /// Algo con lo que el jugador interactúa con la tecla E (árbol, roca, fogón, cama, tumba...).
    /// Debe estar en un NetworkBehaviour para que el servidor lo encuentre.
    /// </summary>
    public interface IInteractable
    {
        /// <summary>Texto que se muestra al mirarlo, ej. "Talar árbol". Vacío = no se puede usar ahora.</summary>
        string GetPrompt(PlayerInteractor who);

        /// <summary>Se ejecuta SOLO en el servidor, ya validada la distancia.</summary>
        void ServerInteract(PlayerInteractor who);
    }
}
