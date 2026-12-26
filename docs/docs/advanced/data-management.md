---
sidebar_position: 4
title: Data Management
---

# Data Management

ClipMate allows you to organize clips into collections for long-term storage and categorization. Whether you need ten clips or ten thousand, understanding collections is key.

## Default Collections

ClipMate creates three collections by default:

| Collection | Purpose | Default Behavior |
|------------|---------|------------------|
| **InBox** | Recent clips | Holds 200 most recent; older clips go to Overflow |
| **Overflow** | Trimmed clips | Holds 800 clips trimmed from InBox |
| **Safe** | Important clips | Never automatically deleted |

## Virtual Collections

Virtual collections are specialized searches, not actual storage:

- **Trashcan** - Shows all clips marked for deletion
- **Today** - Clips captured today
- **Past 7 Days** - Clips from the last week
- **Past 30 Days** - Clips from the last month
- **All Bitmaps** - All image clips
- **Since Last Import** and **Since Last Export** - Clips captured since you last imported or exported, or in the last 30 days if you never have

### About the Trashcan

The trashcan shows clips marked for future deletion. Each database has a retention rule (default: 7 days) before permanent deletion.

:::tip Rescue Clips
You can recover clips from the trashcan before they're permanently deleted.
:::

## The Flow of a Clip

Typical clip journey:

```
1. Captured into InBox
         ↓ (200 clips later)
2. Moved to Overflow
         ↓ (800 clips later)
3. Moved to Trashcan
         ↓ (7 days later)
4. Permanently deleted
```

You can intervene at any point to move clips to **Safe** or custom collections.

## Managing the Trashcan

To empty the trashcan immediately: **File** > **Database Maintenance** > **Empty Trash...**

You can't delete single clips from the trashcan. They stay until you empty it or their retention period ends.

:::note
This is optional—ClipMate's default handling means you rarely need to empty trash manually.
:::

## Capturing to Specific Collections

You can capture directly into any collection:
1. Make the collection active
2. Enable "accept new clips" on the collection
3. New clips go directly to that collection

### Garbage Avoidance

If a collection has "garbage avoidance" enabled, unwanted captures "bounce" to the InBox instead of cluttering your working collection.

## Maintenance Scheduling

ClipMate runs three types of automatic maintenance:

### Retention Enforcement (Always Active)
Automatically moves clips through the cascade (InBox → Overflow → Trashcan) during idle time. This runs every hour when your system has been idle for at least 5 minutes.

### Cleanup (Configurable)
Permanently deletes clips from the Trashcan after the retention period (default: 7 days). You can configure when this runs per database:

- **Never** - Manual cleanup only
- **At Startup** - Runs when ClipMate starts
- **At Shutdown** - Runs when ClipMate closes
- **After Every Hour Of Idle Time** - Runs during idle maintenance
- **Manual** - Only when you choose "Empty Trash"

Configure cleanup timing in [Database Properties](../options/databases.md).

### Compacting (Always Active)
Deleting clips leaves free space inside the database file, which the file keeps until it is compacted. During idle maintenance, ClipMate compacts a database when at least a quarter of its file, and at least 10 MB, is free space, and it wasn't compacted in the last week. **Simple Repair** and **Comprehensive Repair** compact it too, and count as its weekly compacting. [Read-only databases](../options/databases.md#read-only-databases) are left alone.

Idle maintenance also refreshes each database's search statistics and copies its write-ahead log (the `-wal` file beside the database) back into the database file, so that file stays small.

When ClipMate starts, it runs a quick check of every database for corruption and offers to repair one that fails. If ClipMate can't start, hold **Shift** while it starts to [repair or restore a database](../troubleshooting/startup-recovery.md) before it is opened.

## Where ClipMate Keeps Its Data

ClipMate keeps its settings (`clipmate.toml`), databases, logs and Device identity in `%LOCALAPPDATA%\ClipMate`.

To run a separate copy that shares none of that, for example to try something out or to run two Devices on one computer, start ClipMate with `--data-dir` and a folder:

```
ClipMate.App.exe --data-dir "C:\Temp\ClipMate Test"
```

The first time it runs with an empty folder, ClipMate creates a default "My Clips" database there without showing the setup wizard. A copy started with `--data-dir` runs alongside your normal ClipMate. Give two copies different folders, and different networking ports in Options, to pair them with each other.

## See Also

- [Database Options](../options/databases.md)
