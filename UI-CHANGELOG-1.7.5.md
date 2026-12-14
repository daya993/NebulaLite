# Nébula Lite 1.7.5 — Motion Polish

## Interacciones
- Los botones de navegación y ventana ahora interpolan el fondo de hover con una transición breve y sutil.
- Los iconos tienen un micro-escalado durante el hover/press sin cambiar su área de clic.
- Las pestañas suavizan el color de hover y la aparición del botón de cierre.
- La barra lateral utiliza una curva de salida suave en lugar de desplazamientos lineales bruscos.

## Configuración
- Añadida la preferencia **Animaciones suaves de interfaz**.
- Las opciones de navegación animan el indicador activo y el hover.
- Los interruptores desplazan su perilla suavemente.
- Los paneles de configuración entran con un pequeño desplazamiento lateral.

## Nueva pestaña
- Entrada escalonada y breve para el encabezado, buscador, accesos rápidos y pie.
- Estados hover/active mejorados en el buscador y accesos rápidos.
- Respeta la preferencia de movimiento reducido del sistema y el ajuste de Nébula.

## Rendimiento
- No hay animaciones infinitas ni fondos animados. Los temporizadores de controles solo corren durante una transición.
- Se conserva la configuración gráfica estable de la 1.7.4; no se altera WebView2 ni el modo GPU.

## Fix 1.7.5.1 — compilación CS9007

- Se cambió la página de nueva pestaña de una cadena raw interpolada con dos signos `$` a tres signos `$$$`.
- Los marcadores C# se actualizaron de `{{expresión}}` a `{{{expresión}}}`.
- Esto permite que CSS contenga llaves de cierre consecutivas (`}}`) sin que el compilador las confunda con el delimitador de interpolación.
- No se modificó el comportamiento de la interfaz ni el modo gráfico estable.
