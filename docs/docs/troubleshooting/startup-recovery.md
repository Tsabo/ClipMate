---
title: Startup recovery
---

# Startup recovery

Use this page when ClipMate doesn't start properly, a window or toolbar has gone missing, or a database is damaged and you want to fix it before ClipMate opens it.

## Open the recovery window

1. Exit ClipMate if it's running: right-click its tray icon and choose **Exit Program (Shut Down)**.
2. Hold **Shift** and start ClipMate. Keep holding it until the **ClipMate Startup Recovery** window appears.

If ClipMate starts with Windows, you can also hold **Shift** while you sign in.

Nothing changes until you choose it in this window, and ClipMate asks you to confirm first. When you're done, choose **Start ClipMate** to carry on as usual, or **Exit** to leave ClipMate closed.

If holding Shift is awkward, start ClipMate with `--recovery` instead:

```
ClipMate.App.exe --recovery
```

## What you can do

| Button | What it does |
|--------|--------------|
| **Reset Windows...** | Puts ClipMate's windows and toolbars back to their default size, position and buttons, and the editor font back to its default. This is the same as **Layout/Font** on the [Advanced](../options/advanced-options.md) tab. |
| **Back Up...** | Saves a copy of your databases, in the folder you choose. |
| **Repair...** | Backs up the selected database, rebuilds it, empties its Trashcan and compacts it. |
| **Restore...** | Replaces the selected database with an earlier backup. |

**Repair** and **Restore** work on the database chosen in the list above them. Start with **Back Up** if you aren't sure what is wrong.

### If a repair goes wrong

The backup that **Repair** makes first is in a `Repair_Backup` folder beside the database. Use **Restore** to go back to it. A database that is too damaged to rebuild is left as it was, so restore your last good backup instead.

### If you restored the wrong backup

Before **Restore** replaces a database, it keeps a copy in a `Restore_Backup` folder beside it. To get it back, choose **Exit**, then copy the newest file from that folder over the database file and give it the database's file name. If there is a file with the same name ending in `-wal`, copy it too, and name it after the database file with `-wal` at the end.

ClipMate shows where a database is on the [Databases](../options/databases.md) tab.
