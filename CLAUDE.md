# App de teclados como controles (multi-teclado para fighting games)

## Qué es este proyecto

App de escritorio para Windows que permite usar **varios teclados físicos como jugadores distintos**.
Windows mezcla todos los teclados en un solo flujo de input, así que los juegos ven "un solo teclado".
Esta app identifica de qué teclado viene cada tecla, la bloquea y la convierte en un **control Xbox 360 virtual**.
Así, el juego ve "Control 1" y "Control 2", y cada jugador puede usar **las mismas teclas** (ej. WASD) sin conflicto.

Caso de uso principal: jugar fighting games en local con amigos, cada uno con su teclado.

## Idea clave del diseño

El mapeo se guarda por **(teclado, tecla)**, nunca solo por tecla:

```
(Teclado 1, "A") → Control virtual 1, Izquierda
(Teclado 2, "A") → Control virtual 2, Izquierda   ← sin conflicto
```

- Cada perfil es un entorno aislado: su propio teclado (`DeviceId`), su propio control virtual y su propio diccionario de teclas.
- La validación de teclas repetidas se hace **solo dentro de un mismo perfil**, nunca entre perfiles.

## Stack

| Pieza | Elección |
|---|---|
| Lenguaje / runtime | C# · .NET 10 (LTS) |
| Captura + bloqueo de teclados | Driver **Interception** con **P/Invoke propio** (`[LibraryImport]`) a `interception.dll` — ver `src/KControl.Input/Interception/`. La DLL va en `lib/interception/x64/` (no versionada). |
| Controles virtuales | **ViGEmBus** + NuGet `Nefarius.ViGEm.Client`, emulando Xbox 360 (XInput, máx. 4 controles) |
| UI | WPF |
| Persistencia de perfiles | JSON con `System.Text.Json` |
| Tests | xUnit |

Requisitos en la máquina de desarrollo: ViGEmBus instalado, Interception instalado (como admin + reinicio).

## Estructura de la solución

```
KControl.sln
├── src/
│   ├── KControl.Core/     → Perfiles, mapeo (teclado, tecla) → botón, SOCD. SIN dependencias externas.
│   ├── KControl.Input/    → Todo lo de Interception (leer y bloquear teclas por dispositivo).
│   ├── KControl.Output/   → Todo lo de ViGEm (crear controles virtuales, presionar botones).
│   └── KControl.UI/       → WPF: pantallas, bandeja del sistema, atajos globales.
├── tests/
│   └── KControl.Core.Tests/  → xUnit sobre Core.
└── tools/
    └── KControl.Prototype/   → Consola para pruebas rápidas (Fase 1–3).
```

Reglas de dependencias:
- `Core` no referencia a nadie.
- `Input` y `Output` referencian solo a `Core` (implementan interfaces definidas en Core, ej. `IInputSource`, `IVirtualController`).
- `UI` orquesta todo.

## Fases del proyecto

- [x] **Fase 0 · Preparación**: repo Git, solución con la estructura de arriba, drivers instalados. *(Interception y ViGEmBus instalados.)*
- [x] **Fase 1 · Detección**: prototipo de consola que liste los teclados y muestre `Teclado X presionó Y`. *(Confirmado por el usuario: notebook = Teclado 1, USB = Teclado 5.)*
- [x] **Fase 2 · Bloqueo**: bloquear solo las teclas del teclado 2. Incluir **tecla de pánico** que libere todo. *(Confirmado por el usuario: bloqueo, pánico y Ctrl+C funcionan.)*
- [x] **Fase 3 · Control virtual**: crear un Xbox 360 virtual y mapear WASD → D-pad (hardcodeado). Probar en `joy.cpl` y en un juego real. *(Confirmado por el usuario: joy.cpl, 2 teclados → 2 mandos, Guilty Gear Strive vía Steam, atajos de Windows.)*
- [x] **Fase 4 · Motor de perfiles**: modelo `Perfil`, JSON, mapeo por (DeviceId, tecla), validación intra-perfil, **SOCD** configurable. *(Confirmado por el usuario.)*
- [x] **Fase 5 · UI**: lista de dispositivos, asignación "presiona una tecla en tu teclado", remapeo, bandeja, atajo de activar/pausar. *(Confirmado por el usuario.)*
- [x] **Fase 6 · Optimización y pruebas**: medir latencia, tests de mapeo/SOCD, pruebas de desconexión/reconexión. *(Confirmado por el usuario.)*
- [ ] **Fase 7 · Empaquetado**: instalador que verifique ViGEmBus e Interception. *(Hecho `build\package.ps1` → setup.exe (Inno Setup) + portable.zip; portable probado arrancando desde el zip. Falta que el usuario pruebe el instalador.)*

