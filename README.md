# KControl

Usa varios teclados físicos como mandos Xbox 360 independientes (un jugador por teclado),
pensado para jugar fighting games en local. Ver [CLAUDE.md](CLAUDE.md) para el diseño completo.

## Requisitos

| Qué | Para qué | Cómo verificar |
|---|---|---|
| .NET 10 SDK | Compilar | `dotnet --list-sdks` muestra `10.0.x` |
| Driver **Interception** | Saber de qué teclado viene cada tecla y bloquearla | `sc query keyboard` → `STATE: 4 RUNNING` |
| `interception.dll` (x64) en `lib\interception\x64\` | Librería para hablar con el driver | Al compilar aparece junto al `.exe` |
| Driver **ViGEmBus** (desde la Fase 3) | Crear los mandos Xbox 360 virtuales | Ver más abajo |

## Instalar Interception

> Es un driver de kernel que se mete entre tu teclado y Windows. Es muy usado y estable,
> pero por prudencia crea antes un **punto de restauración** de Windows.

1. Descarga `Interception.zip` de la última release: <https://github.com/oblitum/Interception/releases/latest>
2. Descomprímelo. Dentro hay:
   - `command line installer\install-interception.exe` → instalador del driver
   - `library\x64\interception.dll` → la librería que usa nuestra app
3. Abre una terminal **como administrador** en la carpeta `command line installer` y ejecuta:
   ```
   install-interception.exe /install
   ```
4. **Reinicia el PC** (el driver solo se carga al arrancar).
5. Copia `library\x64\interception.dll` a `C:\dev\KControl\lib\interception\x64\interception.dll`
   (esta carpeta está en `.gitignore`: la DLL no se sube al repo).

**Verificar:**
```powershell
sc.exe query keyboard     # debe decir STATE: 4 RUNNING
sc.exe query mouse        # Interception instala también el filtro de ratón
```

**Desinstalar** (si algún día hace falta): `install-interception.exe /uninstall` como admin y reiniciar.

Licencia: Interception es gratuito para uso no comercial. Si algún día se vende la app, hay que revisarlo.

## Instalar ViGEmBus (necesario a partir de la Fase 3)

1. Descarga el instalador `ViGEmBus_*_x64_x86_arm64.exe` de <https://github.com/nefarius/ViGEmBus/releases/latest>
2. Ejecútalo y sigue el asistente (normalmente no pide reinicio).

**Verificar:**
```powershell
Get-PnpDevice -FriendlyName "*Virtual Gamepad Emulation Bus*"   # Status debe ser OK
```
o en el *Administrador de dispositivos* → *Dispositivos del sistema* → "Nefarius Virtual Gamepad Emulation Bus".

> Nota: el autor de ViGEmBus lo dio por terminado (ya no recibe actualizaciones), pero sigue
> funcionando en Windows 10/11 y es lo que usan la mayoría de herramientas de este tipo.

## Compilar y probar

```powershell
dotnet build
dotnet test
dotnet run --project tools/KControl.Prototype
```

El prototipo tiene un modo por fase (sin argumento muestra un menú):

| Modo | Comando | Qué hace |
|---|---|---|
| Detección (Fase 1) | `-- detect` | Muestra `Teclado X presionó Y`. No bloquea nada. |
| Bloqueo (Fase 2) | `-- block` | El primer teclado en el que pulses queda bloqueado. |
| Mando (Fase 3) | `-- pad` | El primer teclado en el que pulses se bloquea y se convierte en un mando Xbox 360 (requiere ViGEmBus). |

Ejemplo: `dotnet run --project tools/KControl.Prototype -- pad`

**Tecla de pánico: `Ctrl + Alt + Esc`** en cualquier teclado (también el bloqueado) → suelta todo y sale.
`Ctrl+C` también sale.

**Atajos de Windows:** mientras mantienes **Ctrl, Alt o Win** en un teclado bloqueado/mando, ese teclado
vuelve a ser un teclado normal: `Alt+F4`, `Alt+Tab`, `Win+D`, `Alt+Enter`... funcionan siempre.

Es normal ver **más "teclados" que teclados físicos**: muchos teclados gaming exponen varias
interfaces de teclado (teclas normales, teclas multimedia, macros...). Pulsa una tecla en cada
teclado y fíjate qué número aparece: ese es el que importa.

## Estructura

```
KControl.sln
├── src/
│   ├── KControl.Core/      Modelos, mapeo, SOCD. Sin dependencias externas.
│   ├── KControl.Input/     Interception (P/Invoke): leer y bloquear teclas por dispositivo.
│   ├── KControl.Output/    ViGEm: mandos virtuales.
│   └── KControl.UI/        WPF.
├── tests/KControl.Core.Tests/
├── tools/KControl.Prototype/   Consola para las Fases 1–3.
└── lib/interception/x64/       interception.dll (no versionada)
```
