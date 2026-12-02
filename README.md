# Folio RT

![Platform](https://img.shields.io/badge/Platform-Windows%20RT%208.1%20%7C%20Windows-45644d)
![Framework](https://img.shields.io/badge/.NET%20Framework-4.5%20(AnyCPU)-303a33)
![Dependencies](https://img.shields.io/badge/Dependencies-Zero-e6ebdf)

A quiet, offline Markdown reader built natively for **Windows RT 8.1** (Surface RT / Surface 2) and standard Windows desktops. Inspired by [Folio](https://github.com/MixGaming25/folio), packaged as a single dependency-free `.exe` with a classic WinForms interface.

## Download & Run (Windows RT 8.1)

1. Download **`FolioRT.exe`** from the [Releases](../../releases) page.
2. Right-click `FolioRT.exe` → **Properties** → check **Unblock** (if downloaded from the internet).
3. Make sure your Windows RT jailbreak is active so unsigned desktop applications can run, then double-click `FolioRT.exe`.

> **Tip:** Right-click any `.md` file in File Explorer → **Open with** → **Choose another app** → select `FolioRT.exe` and check *Always use this app* to open Markdown files directly by tapping them.

## Features

- **Warm Paper & Dark Themes:** Folio's signature low-glare reading palette (`#fcfbf8` / `#1c211e`) with adjustable text size and font family (Sans Serif, Georgia Serif, Monospace).
- **Persistent Library & Outline:** Keep a list of recent `.md` and `.txt` files with live filtering, plus a clickable heading outline for quick navigation.
- **Live Disk Refresh:** Automatically reloads the active document when modified by another editor.
- **Zero External Dependencies:** Built-in Markdown parser (headings, tables, task lists, fenced code blocks, blockquotes, lists, links, and relative images) and `Ctrl+F` in-document search.
- **Drag & Drop + CLI Support:** Drag `.md` files onto the window or launch `FolioRT.exe path\to\notes.md`.

## Build from Source

No Visual Studio or NuGet packages required—only the `.NET Framework 4.x` compiler included with Windows:

```bat
build.bat
```

This compiles `FolioRT.cs` with `folio.ico` embedded into a standalone `AnyCPU` binary (`FolioRT.exe`) that runs natively on both ARM32 (Windows RT) and x86/x64 Windows.

## Shortcuts

| Action | Shortcut |
| :--- | :--- |
| Open files | `Ctrl+O` |
| Find in document | `Ctrl+F` |
| Reload from disk | `F5` |

## Contributors

- **Mihailo ([MixGaming25](https://github.com/MixGaming25))** — creator and maintainer.