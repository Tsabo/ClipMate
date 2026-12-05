---
sidebar_position: 4
title: Print
---

# 🖨️ Print

{/* ![Print Button](img/toolbar-print.png) */}

Prints the selected clips. ClipMate prints text clips and pictures. Other kinds of clips, such as rich text, print as their plain text.

## Usage

1. Select one or more clips in the ClipList.
2. Click the **Print** toolbar button.
3. Check the pages in the print preview, then print them from there. With **QuickPrint (skip preview dialog)** on, ClipMate skips the preview and prints straight away.

## Alternative Access

| Method | Action |
|--------|--------|
| Menu | **File → Print** |
| Keyboard | **Ctrl+P** |

## How clips are laid out

ClipMate prints text clips first, then large pictures, then small pictures. Each group has its own layout, so text can print in portrait while screenshots print in landscape. All the pages are numbered as one document.

| Clips | Layouts you can choose | Starts as |
|-------|------------------------|-----------|
| Text clips | Portrait or landscape, with several clips to a page or one clip to a page | Portrait, several clips to a page. A long clip runs on to the next page |
| Small pictures | Portrait with 6 to a page, or landscape with 4 to a page | Portrait, 6 to a page |
| Large pictures | Portrait or landscape, 1 to a page | Landscape, 1 to a page |

A picture is large when it's at least as wide or as high as the **Large picture threshold (pixels)**, 640 pixels to start with. Set it to 0 to print every picture on its own page, or to 9999 to print every picture several to a page. A picture bigger than its space on the page is shrunk to fit; a smaller one prints at its own size.

## Print Options

Set up printing in **Options → Printing**:

![The Printing tab of Options](img/options-printing.png)

| Option | What it does |
|--------|--------------|
| **Printer** | The printer to use. **(Default Printer)** uses the Windows default printer |
| **Print Header** | Prints the **Header text**, "ClipMate Report" to start with, at the top of each page |
| **Print Footer** | Prints the **Footer text** at the bottom of each page |
| **Footer text** | What the footer says. The buttons under it add a field where the text ends, and **Default** puts back the footer ClipMate starts with |
| **Print Details (clip metadata)** | Prints each clip's title, creator, source URL, and the date and time it was captured above the clip |
| **QuickPrint (skip preview dialog)** | Prints straight away, without the print preview |
| **Automatically print screen shots** | Prints each [screen capture](../../guides/capture-the-screen.md), and each picture taken with the PrintScreen key, as soon as it's captured |
| **Text clips**, **Small pictures**, **Large pictures** | The layout for each group, as described above |
| **Large picture threshold (pixels)** | The size, in pixels, from which a picture is large |
| **Font for text clips** | The font, size and boldness text clips print in. Courier New, 10 point, to start with |
| **Margins** | The space around the edge of the page, in inches or millimeters. Half an inch on each side to start with |

### Footer fields

The footer can hold these fields, which ClipMate fills in when it prints:

| Field | Prints |
|-------|--------|
| `{Page}` | The page number |
| `{Pages}` | The number of pages |
| `{Date}` | The date of printing |
| `{Time}` | The time of printing |

The footer starts as `Report Printed at {Time}  {Date}   {Page} of {Pages}`, which prints as "Report Printed at 2:30 PM  12/5/2026   1 of 3".

## Printing a web page clip

To print an HTML clip formatted as it looks on the web, open it in the [HTML tab](../preview-edit/html-tab.md) and click **Print** on its toolbar, or right-click the page and choose **Print...**.
