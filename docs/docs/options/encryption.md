---
sidebar_position: 12
title: Encryption Options
---

# Encryption Options

These options control how ClipMate unlocks [encrypted clips](../user-interface/preview-edit/index.md) and how long it remembers the passphrase you enter.

## Security

### Default key retention (minutes)

How long the passphrase dialog offers to remember a passphrase, from 1 to 60 minutes. You can choose a different time in the dialog, or **Until ClipMate is Shut Down**. While ClipMate remembers a passphrase, it unlocks the encrypted clips you select without asking, and each clip you unlock starts the time again. When the time is up, ClipMate saves the edit you are making and locks the clips.

A change applies the next time ClipMate asks for a passphrase.

### Lock when screen is locked

Forgets the passphrase and locks your encrypted clips when you lock Windows.

## User Prompts

### Auto-prompt for decryption

Asks for the passphrase when you select an encrypted clip. When this is off, the clip stays locked and the editor says that it is encrypted. ClipMate still unlocks it if it already remembers the passphrase.

:::warning Keep your passphrase safe
If you forget the passphrase of an encrypted clip, there is no way to recover the clip.
:::
