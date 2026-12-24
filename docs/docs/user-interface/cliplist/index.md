---
sidebar_position: 1
title: The ClipList
---

# The ClipList

The ClipList is the central pane where clips are displayed in ClipMate. It shows the clips contained in the currently selected collection or search results.

## View Modes

The ClipList supports multiple view modes to suit your workflow:

### Detail View
Shows clips in a list format with columns for:
- Icon (clip type)
- Title/content preview
- Date captured
- Source application
- Source URL (if available)
- Size

Columns can be resized, reordered, and shown/hidden.

### Thumbnail View
Shows clips as a grid of small previews, in ClipMate Explorer:
- Clips with a picture show a small version of it
- Clips with text show the start of the text

To switch views, click the 🖼️ **View Mode** button at the far right of the toolbar. See [Thumbnail View](thumbnail-view.md).

## Selecting Clips

- **Single click** - Select a clip
- **Ctrl+Click** - Add clip to selection
- **Shift+Click** - Select range of clips
- **Ctrl+A** - Select all clips

## Finding a Clip by Its Title

Type `?` and at least two characters of a title in the ClipList. This is QuickPick: the clips of the list that match are shown at the top, above a blue bar. Press **Escape** to exit. See [Lesson 6: QuickPick](../../tutorial/lesson-six-quickpick.md).

## Reading a Clip Without Selecting It

Hover over a clip's title to see the start of its text: up to 1,024 characters or 20 lines. The clipboard doesn't change. If you gave the clip a title of your own, that comes first.

An encrypted clip shows no text until you unlock it, and a clip without text, such as an image, shows its title. To always show only the title, turn off [Show the Start of a Clip's Text When Hovering Over It](../../options/visual.md#show-the-start-of-a-clips-text-when-hovering-over-it).

## Dragging Clips

Select one or more clips, then drag them:

- **Up or down the ClipList** to arrange a collection sorted by **SortKey**. See [Sorting Clips](sorting-clips.md).
- **Onto a collection** in the tree to move them there. Drag with the right mouse button to choose between **Copy Here** and **Move Here**. The clips of a Remote Database or a read-only database can only be copied.
- **Into another program**, such as an email or a document. The program gets what pasting the clip there would give, with the [Outbound Filter](../main-toolbar/outbound-clip-filtering.md) applied. If you drag several clips, it gets their text, each clip on a new line.

A clip that's encrypted and locked gives other programs nothing. Unlock it first. Dragging a clip with files copies the files, and leaves the originals where they are.

:::note Not every program accepts clips
A program has to support drag and drop. Windows also doesn't let you drag into a program that runs as administrator unless ClipMate does too.
:::

## Sorting

Clips can be sorted by any column by clicking the column header. Click again to reverse the sort order. See [Sorting Clips](sorting-clips.md) for details.

## Context Menu

Right-click on clips to access common operations:
- Paste (various methods)
- Edit
- Delete
- Move/Copy to Collection
- Properties

## Item Type Icons

Each clip displays an icon indicating its type:
- Text
- Rich Text (RTF)
- HTML
- Images (Bitmap, Picture)
- Files
- Binary data

See [Item Type Icons](item-type-icons.md) for the complete icon reference.

## See Also

- [Sorting Clips](sorting-clips.md)
- [Detail View](detail-view.md)
- [Thumbnail View](thumbnail-view.md)
- [Item Type Icons](item-type-icons.md)
- [Source URL](source-url.md)
