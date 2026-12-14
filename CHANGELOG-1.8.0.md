# Nébula Lite 1.8.0 — Biblioteca del navegador y gestor de contraseñas

## Biblioteca unificada
- Nueva ventana Biblioteca con navegación propia y diseño adaptado a los temas de Nébula.
- Historial persistente, buscable, con apertura y eliminación individual o completa.
- Administrador de descargas con estado, progreso, tamaño, velocidad actual y tiempo restante estimado; incluye pausa/reanudación cuando WebView2 lo permite, cancelación, apertura del archivo y acceso a su ubicación.
- La limpieza de la lista de descargas no elimina los archivos del disco.

## Contraseñas y autocompletado
- Nuevo gestor para añadir, editar, mostrar, copiar y eliminar contraseñas.
- Detección del envío de formularios de acceso con confirmación antes de guardar o actualizar credenciales.
- Contraseñas protegidas con Windows DPAPI, ligadas al usuario actual y nunca escritas en texto plano.
- Perfiles de autocompletado para nombre, correo, teléfono, dirección, ciudad, región, código postal y país, también protegidos con DPAPI.
- Sugerencias de rellenado bajo demanda: el usuario debe pulsar para completar los campos y los datos existentes nunca se sobrescriben.
- Coincidencia exacta de origen (protocolo, host y puerto) para sugerir credenciales; selector de cuenta cuando hay varios usuarios guardados para el mismo sitio.
- Se sustituye la interfaz de autoguardado oculta de WebView2 por la biblioteca propia de Nébula.

## Accesos y ajustes
- Nuevo acceso a la biblioteca en la barra de navegación.
- `Ctrl+H` abre Historial y `Ctrl+J` abre Descargas.
- El menú principal y la paleta `Ctrl+K` incluyen Historial, Descargas, Contraseñas y Autocompletar.
- Ajustes de Privacidad explican la protección local y la administración integrada.

## Notas
- Los archivos descargados permanecen en la carpeta de Descargas al limpiar su registro en Nébula.
- Una descarga activa no sobrevive al cierre del proceso; al reiniciar aparece como interrumpida y no se puede reanudar desde la nueva instancia.
- Los almacenes cifrados solo se pueden descifrar desde la misma cuenta de Windows que los creó.


## Corrección de compilación (1.8.0)

- Corregida la conversión de `TotalBytesToReceive` (`ulong?`) a los contadores internos (`long`) en el historial de descargas y en las tarjetas del gestor.
- La conversión ahora trata el valor nulo como cero y limita valores superiores a `long.MaxValue` para evitar desbordamientos.
