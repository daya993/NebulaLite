# Nébula Lite 1.7.1 — Button repaint hotfix

- Fixed owner-drawn ChromeIconButton custom properties so IconName, AccentColor, HoverColor and IsWindowControl invalidate the control when changed.
- Repaints the full button surface every paint pass to remove stale pixels/glyph remnants.
- Resolves background color through the complete parent chain instead of checking only one or two ancestors.
- Invalidates after reparenting, ancestor background changes, foreground/background changes and enabled-state changes.
- Disables native FlatButton hover/pressed fills so only the custom renderer paints the button.

This source-only patch has not been compiled on Windows in this environment. Run build.bat to verify on the target PC.
