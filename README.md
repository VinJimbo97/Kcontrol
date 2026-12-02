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

## La app (Fase 5)

```powershell
dotnet run --project src/KControl.UI
```

- **Jugadores:** «Asignar teclado» → pulsa una tecla en el teclado de ese jugador. Elige su perfil en el desplegable.
  El mando dibujado se ilumina al pulsar.
- **Perfiles:** crea, duplica, borra y edita perfiles. «+ Tecla» y pulsas la tecla (en cualquier teclado).
  Los cambios se aplican a los jugadores que usan ese perfil al pulsar «Guardar».
- **Teclados:** lista de lo que ve Interception; la fila se enciende al pulsar una tecla en ese teclado.
- **`Ctrl + Alt + F12`** (en cualquier teclado, también dentro del juego): activa / pausa el modo juego.
  Pausado = todos los teclados vuelven a ser teclados. Suena un aviso al cambiar.
- **`Ctrl + Alt + Esc`**: pánico (suelta todo y pausa). `Ctrl + Alt + F12` para volver.
- La **X** de la ventana la oculta en la bandeja del sistema (icono verde = activo, gris = pausado).
  Para cerrar del todo: clic derecho en el icono → **Salir**.
- Solo puede haber **una** copia abierta. No ejecutes a la vez la app y el prototipo de consola
  (los dos capturarían cada tecla).
- Errores: `%APPDATA%\KControl\kcontrol.log`.
- **Para jugar, usa Release** (más rápido): `dotnet run -c Release --project src/KControl.UI`.
- **Si se desenchufa el teclado de un jugador:** sus botones se sueltan solos y su mando virtual **sigue
  conectado** (el juego no pierde al jugador). Al volver a enchufarlo se reasigna solo, salvo que haya dos
  teclados idénticos en juego: entonces usa «Asignar teclado».