**Fase actual: Fase 7 (pendiente de prueba del instalador por el usuario).**

Decisiones tomadas:
- Código de tecla = scan code con prefijo (`0x001E` = A, `0xE048` = Flecha arriba). Ver `KeyCodes` en Core. Es una posición física, no depende del idioma del teclado.
- Las teclas viajan como `struct KeyEvent` (sin asignaciones en el camino caliente); el handler recibe `in KeyEvent` y devuelve `Pass`/`Block`.
- El hilo de input reenvía la tecla ante cualquier excepción del handler y quita el filtro en `finally`.
- Bloqueo sin teclas pegadas: la liberación de una tecla (y su auto-repetición) recibe SIEMPRE la misma decisión que su pulsación (`KeyBlocker`).
- Atajos de Windows en teclados-mando (pedido por el usuario tras probar Guilty Gear Strive): Ctrl, Alt y Win (izq./der.) nunca se bloquean, y mientras uno está mantenido el teclado vuelve a ser teclado (Alt+F4, Alt+Tab, Win+D, Alt+Enter...). Si un perfil mapea una de esas teclas a un botón, deja de ser atajo SOLO en ese teclado (`CompiledProfile.ShortcutModifiers` → `KeyBlocker.SetShortcutModifiers(device, ...)`); `allowWindowsShortcuts: false` los quita todos. Un atajo no cuenta como "pulsa una tecla para elegir teclado".
- Pánico = Ctrl+Alt+Esc en un mismo teclado (cualquiera, también el bloqueado); se revisa antes de decidir el bloqueo y el Esc se consume.
- Mando virtual: estado propio (`ushort` de botones + 2 bytes de gatillos) enviado con `SetButtonsFull` + `SubmitReport`, `AutoSubmitReport = false`. Gatillos tratados como digitales (0/255). Solo mueven el mando las teclas que el `KeyBlocker` bloqueó (pulsación/liberación siempre en pareja).
- Latencia medida desde que llega la tecla a nuestro proceso (`KeyEvent.Timestamp`) hasta después de `SubmitReport`.
  - Primera medición (1 mando, 54 cambios de botón, build Debug): mín 19,6 µs · mediana 142,8 µs · máx 11 535 µs (un solo pico, probablemente arranque en frío: JIT / primera llamada al driver). Revisar en la Fase 6 (warm-up, build Release, `SubmitReport` por separado).
