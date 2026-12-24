---
sidebar_position: 2
title: Sorting Clips
---

# Sorting Clips

Click on a column heading to sort the clips according to the data in that column. ClipMate understands alphabetic, numeric, and date sorts. Click again to sort in the opposite direction.

ClipMate remembers the sort column and direction of each collection, so you can have one collection sorted alphabetically, another sorted with new clips on top, and another with new clips on the bottom. **Next** and **Previous** clip and PowerPaste follow the order you see.

A new collection is sorted by **SortKey**, with the newest clip on top. Sorting isn't remembered for the Trashcan, search results, Remote Databases and databases that are read-only.

## The SortKey Column

One of the columns is the mysterious but important **SortKey** column. This is used to sort clips the way YOU want.

For example, if you have clips that you need at the top of the collection, you can re-order clips by:
- Dragging them up or down the list
- Using right-click **"Move to top/bottom of sort order"**

After moving clips, none of the usual sort criteria (alphabetic, date, size) apply. That's where SortKey comes in. As you move clips around, the SortKey value changes to reflect its position relative to the two clips it falls between.

To arrange clips by dragging:

1. Click the **SortKey** heading, if the collection isn't sorted by it already.
2. Select the clips to move.
3. Drag them to where you want them. A line shows where they'll go.

You can't arrange the clips of a Remote Database or a read-only database.

**Example:** If you drop a clip between two clips with SortKey values of 100 and 200, the dropped clip will be assigned 150. When you sort by SortKey, clips appear in your custom order. If there's no number left between the two clips, ClipMate also gives a few of the clips around them new SortKeys.

## SortKey Assignment

A new clip gets a SortKey about 100 higher than the clips you captured before it. This means:
- The sequence grows automatically
- There's lots of room between clips for insertions
- A clip you give a very high SortKey yourself stays above new clips

## Resequence Sort Keys

Moving clips around can leave their SortKey values too close together, or in the wrong order. To give them new ones:

1. Arrange the clips in the order you want, for example by clicking the **Date/Time** heading.
2. To renumber only some of them, select those clips. Otherwise, ClipMate renumbers the whole list.
3. Choose **File** > **Resequence Sort Keys**.
4. Enter the first clip's SortKey in **Start with**, and what to add for each clip after it in **Step**. Then click **OK**.

Use a negative step if you sort with the largest SortKey on top. For example, a start of 10000 and a step of -10 give 10000, 9990, 9980 and so on, so the clips stay in the order they're in.

ClipMate remembers both values for next time. Resequencing can't be undone.

:::tip Choose a start that isn't too high
If you start much higher than the highest SortKey the clips have now, which the window shows, new clips can appear below them.
:::

## Tips

:::tip Sorting affects clip placement
Sorting determines where new clips are placed. If you sort on the SortKey, ID, or Date/Time columns, new clips will appear at the top or bottom of the collection depending on sort direction.
:::

:::tip Recommended default sort
For most uses, sorting by the SortKey column in **descending order** (largest on top) is most useful. It keeps the newest clips on top and is sensitive to manual clip movements.
:::

:::tip Manual SortKey adjustment
To manually adjust the SortKey field, right-click on a clip and use the Property dialog. This is handy for setting a SortKey to a very high number so the clip stays at the top of the sort order.
:::

## See Also

- [The ClipList](index.md)
- [Detail View](detail-view.md)
