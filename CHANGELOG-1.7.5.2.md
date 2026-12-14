# Nébula Lite 1.7.5.2

## Build fix
- Fixed `CS0103` in `ColorSwatchButton.SetSelected`: removed a call to `StartMotion()`, which is not a member of `ColorSwatchButton`.
- Color swatches now update their selected state and repaint immediately through `Invalidate()`.
- No browser navigation, WebView2, GPU compatibility, zoom, or mini-player behavior was changed.

The `WindowsBase` reference conflict remains a build warning from the current WebView2 package reference; it is separate from this compile error.
