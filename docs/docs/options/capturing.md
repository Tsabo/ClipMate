---
sidebar_position: 4
title: Capturing Options
---

# Capturing Options

{/* ![Capturing Options Tab](img/options-capturing.png) */}

These settings control how ClipMate captures clipboard data.

## Startup Capture

### Enable Auto Capture at Startup

By default, ClipMate captures everything copied to the clipboard. Disable this to start with capture turned off.

:::tip Temporary Toggle
To turn capture on/off temporarily without changing this setting, use **Tools** > **Auto Capture**.
:::

### Capture Existing Clipboard Data at Startup

When enabled, if the clipboard already contains data when ClipMate starts, it will be captured rather than lost.

## New Collections

With **New collections accept clips from clipboard by default** on, a collection you create receives the clips you copy while it is selected. Turn it off to create collections that only hold what you move or copy into them. Existing collections aren't changed.

A new collection doesn't accept duplicates. To change either setting for one collection, open its properties.

## HDROP Expansion

When you copy files from Windows Explorer, a format called HDROP enables cut/copy/paste operations. However, HDROP contains no human-readable file listing.

Enable this option to automatically convert HDROP data to plain text showing file paths:

```
C:\Documents\JohnDoe\hello.txt
```

The clip keeps the files as well, so pasting it into Explorer still pastes the files (as a copy or a move, matching the original copy or cut), while pasting into an editor pastes the paths. Unlike **Edit** > **Convert File Pointer To Text**, which turns a clip into text only.

When the option is off, copied files are stored as a Files clip that pastes only as files.

## Image Storage

While all images are captured from the clipboard as Bitmap, they are stored compressed as either:

| Format | Description |
|--------|-------------|
| **PNG** | Superior image quality, comparable compression (recommended) |
| **JPEG** | Good compression, some quality loss |

:::tip Recommendation
Use PNG unless you need to share clips with users on ClipMate 6.
:::

## Appending Options

When ClipMate combines clips using the Append command, you can control what's inserted between them.

### Append Separator

Default is a line feed, but you can use:
- `\t` for tab
- `\n` for line break
- Any displayable characters

### Strip Trailing Line Feed

When enabled, ClipMate removes trailing line feeds from the preceding clip before appending (these are common in copied text). It is on for new installations. If you used ClipMate before, it stays as you had it.

## See Also

- [Application Profile](application-profile.md)
- [Append Button](../user-interface/main-toolbar/append.md)