- Modo `pad` multi-jugador: cada teclado que pulsa una tecla se une como mando siguiente (máx. 4). `InputRouter.IdentifyNewKeyboards` reserva (bloquea) el teclado y lo informa; el hilo principal conecta el mando (tarda ms) y llama a `Assign`. Mando N usa el perfil N (orden alfabético de archivo; si faltan, el primero).
- `0xE02A` / `0xE036` son "FakeShift" (PrintScreen y otras teclas los envían antes de su código real): `ProfileValidator` rechaza asignarlos.
- Fase 4 · perfiles:
  - Perfiles JSON en `%APPDATA%\KControl\profiles\*.json` (se crea `fighting-wasd.json` si no hay ninguno). Teclas por nombre de `KeyCodes` ("W", "Up", "Numpad8") o hex ("0xE048"); enums como texto; se permiten comentarios y comas finales.
  - El perfil NO guarda el teclado: se asigna en ejecución con "pulsa una tecla". Un mismo perfil puede usarse en varios teclados.
  - Validación solo intra-perfil: tecla desconocida, tecla repetida (también escrita distinto: "w"/"W"/"0x11"), FakeShift, sin teclas, sin nombre. Dos teclas → mismo botón SÍ se permite (contador por botón).
  - Teclas sin botón en un teclado-mando: se bloquean (no llegan al juego) salvo atajos.
  - SOCD por eje (`socd.horizontal` / `socd.vertical`): `Neutral` (por defecto), `LastWins`, `NegativePriority` (gana izquierda/abajo) o `PositivePriority` (gana derecha/arriba; "gana arriba" estilo Hitbox = vertical `PositivePriority`).
  - `InputRouter` protege su estado con `System.Threading.Lock` (Process en el hilo de input; Assign/Unassign/Enabled desde la UI). Compilar perfiles y conectar mandos se hace fuera del lock.
  - Las auto-repeticiones no tocan el mando (`KeyBlocker.Process(..., out isRepeat)`).
- Fase 5 · UI (WPF):
  - Tema Fluent de WPF (`PresentationFramework.Fluent`, sigue claro/oscuro del sistema). Colores del tema SIEMPRE con `DynamicResource`. MVVM con CommunityToolkit.Mvvm (propiedades parciales `[ObservableProperty]`, `[RelayCommand]`).
  - `Services/KControlEngine`: une Interception + ViGEm + `InputRouter`; manda `EngineEvent` (struct) por un `Channel` acotado (1024, `DropOldest`) que la UI vacía con `TryRead` en un `DispatcherTimer` de 16 ms (`MainViewModel.DrainEngineEvents`). Nunca `await ReadAsync`: con un lector esperando, cada `TryWrite` despertaría a la UI desde el hilo de input. La actividad de cada teclado no pasa por el canal: marca de tiempo por teclado (`GetLastKeyTimestamp`). Jugador = slot 0–3 con su mando; al quitar el teclado el mando se desconecta y se crea uno nuevo.
  - Atajo global Ctrl+Alt+F12 = activar/pausar, detectado en `InputRouter` (nivel driver: funciona con el juego en pantalla completa). Pánico pausa; Ctrl+Alt+F12 reactiva.
  - `InputRouter.CaptureNextKey`: "pulsa la tecla para este botón" (cualquier teclado, cualquier tecla incl. modificadores; se consume con `forceBlock`). La identificación de teclado también funciona en pausa.
  - Bandeja: NotifyIcon de WinForms (`UseWindowsForms`, usings de WinForms quitados para no chocar con WPF), icono dibujado con GDI+ (verde/gris/rojo). La X oculta; "Salir" cierra. Instancia única con `Mutex` `Local\KControl.SingleInstance`.
  - Log en `%APPDATA%\KControl\kcontrol.log`.
