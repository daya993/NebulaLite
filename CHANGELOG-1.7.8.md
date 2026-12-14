# Nébula Lite 1.7.8 — Settings UI Rework

## Estructura
- Reorganizada la ventana de Configuración con una cuadrícula simple de cabecera, cuerpo y pie para mantener los botones separados y alineados.
- Ajustada la navegación lateral y el área de contenido para usar el espacio disponible de forma consistente.
- Las páginas mantienen su encabezado y su lista desplazable, con anchos que se adaptan a la ventana.

## Tarjetas y controles
- Las tarjetas de selección ya no superponen la etiqueta de categoría con el control.
- Las tarjetas de interruptores y mensajes calculan una altura apropiada para sus descripciones.
- Los controles de entrada se estilizan una sola vez, evitando suscripciones duplicadas a DrawItem.
- La anchura de tarjeta reserva espacio de la barra de desplazamiento desde el inicio para evitar cambios de tamaño oscilantes.

## Apariencia
- Selector segmentado de tema: Oscuro, Claro y Sistema.
- Paleta de acento integrada con ocho tonos y acceso a código HEX personalizado.
- Cambios de acento actualizan la navegación, los indicadores, los interruptores y el selector de tema en tiempo real.
- Selector HEX reconstruido con FlowLayoutPanel desplazable y medidas adaptables.
- Escalado DPI habilitado para Configuración y el selector de acento.

## Compatibilidad
- Conserva el modelo de datos existente de BrowserSettings y sus claves JSON.
- No cambia el motor WebView2, el modo gráfico estable, la gestión de pestañas, el mini-player ni el zoom por sitio.
