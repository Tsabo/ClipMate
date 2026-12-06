# ClipMate

[![Latest Release](https://img.shields.io/github/v/release/tsabo/clipmate?include_prereleases&style=for-the-badge&logo=github&logoColor=white)](https://github.com/Tsabo/ClipMate/releases)
[![Build](https://img.shields.io/github/actions/workflow/status/tsabo/clipmate/build.yml?branch=master&style=for-the-badge&logo=github&logoColor=white&label=build)](https://github.com/Tsabo/ClipMate/actions/workflows/build.yml)
[![CodeQL](https://img.shields.io/github/actions/workflow/status/tsabo/clipmate/codeql.yml?branch=master&style=for-the-badge&logo=github&logoColor=white&label=codeql)](https://github.com/Tsabo/ClipMate/actions/workflows/codeql.yml)
[![License: MIT](https://img.shields.io/github/license/tsabo/clipmate?style=for-the-badge)](LICENSE)
[![Documentation](https://img.shields.io/badge/docs-clipmate-blue?style=for-the-badge&logo=readthedocs)](https://jeremy.browns.info/ClipMate/)
[![Changelog](https://img.shields.io/github/v/release/tsabo/clipmate?include_prereleases&label=changelog&color=E05735&style=for-the-badge&logo=keepachangelog&logoColor=white)](CHANGELOG.md)

A modern recreation of the classic ClipMate clipboard manager built with .NET 10 and WPF.

> This project is a modern, open‑source tribute to the original [ClipMate](http://www.clipmate.com/clipmate7.htm)® by
> [Thornsoft Development](http://www.thornsoft.com/), which I have used and appreciated since 2004.

![ClipMate Explorer Window](Resources/Images/explorer-window.png)

> 🧪 **Beta Software** - ClipMate does nearly everything the original ClipMate 7 does and is in beta testing. You may still find bugs, and a few smaller ClipMate 7 features are still to come (see [Status](#status)). Please [report any issues](https://github.com/Tsabo/ClipMate/issues) you find!

## Install via WinGet

[![WinGet](https://img.shields.io/winget/v/Tsabo.ClipMate?style=for-the-badge&logo=windowsterminal&logoColor=white)](https://github.com/microsoft/winget-pkgs/tree/master/manifests/t/Tsabo/ClipMate)

```
winget install Tsabo.ClipMate
```

## Download

[![Total downloads](https://img.shields.io/github/downloads/tsabo/clipmate/total?style=for-the-badge&logo=github&logoColor=white&label=total%20downloads)](https://github.com/Tsabo/ClipMate/releases)
[![Latest release downloads](https://img.shields.io/github/downloads-pre/tsabo/clipmate/latest/total?style=for-the-badge&logo=github&logoColor=white&label=latest%20release)](https://github.com/Tsabo/ClipMate/releases/latest)

Get the installer from [Releases](https://github.com/Tsabo/ClipMate/releases), or install it with WinGet as above.

## Status

ClipMate covers **about 95%** of ClipMate 7.5 and is in **beta testing**. Everyday capturing, organizing, searching, pasting, editing, printing and screen capture all work as they did in ClipMate 7. A handful of smaller features are still missing:

- **Check Spelling**, text **Shift Left** / **Shift Right** and **Unicode to ANSI** (the menu items are there but do nothing yet)
- **Select Formatting String** for QuickPaste
- The **View Clip** hotkey (floating clip viewer)
- The **Font/Language** options page
- **Print** on the tray menu (printing works from the toolbar, **File** menu and Ctrl+P)
- Closing databases daily for outside backup tools

Some ClipMate 7 features are gone on purpose, such as the ClipBar embedded in the taskbar, skins and databases shared over a network. Paired [Devices](https://jeremy.browns.info/ClipMate/devices/) replace network sharing. See [What's different or gone](https://jeremy.browns.info/ClipMate/coming-from-clipmate-7/whats-different) for the full list.

### Key Features
- **Clipboard Management** - Capture and organize text, images, RTF, HTML, and files with multi-format support
- **QuickPaste & PowerPaste** - Smart auto-targeting paste, PowerPaste sequences (including Exploding PowerPaste) and macro automation
- **Organization** - Multi-database support with collections, folders, and virtual (SQL-based) collections
- **Search & Discovery** - Full-text search across one or all databases, saved queries, and SQL console for advanced filtering
- **Templates & Shortcuts** - Reusable content with tag replacement and nickname-based quick access
- **Text Editing** - Monaco editor with syntax highlighting, case conversion, text clean-up and other transformations
- **Screen Capture** - Capture an area, a window or object, the desktop, the current screen or a chosen monitor, at full resolution on every monitor
- **Printing** - ClipMate 7 style reports, with separate layouts for text clips, small pictures and large pictures, your own header and footer, and print preview. Web page clips print with their formatting from the HTML tab
- **Window Visibility** - Always On Top, Normal Window or Auto Hide for each window, with optional transparency
- **Encryption** - AES-256-GCM encryption of individual clips, with session-based key management
- **Outbound Filtering** - Paste clips as plain text without losing their other formats
- **Peer Devices** - Pair your own computers to browse, search and copy clips between them
- **ClipMate 7 Import** - Bring over your ClipMate 7 databases
- **Diagnostics** - SQL console, event log, clipboard diagnostics, and paste trace tools
- **Import/Export** - XML and flat-file formats for backup and data migration

For complete feature documentation, see the [documentation site](https://jeremy.browns.info/ClipMate/).

### 🧪 Beta Testing Focus
- Screen capture on multi-monitor setups with mixed display scaling
- Printing: report layouts, margins, header and footer fields, and printing from the HTML tab
- Window visibility: Auto Hide, Always On Top and transparency for ClipMate Classic, ClipMate Explorer and the clip viewer
- PowerPaste and QuickPaste with various target applications (browsers, Office, terminals, Remote Desktop and WSL)
- Importing ClipMate 7 databases
- Peer Devices: pairing, shared databases and Remote Search
- Large database performance (thousands of clips)
- Cross-database operations (copy/move clips between databases)

### 📚 Documentation Status (~90% Complete)

**Live Site**: [https://jeremy.browns.info/ClipMate/](https://jeremy.browns.info/ClipMate/)

The site covers getting started, a tutorial, every window and toolbar button, all the Options pages but two, Devices, screen capture, printing, window visibility, and moving from ClipMate 7. Most screenshots are now taken by a build script.

**Remaining Work**:
- About 20 screenshots still to add, some of which must be taken by hand
- Pages for the Encryption and Printing options
- Video tutorials or animated GIFs for key workflows


## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) or later
- Windows 10 (1809+) or Windows 11
- Visual Studio 2026+ or VS Code with C# Dev Kit (for development)

## License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

**Third-Party Components**: This project uses third-party libraries with various open-source licenses (MIT, Apache 2.0, BSD, WTFPL) and one commercial component (DevExpress). See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for complete license information and attribution.

---
## Acknowledgment

ClipMate (this project) is an independent, open‑source recreation inspired by the original **ClipMate® Clipboard Extender**, created by **Thornsoft Development, Inc.** and developed by Chris Thornton.

I have been a licensed ClipMate user since 2004, and this project was created as a tribute to the original application and the impact it had on my daily workflow. This project is not affiliated with, endorsed by, or connected to Thornsoft
Development in any way. All trademarks and copyrights for the original ClipMate® belong to their respective owners.

---

**Built with .NET 10, WPF, and DevExpress**  
*A modern recreation of the classic ClipMate clipboard manager*

Status: **Beta** | Version: v1.3.0-beta | Last Updated: December 6, 2026
