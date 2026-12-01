using KControl.Core.Input;
using KControl.Core.Mapping;
using KControl.Core.Output;
using KControl.Core.Profiles;

namespace KControl.Core.Tests.Mapping;

/// <summary>
/// Comprueba la regla del CLAUDE.md "sin crear objetos por cada tecla" de forma objetiva:
/// <see cref="GC.GetAllocatedBytesForCurrentThread"/> cuenta los bytes que este hilo pidió al GC.
/// Si el camino caliente crea aunque sea un objeto por tecla, el test lo detecta.
/// </summary>
public class HotPathAllocationTests
{
    private static readonly KeyEvent[] Sequence = BuildSequence();

    private static KeyEvent[] BuildSequence()
    {
        // Juego normal: caminar, saltar, golpes, SOCD (A+D), repeticiones, tecla sin botón y atajo Alt+Tab.
        ushort[] keys = [0x20, 0x1E, 0x11, 0x24, 0x25, 0x16, 0x2C, 0x38, 0x0F];
        var list = new List<KeyEvent>();
        foreach (var key in keys)
        {
            list.Add(new KeyEvent(1, key, KeyFlags.None, 0));
            list.Add(new KeyEvent(1, key, KeyFlags.None, 0)); // repetición
            list.Add(new KeyEvent(5, key, KeyFlags.None, 0)); // otro jugador
        }
        foreach (var key in keys)
        {
            list.Add(new KeyEvent(1, key, KeyFlags.Up, 0));
            list.Add(new KeyEvent(5, key, KeyFlags.Up, 0));
        }
        list.Add(new KeyEvent(3, 0x11, KeyFlags.None, 0)); // teclado sin perfil
        list.Add(new KeyEvent(3, 0x11, KeyFlags.Up, 0));
        return list.ToArray();
    }

    private static long MeasureAllocatedBytes(Action action)
    {
        action(); // la primera vez el JIT sí asigna memoria: no cuenta
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Fact]
    public void InputRouter_Process_AllocatesNothing()
    {
        var router = new InputRouter();
        router.Assign(1, DefaultProfiles.FightingWasd(), new NullVirtualController());
        router.Assign(5, DefaultProfiles.FightingWasd(), new NullVirtualController());

        var bytes = MeasureAllocatedBytes(() =>
        {
            for (var i = 0; i < 1000; i++)
            {
                foreach (var e in Sequence) router.Process(e, out _);
            }
        });

        Assert.Equal(0, bytes);
    }

    [Fact]
    public void KeyBlocker_Process_AllocatesNothing()
    {
        var blocker = new KeyBlocker();
        blocker.SetBlocked(1, true);

        var bytes = MeasureAllocatedBytes(() =>
        {
            for (var i = 0; i < 1000; i++)
            {
                foreach (var e in Sequence) blocker.Process(e, out _);
            }
        });

        Assert.Equal(0, bytes);
    }

    [Fact]
    public void HotkeyDetector_AllocatesNothing()
    {
        var detector = new CtrlAltHotkeyDetector(CtrlAltHotkeyDetector.Esc);

        var bytes = MeasureAllocatedBytes(() =>
        {
            for (var i = 0; i < 1000; i++)
            {
                foreach (var e in Sequence) detector.Process(e);
            }
        });

        Assert.Equal(0, bytes);
    }

    [Fact]
    public void WarmUp_RunsWithoutErrors()
    {
        InputRouter.WarmUp();
    }
}
