---
sidebar_position: 2
title: Text Tab
---

# Text Tab

The Text Tab displays and edits TEXT items. It features a toolbar full of powerful editing functions that rival stand-alone editors.

## Editing Features

You can edit text clips using:
- Direct typing
- Drag and drop
- Cut/Copy/Paste

## Editor Toolbar Functions

The editor toolbar provides quick access to many text manipulation features:

| Function | Description |
|----------|-------------|
| **Tack** | Pins the current clip in the editor |
| **Word Wrap** | Toggles word wrap on/off |
| **Non-Printing** | Shows spaces, tabs, line endings |
| **New** | Creates a new, empty clip in the current collection, like **File** > **Create New, Empty Clip** |
| **Cut/Copy/Paste** | Standard clipboard operations |
| **Shift Left/Right** | Under **Transform**. Shift Right adds a space to the start of each line. Shift Left removes one leading space; hold Ctrl to remove the first character whatever it is, such as the `>` of quoted email. Works on the selection, or on all the text if nothing is selected |
| **Remove Line Breaks** | Joins lines together |
| **Change Case** | Upper, lower, title case |
| **Text Cleanup** | Opens [Text Cleanup Options](clean-up-text.md#text-cleanup-options) |
| **Trim** | Removes leading/trailing whitespace |
| **Find and Replace** | Searches the text of this clip, and replaces what it finds. You can also press **Ctrl+F** in the editor. Outside the editor, **Ctrl+F** opens [Search](../main-toolbar/search.md), which looks through all your clips. **Esc** closes the box |
| **Undo** | Reverses the last edit made since you selected the clip. Click it again to go back further |
| **Check Spelling** | Checks the clip's spelling one word at a time (F7, or **Edit** > **Check Spelling**), with Change, Change All, Ignore, Ignore All and Add to Dictionary. Uses the spell checker built into Windows, in your Windows language |
| **Highlight URLs** | Makes URLs clickable |
| **Highlight HTML** | Syntax highlights HTML tags |
| **Encrypt/Decrypt** | Secures sensitive data |
| **Encoding** | Under **Transform**. **Base64 Encode**, **Base64 Decode**, **URL Encode** and **URL Decode** change the selection, or all the text if nothing is selected. If text isn't valid Base64, or holds something other than text, ClipMate says so and leaves it as it is |
| **Set As Title** | Makes the selected text the clip's title, up to 60 characters. The title then stays the same when you edit the clip. Not available for encrypted clips, because the title you choose isn't encrypted |

## Search Words

When you select a clip in the results of a [search](../main-toolbar/search.md), ClipMate highlights every place where the words you searched for in the title or text appear, and scrolls to the first one. The highlight is a blue box, so you can tell it from the orange matches of **Find and Replace** on the editor toolbar, and you can use both at once.

The highlight stays while you go through the results and goes away when you select another collection.

## Change the Case of Whole Clips

To convert clips without opening them in the editor, select one or more clips in the ClipList and choose **Edit** > **Case Conversion**:

| Command | Shortcut | Example |
|---------|----------|---------|
| **lower case** | Ctrl+Alt+L | this is an example. |
| **UPPER CASE** | Ctrl+Alt+U | THIS IS AN EXAMPLE. |
| **Mixed Case** | Ctrl+Alt+M | This Is An Example. |
| **Sentence case.** | Ctrl+Alt+S | This is an example. |
| **iNVERT cASE** | Ctrl+Alt+I | tHIS IS AN EXAMPLE. |

The command converts each clip's text and title. Because a clip's other formats would still hold the old text, ClipMate removes them, so the clip is plain text afterward. **Edit** > **Undo** brings back the text and title, but not the other formats. To convert only part of a clip, select the text in the editor and use **Change Case** on the editor toolbar instead.

## Undo a Change

**Edit** > **Undo** takes back the last change to a clip's text, even after ClipMate has saved it. It works for:

- Typing, pasting and toolbar commands in the editor. ClipMate saves an edit when you pause, and **Undo** takes back what you changed since the save before that.
- The commands on the **Edit** menu that change the text of the selected clips: **Case Conversion**, **Clean-Up Text...**, **Remove Linebreaks**, **Shift Left** and **Shift Right**. If one changed several clips, **Undo** changes them all back.

**Undo** goes back one step only. It's grayed out when there is nothing to undo, and while a clip that wasn't part of the change is selected. Changes to encrypted clips can't be undone this way.

## Rectangular Selections

The text editor supports rectangular (column) selections, useful for working with tabular data or code. Hold **Alt** while dragging to make a rectangular selection.

## Tips

:::tip Toolbar visibility
Right-click within the editor to toggle the toolbar on or off. This is especially useful when the editor is docked in ClipMate Classic where space is limited.
:::

:::tip Customize toolbar
Right-click on the toolbar and select "Customize" to choose between large and small button sets.
:::

## See Also

- [Preview/Edit Window](index.md)
- [Editor Options](../../options/editor.md)
