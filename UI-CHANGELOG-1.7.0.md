# Nébula Lite 1.7.0 — UI change log

## Visual language
- Dark surfaces use a near-black violet base, with muted lavender secondary text and a customizable accent.
- Controls follow a consistent radius scale and use 34–36 px hit targets with compact 14–17 px glyphs.
- Hover, pressed, selected and focus states are distinct but restrained.
- Settings pages use a persistent category rail, page header, grouped cards and a fixed action footer.

## Browser chrome
- Tab strip and vertical tab rail use rounded owner-drawn tab surfaces, real favicons where available, contextual close controls and active markers.
- Toolbar buttons use custom-drawn line icons instead of large text glyphs.
- Address field has a rounded focus treatment and a themed edit context menu.
- All app-owned context menus share the same color table and rounded selection renderer.

## Start page
- Ambient accent lighting, centered search, responsive shortcut grid, greeting/date and Google account entry point.

## Settings
- General: search engine, home URL, zoom, restore session and automatic PiP.
- Appearance: theme, accent color, tab placement, compact density and sidebar pin.
- Privacy: autofill, password save, developer tools and local-data/telemetry notes.
- Advanced: custom CSS editor.

## Important behavior notes
- This is a WinForms/WebView2 project. Web content uses Chromium; UI surfaces are native WinForms controls.
- A floating video tab keeps its original WebView2 instance alive to preserve live playback. It cannot be treated as a free memory optimization while media is playing.
