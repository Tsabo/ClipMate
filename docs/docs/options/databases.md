---
sidebar_position: 8
title: Database Options
---

# Database Options

{/* ![Database Options Tab](img/options-database.png) */}

ClipMate uses a robust database system to store your clips. By default, every installation creates a database called "My Clips" stored locally in single-user mode.

## Database Definitions

You can define multiple databases for:
- Sharing with your other Devices (see [Devices](devices.md))
- Secondary data sources on removable drives
- Keeping old databases available for occasional use

### Database List

- **Checkmark** - Determines whether the database loads at startup
- **Add** - Creates a new database entry
- **Edit** - Modify existing database properties
- **Delete** - Remove database entry
- **Open Folder** - Opens database directory in Windows Explorer

:::note Database Files
Each database is a single file named `clipmate.db`, in its own folder.
:::

:::caution Directory Rules
- Each database must have its own directory
- Don't put two databases in the same directory
- Don't put a database in a directory used for other files
:::

## Database Maintenance

| Setting | Purpose |
|---------|---------|
| **Internal Backup Interval** | How often to invoke built-in backup |
| **Set Database Offline Daily At** | Once a day, at the time you set (12:01 AM to start with), ClipMate closes its databases so backup, antivirus and defrag programs can read the files without "file in use" errors. ClipMate opens them again the next time it uses them, such as when you copy something. Until you are back at the computer, scheduled maintenance leaves them closed |

## Individual Database Properties

### Basic Settings

| Property | Description |
|----------|-------------|
| **Title** | Shows at top level of collection tree |
| **Directory** | Path to database (local or mapped network drive) |
| **Database ID** | Permanent identifier stored inside the database file (read-only). It stays the same if you rename the database or copy its file. A database created by an earlier version gets one the next time it's opened. |
| **Auto Load at Startup** | Whether to load when ClipMate starts |
| **Read Only?** | Keeps the database exactly as it is (see [Read-only databases](#read-only-databases)). Off by default. |
| **Share with Peers** | Lets your paired Devices browse this database, read-only, while networking is on (see [Devices](devices.md)). Off by default. A database whose file was copied from another shared database has the same Database ID; click **Give this Database a new ID** to share both. |

### Read-only databases

Turn on **Read Only?** for a database you want to keep but not change, such as an archive of old clips. You can still browse it, search it, paste its clips, copy them to another database, back it up and share it with your other Devices.

ClipMate refuses anything that would change it, such as editing, renaming, deleting or moving clips, changing collections, or importing or restoring into it, and shows "This database is read-only, so nothing in it can be changed." Cleanup, Trashcan emptying and repairs leave it alone too.

If you copy something while a collection of a read-only database is selected, the new clip goes to your first database that isn't read-only, and the Event Log says where. For that reason at least one database must stay writable: ClipMate won't let you make the last one read-only or delete it.

:::note Databases from an earlier version
A new version of ClipMate sometimes has to update a database's file before it can show everything in it. It doesn't do that to a read-only database. If the Event Log says one is waiting for an update, turn off **Read Only?**, restart ClipMate, then turn it on again.
:::

### Maintenance Settings

| Property | Description |
|----------|-------------|
| **Trashcan Retention Days** | 7-30 days recommended |
| **Purging and Aging** | When to run overflow/trashcan processing |
| **Temp File Location** | Where database temp files are stored |

### Temp File Location Options

1. **Database Directory** - Best option (don't use for slow devices or network)
2. **System TMP** - Good performance but may conflict with cleanup utilities
3. **Program Directory** - Use if other options don't work

## Database Backup

ClipMate includes ZIP-based backup creating files like:
```
ClipMate_DB_My Clips_2024-01-15.zip
```

### Backup Schedule

- Default: Prompts every 7 days at startup
- Change interval in Database options
- Set to 0 or 9999 days to disable prompts

### Unattended Backup

Enable "auto-OK" option with a 2-3 second countdown to run automatically while still allowing intervention.

### Where to Backup

:::tip Backup Strategy
Back up to a different hard disk if possible. Transfer backup files to CD, USB drive, or cloud storage periodically.
:::

## Database Restore

Restore from backup with **File** > **Database Maintenance** > **Restore Database**.

ClipMate restores into the database of the selected collection, or into your only database if you have one. The wizard shows which database it will replace before you start. Before replacing it, ClipMate copies the current database file into a **Restore_Backup** folder next to it.

Restore reads only backups made by **Backup Database**. To bring in clips from ClipMate 7, use [ClipMate 7 Import](#clipmate-7-import) instead.

### Before Restoring

1. Select a collection in the target database to make it "active"
2. Consider backing up current database first
3. For preserving existing data, create a new database and restore there

## ClipMate 7 Import

To bring in the clips of a ClipMate 7 database, click **Import ClipMate 7...** under the database list. See [ClipMate 7 Import](../coming-from-clipmate-7/import.md).

## See Also

- [Data Management](../advanced/data-management.md)
