namespace KControl.Core.Input;

/// <summary>Qué hacer con una tecla después de procesarla.</summary>
public enum InputDecision
{
    /// <summary>Dejarla pasar a Windows (y por tanto al juego) como si nada.</summary>
    Pass,

    /// <summary>Tragársela: Windows nunca la verá. Se usará desde la Fase 2.</summary>
    Block,
}
