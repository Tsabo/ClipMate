---
sidebar_position: 1
title: General Options
---

# General Options

{/* ![General Options Tab](img/options-general.png) */}

The General tab in the Options dialog controls startup behavior and other general settings.

## Startup Options

### Load at Startup

ClipMate can run with Explorer and Classic loaded in any combination. This is a trade-off between memory use and how fast a window opens:

| Option | Effect |
|--------|--------|
| **Load Explorer at Startup** | Gets Explorer ready in the background after ClipMate starts, so it opens at once from the notification area or with its hotkey |
| **Load Classic at Startup** | Pre-loads Classic window in background |

### Initially Show

Determines which window to display when ClipMate first starts:
- **Explorer** - Show ClipMate Explorer
- **Classic** - Show ClipMate Classic
- **Nothing** - Load in background only

With **Load Explorer at Startup** off, ClipMate uses less memory until you first open Explorer, which then takes a few seconds. After that it opens at once.

### Start with Windows

When enabled, ClipMate starts automatically when you sign in to Windows.

## Other Settings

### Confirm When Deleting Items From "Safe" Collections

With **Confirm deletion from safe collections** on, ClipMate asks "Are you sure?" before it deletes clips from a safe collection, which is one that is never purged. Clips in other collections go to the Trashcan without a question.

### Check for Updates Automatically

When enabled, ClipMate checks for a new release every few days. Set how often with **Check interval (days)**, from 1 to 30 (default 5). If a new version is available, ClipMate offers to open its release notes and download.

### Sort Collections Alphabetically

Controls the order of collections in the Collection Tree and menus:
- **Alphabetically** - A-Z ordering
- **By Sort Key** - Custom ordering (move with +/- keys)

### Collection Icon Click Behavior

Sets what the [Select Collection](../user-interface/main-toolbar/select-collection.md) button and **F8** do:

- **Menu appears** - Choose a collection from a list
- **Next collection selected** - Show the next collection in the Collection Tree, starting again at the top after the last one

### Mousewheel Selects Clip

With **Mousewheel selects clip** on, turning the mouse wheel over the ClipList selects the previous or next clip instead of scrolling. Hold **Ctrl** or **Shift** while you turn the wheel to do the opposite of this setting.

## Explorer Layout

Set this with **Explorer layout mode**. It takes effect when you click **OK**.

| Option | Effect |
|--------|--------|
| **Full Width Editor** | Editor uses full width, shorter Collection Tree |
| **Full Height Collection Tree** | Collection Tree uses full height, narrower Editor |

## See Also

- [Appearance Options](visual.md)
- [ClipMate Classic](../user-interface/clipmate-classic.md)
- [ClipMate Explorer](../user-interface/clipmate-explorer.md)