- **Jugadores recordados:** la app guarda en `players.json` (junto a los perfiles, en `%APPDATA%\KControl` o en
  `Data\` si es portable) qué teclado y qué perfil tenía cada jugador. Al volver a abrirla, los reasigna solos
  si no hay dudas: ese teclado está enchufado y no hay otro idéntico (mismo modelo/puerto). Si no, «Asignar teclado».
- Si un teclado no vuelve a aparecer tras muchas desconexiones, reinicia el PC (bug conocido de Interception).

## Medir la latencia (Fase 6)

```powershell
dotnet run -c Release --project tools/KControl.Bench
```

Mide por separado nuestro código y el driver ViGEm (no toca los teclados). En el PC de desarrollo:
el router tarda ~60 ns por tecla y ViGEm ~12–19 µs de mediana, así que casi toda la latencia es del driver.

## Paquetes: instalador y portable (Fase 7)

```powershell
powershell -ExecutionPolicy Bypass -File build\package.ps1
```

Genera en `artifacts\`:

| Archivo | Para qué |
|---|---|
| `KControl-<versión>-setup.exe` | Instalador: copia la app a Program Files, crea accesos directos, opción «Iniciar con Windows», e **instala los drivers que falten** (ViGEmBus con su asistente; Interception y luego pide reiniciar). |
| `KControl-<versión>-portable.zip` | Descomprimir donde quieras (también un pendrive) y abrir `KControl.exe`. Los perfiles se guardan en `Data\` junto al .exe. Si falta un driver, la propia app ofrece instalarlo desde `Drivers\`. |

- Ninguno necesita tener .NET instalado (va dentro del .exe: *self-contained single-file*, ~74 MB).
- `interception.dll` va **aparte**, junto al .exe (lo exige su licencia LGPL-3.0).
- El script descarga los drivers solo (`build\get-drivers.ps1` → `lib\`), pasa los tests y necesita
  [Inno Setup 6](https://jrsoftware.org/isinfo.php) para el instalador (`winget install JRSoftware.InnoSetup`;
  sin él: `-SkipInstaller`).
- La versión se cambia en `Directory.Build.props` (`<Version>`).
- **Licencia:** Interception es gratuito solo para uso **no comercial**. Ver `THIRD-PARTY-NOTICES.txt`.

## Compilar y probar

```powershell
dotnet build
dotnet test
dotnet run --project tools/KControl.Prototype
```

En Linux/macOS se puede compilar y pasar los tests (no ejecutar la app):
`dotnet build KControl.sln -p:EnableWindowsTargeting=true` y `dotnet test tests/KControl.Core.Tests -p:EnableWindowsTargeting=true`.

**CI:** cada push a `main`/`mejoras` y cada pull request compila la solución y pasa los tests en
`windows-latest` (`.github/workflows/ci.yml`). No necesita los drivers.

El prototipo tiene un modo por fase (sin argumento muestra un menú):

| Modo | Comando | Qué hace |
|---|---|---|
| Detección (Fase 1) | `-- detect` | Muestra `Teclado X presionó Y`. No bloquea nada. |
| Bloqueo (Fase 2) | `-- block` | El primer teclado en el que pulses queda bloqueado. |
| Mandos (Fases 3–4) | `-- pad` | Cada teclado en el que pulses se bloquea y se convierte en un mando Xbox 360 (hasta 4), según los perfiles JSON. Requiere ViGEmBus. |

Ejemplo: `dotnet run --project tools/KControl.Prototype -- pad`

**Tecla de pánico: `Ctrl + Alt + Esc`** en cualquier teclado (también el bloqueado) → suelta todo y sale.
`Ctrl+C` también sale.

**Atajos de Windows:** mientras mantienes **Ctrl, Alt o Win** en un teclado bloqueado/mando, ese teclado
vuelve a ser un teclado normal: `Alt+F4`, `Alt+Tab`, `Win+D`, `Alt+Enter`... funcionan siempre.

Es normal ver **más "teclados" que teclados físicos**: muchos teclados gaming exponen varias
interfaces de teclado (teclas normales, teclas multimedia, macros...). Pulsa una tecla en cada
teclado y fíjate qué número aparece: ese es el que importa.

## Perfiles

Cada perfil es un archivo `.json` en `%APPDATA%\KControl\profiles\` (pega esa ruta en el Explorador).
La primera vez se crea `fighting-wasd.json`. El **mando 1** usa el primer perfil (orden alfabético),
el **mando 2** el segundo, etc.; si hay menos perfiles que mandos, se repite el primero.

```jsonc
{
  "name": "Fighting (WASD)",
  "allowWindowsShortcuts": true,          // Ctrl/Alt/Win sin asignar = atajos de Windows
  "socd": {
    "horizontal": "Neutral",              // Izq.+Der.:  "Neutral" (ninguna) o "LastWins" (gana la última)
    "vertical": "PositivePriority"        // Arr.+Abajo: igual, o "NegativePriority"/"PositivePriority" (gana abajo/arriba)
  },
  "directionsOutput": "DPad",             // "DPad" (cruceta), "LeftStick" (stick izquierdo) o "Both" (los dos)
  "bindings": [
    { "key": "W", "button": "DPadUp" },
    { "key": "A", "button": "DPadLeft" }
    // ...
  ]
}
```

- **Teclas** (por posición física, como en un teclado QWERTY inglés): `A`–`Z`, `0`–`9`, `Space`, `Enter`,
  `Backspace`, `Tab`, `Esc`, `LeftShift`, `LeftCtrl`, `LeftAlt`, `Up`/`Down`/`Left`/`Right`, `Numpad0`–`Numpad9`,
  `F1`–`F12`, `Semicolon` (la Ñ), `Comma`, `Period`, `Slash`, `IntlBackslash` (la tecla `< >`)...
  Si no sabes el nombre, usa el modo `detect`: muestra el nombre de cada tecla que pulses.
- **Botones:** `DPadUp`, `DPadDown`, `DPadLeft`, `DPadRight`, `A`, `B`, `X`, `Y`, `LeftShoulder`, `RightShoulder`,
  `LeftTrigger`, `RightTrigger`, `Back`, `Start`, `LeftThumb`, `RightThumb`, `Guide`, y el stick izquierdo al tope:
  `LeftStickUp`, `LeftStickDown`, `LeftStickLeft`, `LeftStickRight`.
- **SOCD** (dos direcciones opuestas a la vez), por eje: `Neutral` (ninguna), `LastWins` (gana la última),
  `NegativePriority` (gana izquierda/abajo) o `PositivePriority` (gana derecha/arriba). Estilo Hitbox:
  horizontal `Neutral` y vertical `PositivePriority`.
- **`directionsOutput`**: a dónde van las direcciones ya resueltas por SOCD. Algunos juegos o menús solo leen
  el stick; con `Both` funciona en los dos casos. Si no se escribe, `DPad`.
- Una tecla solo puede tener un botón; un botón sí puede tener varias teclas.
- Si un perfil tiene errores, el prototipo los muestra al arrancar y lo ignora.

## Estructura

```
KControl.sln
├── src/
│   ├── KControl.Core/      Modelos, mapeo, SOCD. Sin dependencias externas.
│   ├── KControl.Input/     Interception (P/Invoke): leer y bloquear teclas por dispositivo.
│   ├── KControl.Output/    ViGEm: mandos virtuales.
│   └── KControl.UI/        WPF.
├── tests/KControl.Core.Tests/
├── .github/workflows/ci.yml    CI (build + tests en Windows)
├── tools/KControl.Prototype/   Consola para las Fases 1–3.
└── lib/interception/x64/       interception.dll (no versionada)
```