- Fase 6 · latencia y robustez:
  - `tools/KControl.Bench` (Release) en la máquina del usuario: router ≈ 56–72 ns/tecla y 0 GCs; canal ≈ 35 ns; ViGEm `SubmitReport` mediana ≈ 12–19 µs, p99 67–330 µs, máx hasta ~3 ms (varía entre ejecuciones). Conclusión: >99 % de la latencia es el driver ViGEm; nuestro código es despreciable.
  - El pico de ~11 ms de la Fase 3 era arranque en frío (JIT). Ahora: `InputRouter.WarmUp()` + `RuntimeHelpers.PrepareMethod` de los P/Invoke de Interception y de `OnKey` antes de capturar. `[MethodImpl(AggressiveOptimization)]` en los métodos calientes (compilan directo a código optimizado, sin pasar por Tier0).
  - `PowerThrottling` (KControl.Input/Windows): opt-out de EcoQoS para proceso e hilo de input. `GCLatencyMode.SustainedLowLatency`.
  - Prioridad: solo el hilo de input sube (`ThreadScheduling`: `THREAD_PRIORITY_TIME_CRITICAL` + MMCSS "Games"); el proceso queda en Normal (con High, la UI y el GC competían con el juego). Lo conseguido se registra en el log.
  - Tests `HotPathAllocationTests`: `InputRouter.Process`, `KeyBlocker.Process` y `CtrlAltHotkeyDetector.Process` asignan 0 bytes.
  - Errores del hilo de input: `InterceptionInputSource` cuenta las excepciones del handler (la tecla pasa a Windows) y la UI las avisa (mensaje + log).
  - Interception usa un contexto aparte para `GetKeyboards` (la consulta periódica no compite con `Receive` del hilo de input).
  - Desconexión: la UI llama `KControlEngine.CheckDevices()` cada 0,5 s → `DeviceReconciler`. Todo teclado desaparecido (o cuyo número ahora es de otro HardwareId) pasa por `InputRouter.ForgetDevice`: olvida sus teclas mantenidas (el "soltó" nunca llegará). Teclado perdido (o su número ocupado por OTRO HardwareId) → `router.Unassign` (suelta botones) pero el MANDO SIGUE CONECTADO. Reconexión automática solo si es inequívoca: mismo HardwareId, teclado recién aparecido (no estaba en la lista anterior) y un único jugador esperando / un único candidato.
- Mejoras posteriores (rama `mejoras`):
  - Guardado atómico (`Core/IO/AtomicFile`: `.tmp` + `File.Move`) para perfiles y `players.json`. `kcontrol.log` rota al pasar de 1 MB.
  - `AssignPlayer` conecta el mando ANTES de quitarle el teclado a otro jugador: si ViGEm falla, nada cambia.
  - Direcciones al stick (`Profile.DirectionsOutput`: `DPad` por defecto, `LeftStick`, `Both`). El router aplica SOCD y luego copia las direcciones a la cruceta y/o al stick. Botones `LeftStickUp/Down/Left/Right` asignables a teclas (se suman, sin SOCD propio). `Xbox360VirtualController` los manda con `SetAxisValue` a ±32767 (las dos opuestas a la vez = centro).
  - Jugadores entre sesiones: `players.json` en la carpeta de datos (`{ "players": [{ slot, hardwareId, profileFile }] }`, `profileFile` sin carpeta). Se guarda tras cada asignación, quitar teclado, cambio de perfil o recarga de perfiles (nunca antes de haberlo leído). Al arrancar, `PlayerRestorer.Resolve` reasigna solo si el HardwareId tiene UN teclado conectado y UN jugador guardado, y el perfil existe y es válido. Los no restaurados (teclado sin enchufar...) se siguen guardando mientras nadie ocupe su slot ni su teclado (`PlayerRestorer.Merge`).
  - CI: `.github/workflows/ci.yml` (windows-latest, .NET 10): restore, build Release de toda la solución y `dotnet test` de Core (resultados `.trx` como artefacto). No necesita drivers.
  - En Linux (desarrollo sin Windows): `dotnet build KControl.sln -p:EnableWindowsTargeting=true` + `dotnet test`; la app solo se prueba en Windows.
