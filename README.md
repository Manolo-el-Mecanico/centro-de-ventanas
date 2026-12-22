# Centro de Ventanas

Programa portátil para Windows que ayuda a mantener las ventanas de las aplicaciones ordenadas y centradas en la pantalla. Incluye un **modo mini** que encoge la ventana sin minimizarla (sigue restaurada, visible y movible) y permite devolverla a su tamaño y posición originales con un clic.

No requiere instalación ni dependencias: es un único ejecutable (`ControlVentanas.exe`) que usa el .NET Framework 4.x incluido de serie en Windows 10 y 11.

## Inicio rápido

1. Haz doble clic en `ControlVentanas.exe`.
2. Selecciona una ventana en la lista (se actualiza sola cada segundo; también puedes pulsar **Refrescar**).
3. Pulsa una zona de la cuadrícula, **Centro**, **Mitad izq./der.**, **Activar modo mini** o escribe una posición y un tamaño exactos.

El panel funciona también desde la **bandeja del sistema**: al cerrarlo con la X se oculta y sigue activo (con los atajos globales). Haz doble clic en su icono para volver a abrirlo, o usa el menú contextual del icono para centrar la ventana activa, activar/quitar el modo mini o salir. Si vuelves a abrir `ControlVentanas.exe` con el programa ya en marcha, se muestra el panel existente en lugar de abrir una segunda copia.

## Funciones

### Control de ventanas (pestaña «Control de ventanas»)

- **Alinear y centrar** (sin cambiar el tamaño de la ventana):
  - Botón **Centro**: coloca la ventana en el centro exacto del área de trabajo de su pantalla.
  - Cuadrícula 3×3: esquinas, lados (arriba, abajo, izquierda, derecha) y centro. Las posiciones laterales respetan el **margen de alineación** configurable.
  - **Mitad izq. / Mitad der.**: ocupan la mitad del ancho de la pantalla y toda la altura del área de trabajo.
- **Modo mini (sin minimizar)**:
  - Encoge la ventana al tamaño configurado (480×320 por defecto) sin minimizarla.
  - Por defecto la centra y la mantiene siempre visible mientras está en modo mini (ambas opciones se pueden desactivar).
  - Mientras está en modo mini se puede mover, alinear o centrar como cualquier otra ventana; al desactivarlo se restauran su tamaño y su posición originales.
  - Si la ventana estaba **maximizada o minimizada** antes de activar el modo mini, al desactivarlo vuelve a ese estado exacto (maximizada en su monitor, o minimizada).
  - Si cambias el tamaño mini mientras hay una ventana encogida, se reajusta al momento.
  - Las ventanas en modo mini se recuerdan entre sesiones: al volver a abrir el programa siguen reconocidas y se pueden restaurar a su tamaño, posición y estado (maximizada/minimizada) originales. El estado se guarda en `%APPDATA%\CentroDeVentanas\mini-state.ini`.
- **Posición y tamaño exactos**: campos X, Y, Ancho y Alto relativos al área de trabajo de la pantalla de la ventana (sin la barra de tareas). **Leer ventana** carga los valores actuales y **Aplicar** los aplica. Cambiar el tamaño a mano saca a la ventana del modo mini.
- **Traer al frente**, **Siempre visible / Quitar siempre visible** y **Refrescar**.

### Atajos globales (pestaña «Ajustes»)

Funcionan aunque el panel esté cerrado o en la bandeja. Actúan sobre la ventana activa o, si el panel está en primer plano, sobre la ventana seleccionada en la lista.

| Atajo por defecto | Acción |
| --- | --- |
| `Ctrl+Alt+C` | Centrar la ventana (sin cambiar su tamaño) |
| `Ctrl+Alt+E` | Activar o quitar el modo mini (restaura tamaño y posición originales) |
| `Ctrl+Alt+1…9` (teclado numérico) | Alinear la ventana en la zona correspondiente de la cuadrícula 3×3 (opcional) |

- Los atajos de centrar y modo mini se pueden cambiar: haz clic en su cuadro y pulsa la nueva combinación (Ctrl, Alt o Shift + tecla) y luego **Aplicar atajos**. `Supr` o `Retroceso` borra el atajo. **Restaurar predeterminados** vuelve a los valores de fábrica.
- Si una combinación ya está ocupada por otra aplicación, se avisa en la propia pestaña; elige otra.
- En muchos teclados portátiles el teclado numérico requiere activar `Bloq Num`.

