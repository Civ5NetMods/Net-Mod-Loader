# Net Mod Loader — player guide

[Installation](../README.md#installation) · [Русский](GUIDE.ru.md)

Open **Multiplayer Mods** from the Civilization V main menu. The first row shows the loader. The rows below it list installed mods and mods available to download. The number in parentheses next to the menu item counts available updates for the loader and installed mods.

## Add a mod

1. Find the mod in the list. Click **About** to read a short description.
2. Click **Install**. You can select several mods. The loader downloads them one at a time and checks their files.
3. When the status changes to **Inactive**, click **Activate mods**. The game configures its data and returns you to the same page. If you skip this step, enabled mods load the next time you start the game.

If Steam Workshop already installed the mod, use that copy. Regular single-player mods are still available under **Mods**.

## Manage mods

| Task | Action |
| --- | --- |
| Temporarily disable a mod | Leave the lobby and set the switch to **Off**. Files and settings stay in place. |
| Enable a mod | Set the switch to **On**. Click **Activate mods** if the button appears. |
| Check for updates | Click **Refresh list**. Automatic checks can use a cached catalog for up to 24 hours. |
| Update a mod | Click **Update** next to the mod. If it supports updates without restarting, it resumes immediately. A disabled mod stays disabled. |
| Remove a mod | Click **Remove**. Confirm if prompted. Click **Restore** to cancel a pending removal. |

If the tooltip says **Install and subscribe on Steam**, the loader checks your subscription after a successful installation and sends a subscription request if needed. When removing a mod with a known Workshop listing, the loader checks your subscription and requests cancellation if you’re subscribed. Updating a mod doesn’t resubscribe you.

While the loader is active, use **Multiplayer Mods** to manage Civ5NetMods multiplayer mods. For Workshop items the loader recognizes, its filter prevents the game from changing files in response to subscriptions or cancellations through the standard Mods menu.

### When two mods require the same game function

In builds with shared hooks, **Mod conflict** means the mod did not start. Its switch shows Off. Open the list or select the switch to choose which mod to keep. If the running mod is busy, you can schedule the change for the next launch. Toggling either switch before restarting cancels the entire change.

Hover over **Partially supported** to see whether another mod is responsible and which features are affected, if named. If you turn the other mod off, keep the panel open. The loader retries when the remaining mod can safely reload. If the game version is incompatible, check for updates.

## When to exit the game

The loader updates itself after you exit. If a mod is busy or can’t be replaced while the game is running, the loader queues its update or removal too.

- To apply queued changes, click **Apply changes and exit the game** or exit through the main menu. Close any other copies of the game and wait for the operations to finish before restarting.
- Click **Undo all** to cancel pending operations and switch changes. Completed changes stay in effect.
- If you cancel the exit or close the mod list, the queue stays active for the rest of the session. A crash clears pending operations. Installed mods and saved switch settings remain.

If a download is still in progress when you exit normally, it starts again after the game closes. After a successful installation, the loader removes the downloaded archive or installer from its cache. If installation fails, it may keep the verified file for another attempt.

## Remove the loader

Cancel pending installations and updates. Click **Remove** in the first row and confirm. You can click **Restore** to cancel the removal before exiting the game.

If you also remove several mods, Net Mod Loader removes itself last. If any mod fails to uninstall, the loader stays in place. Mods you chose to keep remain on disk. You’ll need to reinstall the loader to use them again.

With the game closed, you can also run `NetModLoaderSetup.exe`, select the game installation and click **Uninstall current**.

## Troubleshooting

- **Multiplayer Mods is missing from the main menu.** If you used Steam Workshop, make sure you ran `NetModLoaderSetup.exe` after the download. Close the game, open the installer and check the selected folder. Click **Change → Browse…** to select another folder.
- **The game reports that module files have changed.** Check for a second copy of the mod in `MODS`. If the mod is damaged, restore the entire package as described below.
- **The loader needs repair.** The installer checks files automatically. Click **Repair** if it finds damage. If an error occurs, open **Details**. Use **RU** and **EN** to change the installer language.
- **You have several copies of the game.** Select each game folder in turn in the installer. Each copy has its own loader files. Copies that share the same Documents folder share mods, settings and bans. Updating or removing a mod affects all of those copies.

## Files and backups

| Path | Contents |
| --- | --- |
| `Assets\DLC\NetModLoader` in the game folder | Loader files, local copies of menu screens and version information in `NetModLoader.install`. |
| `Documents\My Games\Sid Meier's Civilization 5\MODS\Net Mod Loader (v 1)` | Startup files `Action.lua` and `NetModLoader.modinfo`. Workshop installations also include `NetModLoaderSetup.exe` and `NetModLoaderSetup.modinfo`. |
| `Documents\My Games\Sid Meier's Civilization 5\ModUserData` | Mod settings, the Host Guard ban list and nickname history. Removing the mod preserves this data. |
| `%LOCALAPPDATA%\NetModLoader\Backups` | Net Mod Loader backups with original paths in `locations.txt`. Existing mod backups in the `Modules` subfolder are preserved. |

The installer leaves the original game executables, GameCore and UI files unchanged. When you update a Workshop installation, the new EXE replaces the previous one in the same folder. GitHub installations don’t need a separate EXE in `MODS`.

When you update or remove a mod, Net Mod Loader keeps the previous version temporarily in case something goes wrong. It deletes that copy once the operation succeeds. Files you added to the mod folder stay there during updates. If you remove the mod, you’ll find those files next to `MODS` in a separate folder with a name like `NetModLoader-HostGuard-…`.

To restore a damaged mod, close the game, move the mod folder outside `MODS`, start the game and reinstall the mod from **Multiplayer Mods**.

The installer needs write access to the game and mod folders. Network paths and reparse points in managed folders are unsupported. Game paths containing non-Latin characters need an available Windows short name. If your game still has direct Host Guard edits or an `Assets\DLC\HostGuard` folder, make a backup and restore the original game files before installing the loader.
