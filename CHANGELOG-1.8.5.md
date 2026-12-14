# Nébula Lite 1.8.5 — Build Fix

## Corregido
- Se cambió `NebulaTabItem._animationsEnabled` de `readonly` a un campo mutable.
- El fallback de `StartMotion()` puede desactivar las animaciones en tiempo de ejecución cuando Windows no consigue crear el identificador del temporizador.
- Se conserva la paginación de 30 elementos, el ciclo de vida de controles y la protección de los temporizadores añadidos en 1.8.4.

## Nota de compilación
- El error `CS0191` de `MainForm.cs` queda corregido en el código fuente.
- Las advertencias `MSB3277` de `WindowsBase` y `CS8602` no eran errores fatales y no se modificaron en esta corrección.
- La compilación debe confirmarse en Windows con .NET 10 SDK.
