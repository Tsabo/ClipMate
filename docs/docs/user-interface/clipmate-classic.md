---
sidebar_position: 1
title: ClipMate Classic
---

# ClipMate Classic

ClipMate Classic closely resembles previous versions of ClipMate and takes up much less screen space than ClipMate Explorer. It features a menu, a toolbar, and a drop-down list of clips (the ClipList).

![ClipMate Classic Overview](img/clipmate-classic-overview.png)

## Rolled up and dropped down

ClipMate Classic opens **rolled up**: a slim bar with the menu, the toolbar and one line for the current clip.

![ClipMate Classic rolled up, with the menu, the toolbar and the current clip's title](img/clipmate-classic-rolled-up.png)

Press the **Spacebar**, or click the arrow at the right end of the bar, and it **drops down** to show:

- The **ClipList**, with the clips of the current collection
- A small **preview** of the selected clip, which you can edit too
- The **QuickPaste toolbar**

Press the **Spacebar** or click the arrow again to roll it up.

Classic also rolls up by itself when you switch to another program. To keep it down, click the **tack** button next to the arrow. While it's tacked, Classic also opens dropped down the next time.

Classic stays down without the tack in these cases:

- **QuickPaste GoBack** is on.
- One of ClipMate's dialogs is open.
- You're dragging clips out of the list.
- The window is maximized.

To change the height, drag the window's edge while it's dropped down. To make the preview larger or smaller, drag the line above it. ClipMate remembers both. If there's no room below the bar, Classic moves up while it's dropped down.

## Two ClipLists

Classic can show a second ClipList below the first, so you can use the clips of two collections side by side. To open or close it, choose **View** > **Classic Options** > **Open/Close Second ClipList**.

![ClipMate Classic with two ClipLists, the second one tacked to the Recipes collection](img/clipmate-classic-second-list.png)

- The **top** list shows the active collection, as always.
- The **bottom** list is tacked to a collection of its own (📌). It stays there when you change the active collection, and new clips don't go into it unless its collection is the active one.

Each list has a title with its collection's name. Click the title to choose another collection. For the top list, that changes the active collection. For the bottom list, it doesn't, and you can also choose the Trashcan.

### The list in use

The list with the highlighted title is **in use**. Click in the other list to use that one, or press **Tab** to go from one list to the other. Its selected clip then goes onto the clipboard.

The menus, the toolbar, hotkeys, QuickPaste and PowerPaste act only on the list in use. What you have selected in the other list stays selected.

When you copy something in another program, the top list is in use again.

### Moving clips between the lists

Drag clips from one list to the other to move them to that list's collection. Drag with the right mouse button to choose between **Copy Here** and **Move Here**, as in the collection tree. You can't drop clips on search results, the Trashcan, a virtual collection, or anything read-only.

### What ClipMate remembers

ClipMate remembers whether the second list is open, its collection, and its height. To change the height, drag the line between the lists.

If you delete the collection, the list shows another one and the status bar says so. If its database is closed or can't be read, the list is empty until the database is back, or until you choose another collection.

## Key Features

- **Immediate Clipboard Loading**: As soon as you select a clip in the ClipList, it's placed onto the system clipboard, ready for pasting into any application.

- **QuickPaste Toolbar**: The bottom toolbar shows the current QuickPaste target application.

- **Space-Saving Editor**: The preview hides the text editor's toolbar to save space. To show it, choose **View** > **Classic Options** > **Editor Toolbar**.

## Navigation

| Action | Method |
|--------|--------|
| Toggle drop-down state | Press **Spacebar**, or click the arrow at the right end of the bar |
| Switch to Explorer | Press **Ctrl+E** or click the Switch button |
| Close Classic | Press **Esc**. ClipMate keeps running in the system tray |
| Always on top / Auto hide | Use **View → Visibility** or the window's system menu. See [Visibility](visibility.md) |

## Accessing ClipMate Classic

If you're in Explorer:
- Click the **Switch Between Classic/Explorer** button
- Press **Ctrl+E**
- Use **View → Open ClipMate Classic** menu

If Classic is already loaded but hidden, it appears instantly. Otherwise, there's a slight delay while the window loads. You can opt to pre-load Classic at startup in the Visual tab of the Options dialog.

## QuickPaste and Classic

QuickPaste functionality is now available in any ClipList, including Explorer. ClipMate Classic no longer has a specific "QuickPaste mode" as in earlier versions.

For convenience, the old QuickPaste Hotkey (**Ctrl+Shift+Q**) still brings up Classic, dropped down.

## See Also

- [ClipMate Explorer](clipmate-explorer.md)
- [QuickPaste Options](../options/quickpaste.md)