### Ajustes

- **Tamaño mini** (ancho × alto) y **margen de alineación** (separación con los bordes de la pantalla).
- **Centrar al activar** y **Mantener siempre visible mientras esté en modo mini**.
- **Centrar automáticamente las ventanas nuevas** y **Abrir las ventanas nuevas en modo mini**: desactivados por defecto. Solo afectan a ventanas que aparecen después de activarlos; si el modo mini está activo, tiene prioridad «centrar». Puede afectar a ventanas emergentes (diálogos, menús), por lo que conviene activarlos solo si realmente se necesita.
- **Iniciar automáticamente con Windows**: añade la entrada `CentroDeVentanas` en `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` con `"<ruta>\ControlVentanas.exe" --tray`. También puedes crear un acceso directo con el argumento `--tray` para arrancar directamente en la bandeja.
- **Al cerrar el panel, ocultarlo en la bandeja del sistema** (activado por defecto). Si se desmarca, la X cierra el programa.
- **Iniciar minimizado en la bandeja (al arrancar con Windows)**.
- **Salir de la aplicación**.

## Detalles útiles

- **Multi-monitor**: todas las acciones usan el **área de trabajo** (pantalla menos barra de tareas) del monitor donde está la ventana.
- **Precisión**: la geometría se calcula sobre el marco visible real de la ventana (incluidos los bordes finos de Windows 10/11), no sobre el rectángulo invisible que añade el sistema.
- **Ventanas minimizadas**: una ventana minimizada no se puede recolocar; restáurala primero. Las ventanas de diálogo, las de herramientas y las del propio programa no aparecen en la lista.
- **Ajustes**: se guardan automáticamente en `%APPDATA%\CentroDeVentanas\settings.ini`. Si el archivo no existe o está dañado se usan los valores predeterminados. Bórralo para restablecerlo todo.
- **Estado del modo mini**: se guarda en `%APPDATA%\CentroDeVentanas\mini-state.ini` para poder recuperar las ventanas encogidas al reiniciar el programa. Si se borra, no se pierde ningún ajuste; solo el recordatorio de las ventanas que estaban en modo mini.
- **Compatibilidad**: Windows 10 y 11 (probado en Windows 11 de 64 bits). Al ser `AnyCPU`, funciona en sistemas de 32 y 64 bits.

## Compilación

Requisitos: Windows con .NET Framework 4.x (el compilador `csc.exe` viene incluido en `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319`).

```bat
compilar.bat
```

El script genera `app.ico` si no existe (con `tools\make-icon.ps1`) y compila `ControlVentanas.exe` con el manifiesto e icono incrustados. Equivale a:

```bat
%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ /codepage:65001 /platform:anycpu ^
    /out:ControlVentanas.exe /win32manifest:src\app.manifest /win32icon:app.ico ^
    /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ^
    src\*.cs
```

### Estructura del proyecto

| Archivo | Contenido |
| --- | --- |
| `src\Program.cs` | Punto de entrada, instancia única (mutex) y arranque en bandeja (`--tray`). |
| `src\MainForm.cs` | Construcción de la interfaz (lista, cuadrícula de alineación, modo mini, posición exacta, pestaña Ajustes). |
| `src\MainForm.Logic.cs` | Lógica de la interfaz: acciones, atajos globales, bandeja, auto-comportamiento, refresco y cierre. |
| `src\WindowManager.cs` | Enumeración de ventanas, geometría visible real, alineación, mitades, modo mini y posición exacta. |
| `src\Native.cs` | Llamadas a la API de Windows (DWM, SetWindowPos, RegisterHotKey, monitores, etc.). |
| `src\Settings.cs` | Modelo de ajustes, lectura/escritura del INI y registro de inicio con Windows. |
| `src\HotkeyBox.cs` | Cuadro de texto que captura combinaciones de teclas. |
| `src\app.manifest` | Manifiesto: DPI aware, controles comunes v6, `asInvoker`. |
| `app.ico` | Icono de la aplicación. |
| `tools\make-icon.ps1` | Genera `app.ico` (solo necesario si se quiere regenerar el icono). |