- Fase 7 · empaquetado:
  - Versión en `Directory.Build.props` (`<Version>`). `build\package.ps1`: descarga drivers si faltan (`build\get-drivers.ps1` → `lib\`, gitignored), tests, `dotnet publish -p:PublishProfileKControl=true` (self-contained, single-file comprimido, ReadyToRun, win-x64), arma `artifacts\stage\KControl` y genera `KControl-<v>-portable.zip` y `KControl-<v>-setup.exe`.
  - `interception.dll` con `ExcludeFromSingleFile` (LGPL-3.0: debe poder reemplazarse) → va junto al .exe. Licencias en `THIRD-PARTY-NOTICES.txt` y `Drivers\*\LICENSE*`. Interception = solo uso no comercial.
  - Portable: archivo marca `KControl.portable` junto al .exe → datos en `Data\` (`AppPaths`). Instalado: `%APPDATA%\KControl`.
  - App: si falla un driver, panel con estado de cada uno (registro `HKLM\SYSTEM\CurrentControlSet\Services\keyboard` / `ViGEmBus`) y botones que ejecutan `Drivers\...` con `runas` (UAC); «Reiniciar KControl» relanza con `--wait-for-previous`. `--tray` arranca oculto (lo usa «Iniciar con Windows»).
  - Instalador (`installer\KControl.iss`, Inno Setup 6, español): admin, instala drivers que falten en [Run], `NeedRestart` si instaló Interception, tarea «Iniciar con Windows» (HKCU\...\Run `--tray`), `AppMutex` para detectar la app abierta. No desinstala drivers. Scripts .ps1 SOLO en ASCII; .iss y .txt se copian con BOM (`Copy-TextWithBom`).
  - Icono: `assets\KControl.ico` generado por `build\make-icon.ps1` (DIB para tamaños pequeños, PNG para 256).
- Probado en la máquina del usuario: Interception detecta 6 dispositivos de teclado (portátil ACPI, ConvertedDevice, 2 interfaces Razer 1532:0098, 2 interfaces 258A:0049). Un mismo teclado físico puede aparecer varias veces.

## Reglas de rendimiento (muy importante: fighting games = latencia crítica)

- El bucle de input corre en un **hilo dedicado con prioridad alta**, nunca en el hilo de la UI.
- En el camino caliente (tecla → botón): **sin LINQ, sin logs pesados, sin crear objetos por cada tecla**, sin `async`/`await`.
- Usar diccionarios precalculados al activar el perfil; solo lookup + envío del botón.
- Comunicación con la UI mediante una cola/canal no bloqueante (la UI nunca frena al hilo de input).
- Medir latencia con `Stopwatch` (desde que llega la tecla hasta que se envía el botón). Objetivo: microsegundos.

## Reglas de seguridad para el usuario

- Siempre debe existir una **tecla de pánico** (ej. `Ctrl+Alt+Esc` o similar) que desactive todo bloqueo y libere los teclados.
- Modo juego activable/desactivable con atajo global (ej. `Ctrl+Alt+F12`).
- Si la app se cae, nunca debe dejar teclados bloqueados: liberar recursos en `finally` / `Dispose`.

## Detalles conocidos a tener en cuenta

- Si dos teclados son del mismo modelo, el identificador depende del **puerto USB**. Por eso la asignación teclado → perfil se hace con "presiona una tecla", no solo por nombre.
- Interception tiene un bug conocido: tras muchas conexiones/desconexiones puede dejar de reconocer dispositivos hasta reiniciar.
- XInput admite máximo 4 controles.
- **SOCD** (izquierda + derecha a la vez): opciones "neutral" o "última gana", configurable por perfil.

## Convenciones de código

- Nombres de clases, métodos y propiedades en **inglés** (convención C#: PascalCase); comentarios y documentación pueden ir en español.
- `nullable` habilitado en todos los proyectos.
- Toda lógica de mapeo y SOCD va en `Core` y debe tener tests en xUnit.
- Commits pequeños, uno por funcionalidad.

## Sobre mí (contexto para Claude)

- Soy estudiante de informática; manejo TypeScript y estoy aprendiendo Java, Linux y C#.
- Explícame las partes de bajo nivel de Windows (drivers, P/Invoke, hilos) cuando aparezcan, no solo me des el código.
- Prefiero avanzar por fases y probar cada una antes de seguir.

## Siguiente tarea para Claude

1. Cuando el usuario confirme la Fase 7 (instalar con el setup.exe, abrir desde el menú Inicio, desinstalar), marcarla como hecha.
2. Que el usuario pruebe en Windows lo de la rama `mejoras` (stick izquierdo en `joy.cpl`, restaurar jugadores al reabrir la app) y que el CI pase en GitHub.
3. Ideas pendientes (no pedidas aún): elegir licencia propia de KControl para el repo; firmar el .exe (evita avisos de SmartScreen); GitHub Release con los dos paquetes.

Instalación de drivers y verificación: ver `README.md`.
