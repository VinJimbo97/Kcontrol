using KControl.Core.Output;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Exceptions;

namespace KControl.Output.ViGEm;

/// <summary>
/// <see cref="IVirtualControllerHost"/> sobre ViGEmBus.
/// </summary>
/// <remarks>
/// <para>
/// Cómo funciona ViGEmBus: es un driver de "bus virtual". Un bus es lo que en Windows
/// descubre dispositivos (el bus USB, por ejemplo, avisa "se enchufó algo"). ViGEmBus es un
/// bus falso: cuando le pedimos un mando, le dice a Windows "se acaba de enchufar un mando
/// Xbox 360", y Windows carga el driver oficial de Xbox (xusb22) como con uno real.
/// Por eso los juegos no notan la diferencia.
/// </para>
/// <para>
/// <see cref="ViGEmClient"/> abre un handle al bus. Si el proceso muere, Windows cierra ese
/// handle y el bus "desenchufa" todos los mandos que creamos: nunca quedan mandos fantasma.
/// </para>
/// </remarks>
public sealed class ViGEmControllerHost : IVirtualControllerHost
{
    private readonly ViGEmClient _client;

    /// <exception cref="VirtualControllerNotAvailableException">ViGEmBus no instalado o versión incompatible.</exception>
    public ViGEmControllerHost()
    {
        try
        {
            _client = new ViGEmClient();
        }
        catch (VigemBusNotFoundException ex)
        {
            throw new VirtualControllerNotAvailableException(
                "No se encontró el driver ViGEmBus. ¿Está instalado? (ver README.md).", ex);
        }
        catch (VigemBusVersionMismatchException ex)
        {
            throw new VirtualControllerNotAvailableException(
                "La versión de ViGEmBus instalada no es compatible. Instala la última (ver README.md).", ex);
        }
        catch (VigemBusAccessFailedException ex)
        {
            throw new VirtualControllerNotAvailableException(
                "No se pudo abrir el driver ViGEmBus (¿otra app lo está bloqueando?).", ex);
        }
    }

    public IVirtualController CreateXbox360Controller() =>
        new Xbox360VirtualController(_client.CreateXbox360Controller());

    public void Dispose() => _client.Dispose();
}
