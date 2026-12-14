# Nébula Lite 1.8.7 — Google Profile & Diagnostics

## Perfil de Google
- Se reemplaza el icono G por la foto real del perfil cuando una página de Google o YouTube con sesión iniciada expone el avatar en sus controles de cuenta.
- La misma imagen se utiliza en el botón de perfil de la barra superior y en el acceso «Cuenta de Google» de la página Nueva pestaña.
- Se normaliza a PNG 128×128, se cachea localmente y se conserva después de reiniciar Nébula.
- El menú del perfil incluye «Actualizar foto de perfil». La letra G se mantiene únicamente como fallback mientras no se detecta una imagen.
- La detección acepta solo imágenes HTTPS de `googleusercontent.com` y `ggpht.com`, con límite de 2.5 MiB, verificación de tipo de contenido y validación del destino tras redirecciones. Se descartan resultados si el usuario navega a otra página antes de completar la descarga.
- No se extraen cookies, contraseñas o tokens ni se implementa una falsa sincronización de Chrome. La detección aprovecha el avatar ya mostrado por Google dentro de la sesión WebView2.

## Diagnóstico y logs
- Se agregan niveles DEBUG, INFO, WARN, ERROR y FATAL, categorías y timestamps con zona horaria.
- Se registran inicio/cierre, errores WinForms no controlados, tareas no observadas, inicio/fin/fallo de navegación, estado de WebView2, descargas, biblioteca, guardado de sesión/configuración y actualización del avatar.
- Se limita el log activo a 4 MiB, con hasta 10 archivos archivados por rotación. Las entradas mayores de 64 KiB se recortan.
- Se redactan query/fragment de URL y campos frecuentes de credenciales/tokens.
- Nuevo acceso **Menú principal → Abrir carpeta de registros**. Ruta: `%APPDATA%\NebulaLite\diagnostics.log`.
- El sistema de logs es fail-safe: un error al escribir no detiene el navegador.

## Validación
- Revisadas estructura del proyecto, sintaxis de scripts, XML y contenido del paquete.
- No se ha podido ejecutar una compilación real en este entorno porque no está instalado el SDK de .NET.
