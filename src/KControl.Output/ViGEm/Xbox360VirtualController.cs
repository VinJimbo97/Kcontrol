using System.Runtime.CompilerServices;
using KControl.Core.Output;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;
using Nefarius.ViGEm.Client.Targets.Xbox360.Exceptions;

namespace KControl.Output.ViGEm;

/// <summary>
/// Mando Xbox 360 virtual de ViGEm.
/// </summary>
/// <remarks>
/// <para>
/// Un mando de Xbox 360 manda su estado como un "informe" (report): 16 bits de botones
/// (1 bit por botón: Up = bit 0, Down = bit 1, ..., Y = bit 15), 2 gatillos de 0–255 y 4 ejes
/// de los sticks. Guardamos ese estado aquí como un <c>ushort</c> + 2 bytes, y en
/// <see cref="SubmitReport"/> lo enviamos entero. Cambiar un botón es solo una operación de bits.
/// </para>
/// <para>
/// Los gatillos (LT/RT) son analógicos; desde un teclado los tratamos como digitales: 0 o 255.
/// </para>
/// </remarks>
internal sealed class Xbox360VirtualController : IVirtualController
{
    // Tabla precalculada ControllerButton → bit del informe. 0 = no es un botón digital (gatillo).
    private static readonly ushort[] ButtonBits = BuildButtonBits();

    private readonly IXbox360Controller _pad;
    private ushort _buttons;
    private byte _leftTrigger;
    private byte _rightTrigger;
    private byte _stick; // bits: 1 = arriba, 2 = abajo, 4 = izquierda, 8 = derecha
    private bool _connected;

    public Xbox360VirtualController(IXbox360Controller pad)
    {
        _pad = pad;
        // Por defecto la librería envía un informe en CADA Set...(); lo desactivamos para
        // controlar nosotros cuándo se envía (una vez por tecla, con todo el estado).
        _pad.AutoSubmitReport = false;
    }

    public int PlayerIndex
    {
        get
        {
            if (!_connected) return -1;
            try
            {
                return _pad.UserIndex;
            }
            catch (Xbox360UserIndexNotReportedException)
            {
                return -1; // Windows aún no le ha asignado número de jugador
            }
        }
    }

    public void Connect()
    {
        _pad.Connect();
        _connected = true;
        SubmitReport(); // estado inicial: todo suelto
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public bool SetButton(ControllerButton button, bool pressed)
    {
        switch (button)
        {
            case ControllerButton.LeftTrigger:
                return SetTrigger(ref _leftTrigger, pressed);
            case ControllerButton.RightTrigger:
                return SetTrigger(ref _rightTrigger, pressed);
            case ControllerButton.LeftStickUp:
                return SetStickBit(1, pressed);
            case ControllerButton.LeftStickDown:
                return SetStickBit(2, pressed);
            case ControllerButton.LeftStickLeft:
                return SetStickBit(4, pressed);
            case ControllerButton.LeftStickRight:
                return SetStickBit(8, pressed);
        }

        var bit = ButtonBits[(int)button];
        var updated = pressed ? (ushort)(_buttons | bit) : (ushort)(_buttons & ~bit);
        if (updated == _buttons) return false;
        _buttons = updated;
        return true;
    }

    public bool ReleaseAll()
    {
        var changed = _buttons != 0 || _leftTrigger != 0 || _rightTrigger != 0 || _stick != 0;
        _buttons = 0;
        _leftTrigger = 0;
        _rightTrigger = 0;
        _stick = 0;
        return changed;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public void SubmitReport()
    {
        if (!_connected) return;
        _pad.SetButtonsFull(_buttons);
        _pad.SetSliderValue(Xbox360Slider.LeftTrigger, _leftTrigger);
        _pad.SetSliderValue(Xbox360Slider.RightTrigger, _rightTrigger);
        _pad.SetAxisValue(Xbox360Axis.LeftThumbX, StickAxis(negative: (_stick & 4) != 0, positive: (_stick & 8) != 0));
        _pad.SetAxisValue(Xbox360Axis.LeftThumbY, StickAxis(negative: (_stick & 2) != 0, positive: (_stick & 1) != 0));
        _pad.SubmitReport();
    }

    public void Dispose()
    {
        if (!_connected) return;
        _connected = false;
        try
        {
            _pad.Disconnect(); // el mando desaparece de Windows ("se desenchufa")
        }
        catch (Exception)
        {
            // Si el bus ya se cerró, el mando ya no existe: nada que hacer.
        }
    }

    private bool SetStickBit(byte bit, bool pressed)
    {
        var updated = pressed ? (byte)(_stick | bit) : (byte)(_stick & ~bit);
        if (updated == _stick) return false;
        _stick = updated;
        return true;
    }

    /// <summary>
    /// Un eje del stick: -32768..32767 (en XInput, Y positivo = arriba). Las dos a la vez = centro; el SOCD
    /// ya lo resolvió el router si vienen de la cruceta.
    /// </summary>
    private static short StickAxis(bool negative, bool positive) =>
        negative == positive ? (short)0 : negative ? short.MinValue : short.MaxValue;

    private static bool SetTrigger(ref byte trigger, bool pressed)
    {
        var value = pressed ? byte.MaxValue : byte.MinValue;
        if (trigger == value) return false;
        trigger = value;
        return true;
    }

    private static ushort[] BuildButtonBits()
    {
        var bits = new ushort[Enum.GetValues<ControllerButton>().Length];
        bits[(int)ControllerButton.DPadUp] = Xbox360Button.Up.Value;
        bits[(int)ControllerButton.DPadDown] = Xbox360Button.Down.Value;
        bits[(int)ControllerButton.DPadLeft] = Xbox360Button.Left.Value;
        bits[(int)ControllerButton.DPadRight] = Xbox360Button.Right.Value;
        bits[(int)ControllerButton.Start] = Xbox360Button.Start.Value;
        bits[(int)ControllerButton.Back] = Xbox360Button.Back.Value;
        bits[(int)ControllerButton.LeftThumb] = Xbox360Button.LeftThumb.Value;
        bits[(int)ControllerButton.RightThumb] = Xbox360Button.RightThumb.Value;
        bits[(int)ControllerButton.LeftShoulder] = Xbox360Button.LeftShoulder.Value;
        bits[(int)ControllerButton.RightShoulder] = Xbox360Button.RightShoulder.Value;
        bits[(int)ControllerButton.Guide] = Xbox360Button.Guide.Value;
        bits[(int)ControllerButton.A] = Xbox360Button.A.Value;
        bits[(int)ControllerButton.B] = Xbox360Button.B.Value;
        bits[(int)ControllerButton.X] = Xbox360Button.X.Value;
        bits[(int)ControllerButton.Y] = Xbox360Button.Y.Value;
        return bits;
    }
}
