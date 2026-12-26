---
title: What's different or gone
---

# What's different or gone since ClipMate 7

## Different

| In ClipMate 7 | Now |
|---------------|-----|
| ClipBar embedded in the taskbar | The ClipBar hotkey shows the ClipMate Classic window |
| Settings in the Windows registry | Settings in a file, `clipmate.toml`, in `%LOCALAPPDATA%\ClipMate` |
| A database made of many `.DAT`, `.IDX` and `.BLB` files | A database is one file, `clipmate.db` |
| A database shared by several users over a network | Each computer has its own databases, and paired [Devices](../devices/index.md) read the ones you share |
| Skins and magnetic window borders | Light and dark themes |
| A license key | No key: ClipMate is free and open source |
| Glue | Called Append. The tray menu shows both names |
| Command-line settings such as `INIDIR` and `DB1DIR` | [`--data-dir`](../advanced/data-management.md#where-clipmate-keeps-its-data) sets one folder for the settings, databases and logs. The other ClipMate 7 switches are gone |
| **Win+C** for Manual Capture, **Win+W** for Manual Filter and **Win+Shift+C** for Toggle Auto-Capture | **Ctrl+Shift+C**, **Ctrl+Alt+W** and no hotkey to start with, because Windows uses some of the old ones itself. You can change them on the [Hotkeys](../options/hotkeys.md) tab |
| The [second ClipList](../user-interface/clipmate-classic.md#two-cliplists) in ClipMate Classic always starts on the same collection, and can be untacked. You can't drag clips from one list to the other | It remembers its collection and is always tacked. You can drag clips between the lists |
| Spelling checked while you type, with a thesaurus and auto-correct | [Check Spelling](../user-interface/preview-edit/text-tab.md) (F7) checks a clip when you ask. There is no thesaurus or auto-correct |

## Gone

- **Metafiles** (WMF and EMF drawings, which ClipMate 7 showed on its Picture tab). ClipMate doesn't capture them. If the program you copy from also offers a normal picture or text, ClipMate captures that instead. If it offers nothing else ClipMate can keep, nothing is saved. [ClipMate 7 Import](import.md#what-stays-behind) leaves metafiles behind too
- News from the update server, and clip feeds
- Translation files. ClipMate is in English only
- Asking older browsers for a page's address through DDE. ClipMate reads the address from the copied web content instead
- **Temp File Location** in a database's properties, and **Use Pictures From Browser Cache** on the HTML tab
- The Vista clipboard notification option, which is no longer needed
- **Unicode To Ansi**, which is no longer needed: ClipMate keeps text as Unicode, and Windows converts it for older programs that paste plain ANSI text

## See also

- [What's new](whats-new.md)
- [ClipMate 7 Import](import.md)
