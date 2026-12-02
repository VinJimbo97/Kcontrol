using CommunityToolkit.Mvvm.ComponentModel;
using KControl.Core.Output;

namespace KControl.UI.ViewModels;

/// <summary>Qué botones del mando están pulsados, para dibujar el mando en la tarjeta del jugador.</summary>
public sealed class ButtonStatesViewModel : ObservableObject
{
    private ControllerButtonSet _set;

    public void Update(ControllerButtonSet set)
    {
        if (set == _set) return;
        _set = set;
        OnPropertyChanged(string.Empty); // "" = refrescar TODAS las propiedades de una vez
    }

    // La tarjeta dibuja una sola cruz: se enciende con la cruceta o con el stick izquierdo.
    public bool Up => _set.Contains(ControllerButton.DPadUp) || _set.Contains(ControllerButton.LeftStickUp);
    public bool Down => _set.Contains(ControllerButton.DPadDown) || _set.Contains(ControllerButton.LeftStickDown);
    public bool Left => _set.Contains(ControllerButton.DPadLeft) || _set.Contains(ControllerButton.LeftStickLeft);
    public bool Right => _set.Contains(ControllerButton.DPadRight) || _set.Contains(ControllerButton.LeftStickRight);
    public bool A => _set.Contains(ControllerButton.A);
    public bool B => _set.Contains(ControllerButton.B);
    public bool X => _set.Contains(ControllerButton.X);
    public bool Y => _set.Contains(ControllerButton.Y);
    public bool LB => _set.Contains(ControllerButton.LeftShoulder);
    public bool RB => _set.Contains(ControllerButton.RightShoulder);
    public bool LT => _set.Contains(ControllerButton.LeftTrigger);
    public bool RT => _set.Contains(ControllerButton.RightTrigger);
    public bool Back => _set.Contains(ControllerButton.Back);
    public bool Start => _set.Contains(ControllerButton.Start);
    public bool LS => _set.Contains(ControllerButton.LeftThumb);
    public bool RS => _set.Contains(ControllerButton.RightThumb);
    public bool Guide => _set.Contains(ControllerButton.Guide);
}
