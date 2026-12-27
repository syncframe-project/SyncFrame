# SyncFrame v0.3.0 — Release Showcase & Community Guide

## Quick Install (Windows 10 / 11)
- **Portable ZIP:** Download `SyncFrame_v0.3.0_Portable.zip` from GitHub Releases and run `SyncFrame.exe`.
- **WinGet:** `winget install SyncFrame.SyncFrame` (manifest in `packaging/winget/SyncFrame.SyncFrame.yaml`)
- **Scoop:** `scoop install syncframe` (manifest in `packaging/scoop/syncframe.json`)

## Creating a Custom Lumina Widget Plugin (Zero Coding Required!)
Drop any `.json` file into `%LocalAppData%\SyncFrame\plugins\widgets\` (or click **Open Plugins Folder** inside the DeX Widget Gallery):
```json
{
  "id": "plugin_my_links",
  "title": "My Daily Links",
  "subtitle": "Custom Lumina Widget",
  "icon": "Sparkles",
  "width": 256,
  "items": [
    { "label": "GitHub", "url": "https://github.com" },
    { "label": "Mail", "url": "https://mail.google.com" }
  ]
}
```
SyncFrame automatically renders it inside the live cover-tinted Obsidian Glass shell with zero restart required.
