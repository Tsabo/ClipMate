---
sidebar_position: 7
title: Visibility
---

# Visibility: On-Top and Auto-Hide

ClipMate Classic, ClipMate Explorer and the clip viewer each have a visibility setting. It decides what the window does when you switch to another program.

## Visibility modes

| Mode | What the window does |
|------|----------------------|
| **Always On Top** | Stays above other programs' windows, even while you work in them. |
| **Normal Window** | Behaves like any other window: other programs can cover it. |
| **Auto Hide** | Hides as soon as you switch to another program. Open it again with its hotkey, the tray icon or the menu. |

An **Auto Hide** window stays up in two cases:

- **QuickPaste GoBack** is on. ClipMate takes focus back after a QuickPaste, so the window stays ready for the next one.
- One of its dialogs is open.

## Setting the mode

Choose the mode in either place:

- **View** > **Visibility** in Classic or Explorer
- The window's system menu. Right-click its title bar, or press **Alt+Space**.

Each window keeps its own setting, and ClipMate remembers it. ClipMate Classic has two settings: one for Classic opened by the hotkey, and one for Classic opened any other way.

| Window | Starts as |
|--------|-----------|
| ClipMate Classic, opened by the hotkey | **Auto Hide** |
| ClipMate Classic, opened from the tray, taskbar or menus | **Normal Window** |
| ClipMate Explorer | **Normal Window** |
| Clip viewer | **Normal Window** |

:::caution Be careful with Explorer
Explorer is large. Set to **Always On Top**, it can cover message boxes and dialogs from other programs.
:::

## Transparency

An **Always On Top** window can turn see-through while you work in another program, so you can read what's behind it. It turns solid again when you click back into ClipMate.

To set it, choose **View** > **Transparency...**, or **Transparency...** on the window's system menu. Move the slider toward **Transparent** and click **OK**. At the **Opaque** end, and just short of it, the window stays solid.

Transparency only applies while the window is set to **Always On Top**.

## See Also

- [ClipMate Classic](clipmate-classic.md)
- [ClipMate Explorer](clipmate-explorer.md)
- [QuickPaste Options](../options/quickpaste.md)
