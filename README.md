# Star Wars: Legends of the Old Republic

SWLOR is a Neverwinter Nights: Enhanced Edition persistent world. This repository holds its C# server, module content, and desktop toolset.

[Website](https://starwarsnwn.com/) · [Discord](https://discord.gg/MyQAM6m)

- **Send a ZIP** (areas, blueprints, scripts): [install the toolset](#install-the-toolset).
- **Test in game or contribute through Git**: [set up the source checkout](#set-up-the-source-checkout).

## Install the toolset

You need nothing else installed: no Git, .NET SDK, Python, or Docker.

1. Download a package from [the current toolset release](https://github.com/zunath/SWLOR_NWN/releases/tag/toolset-latest): the Windows installer or portable ZIP, or the Linux x64 AppImage or tar.gz. Do not use GitHub's "Source code" ZIP.
2. Install and open SWLOR Toolset. On Linux, run `chmod +x *.AppImage` first.
3. Select **Create SWLOR workspace** and choose a folder for your work.
4. Optional: select **Locate Neverwinter Nights** for base-game models and tiles.
5. Edit, save, then run **Tools → Run Validation**.
6. Use **File → Export Contribution** and send the ZIP to a maintainer.

The first workspace downloads SWLOR assets; later workspaces reuse them. Updating the toolset keeps your files. **Help → Check for Updates** updates the installer and AppImage builds; for portable archives, download the newer archive. Linux builds are tested on Ubuntu 24.04 and need X11 or Wayland with XWayland.

Conversation changes need a matching server build before you can test them in game. The maintainer builds and tests your contribution.

To open a pull request from your own fork instead, use the source checkout below. More detail: [toolset guide](SWLOR.Toolset/README.md).

## Set up the source checkout

Windows:

1. Install [Git](https://git-scm.com/downloads) and a stable [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.100 or newer; release candidates do not work).
2. Fork this repository and clone your fork: `git clone https://github.com/<your_username>/SWLOR_NWN.git`
3. Run **Setup.cmd** in the checkout.

Linux (Ubuntu 24.04):

1. Install Git and the .NET SDK as above, then the libraries:
   `sudo apt-get install libpcre3 libsqlite3-0 libfontconfig1 libx11-6 libxrandr2 libxfixes3 libxi6 libxcursor1 libice6 libsm6 libglib2.0-0t64 libgl1 libgl1-mesa-dri`
2. Fork and clone as above.
3. Run `./Setup.sh` in the checkout.

Setup initializes the pinned `SWLOR_Haks` submodule, prepares the native NWN tools, and builds the toolset. On Linux it downloads checksum-verified tools into `~/.local/share/SWLOR.Toolset/NativeTools`. It needs no Python and no IDE.

| Windows | Linux | What it does |
|---|---|---|
| `Setup.cmd` | `./Setup.sh` | Prepares the checkout and builds the toolset |
| `CheckSetup.cmd` | `./CheckSetup.sh` | Lists missing prerequisites without changing submodules, native tools, or containers (builds the small checker on first run) |
| `StartToolset.cmd` | `./StartToolset.sh` | Builds and opens the toolset |
| `StartServer.cmd` | `./StartServer.sh` | Packs the module, deploys it, and runs a local server (slow the first time; Ctrl+C stops it) |

## Test an area change and submit it

For local testing install NWN:EE and start Docker Desktop with Linux containers on Windows, or Docker Engine with the Compose plugin on Linux. Visual Studio is optional. `CheckSetup.cmd -Profile Server` or `./CheckSetup.sh --profile Server` checks the prerequisites. **Test Module** prepares the server itself.

1. After setup, run `git switch -c my-area` inside your clone. Start `StartToolset.cmd` or `./StartToolset.sh`.
2. Check the **Repository** path above the editor. It should end in your clone's `SWLOR_NWN/Module`. If prompted, choose **Open repository module**. **Create SWLOR workspace** downloads a separate copy for ZIP contributions.
3. Under **Module Contents**, open an area. For a quick check, open `ooc_area`, the starting area. In **Inspector → Area → General**, change **Name** to something recognizable, then save. Run `git status --short` in the clone. For a name change, expect just `Module/are/ooc_area.are.json`.
4. Click **Test Module** (Ctrl+F9). The first run builds the HAKs and TLK and may take several minutes. If prompted, choose your NWN client. If the client needs assets, follow the [one-time profile setup](#client-and-dm-setup) below and click again.
5. The toolset saves, packs, deploys to the **Local server** folder, starts or restarts Docker's game server and connects. Check the area name in game. As a DM, open **Chooser → Areas**, search for `ooc`, and select the result to confirm its name and `ooc_area` resref. For each further edit, close the game client and use **Test Module** again. You can use **Test as DM** to visit other areas.
6. Undo the example rename and save. Make and test your intended changes, then run **Tools → Run Validation**. Review `git status --short` and `git diff`. Stage only the files you intend to submit, including new resources. For example, for a change to the bank area's properties:

   ```sh
   git add Module/are/bank.are.json
   git diff --cached
   git commit -m "Update the bank area"
   git push -u origin my-area
   ```

7. Open a pull request from your fork's branch to `zunath/SWLOR_NWN` on `master`. Describe what you changed and how you tested it. Include an in-game screenshot. Keep `debugserver`, passwords and keys private.

When finished, run `docker compose -p debugserver -f debugserver/docker-compose.yml down` from the checkout to stop the local stack. Close any running StartServer session with Ctrl+C first.

### Client and DM setup

- **Client assets.** Launch NWN once to create your profile, then close it. In the profile's `nwn.ini`, back up your current settings and set `HAK` and `TLK` under `[Alias]` to the absolute paths shown by Test Module. For a Windows clone at `C:\git\SWLOR_NWN`, use the example below. If you prefer to keep your existing paths, copy the matching files into those folders and refresh the copies when the HAKs change. Leave the client modules path alone.
- **DM access.** Join once as a player. In `debugserver/logs/nwserverLog1.txt`, find your **eight-character public key** in parentheses on your `Joined as Player` line. In your clone's local `debugserver/swlor.env`, set `SWLOR_SUPER_ADMIN_CD_KEY` to that public key and `NWN_DMPASSWORD` to a password for local use. This grants that key local admin rights. Never use your private game key. Close the client and choose **Test as DM**, then select a DM avatar.

```ini
[Alias]
HAK=C:\git\SWLOR_NWN\debugserver\hak
TLK=C:\git\SWLOR_NWN\debugserver\tlk
```

### Where edits go

**Save** updates the open folder's editable files. **Pack Module** builds the `.mod` and copies it to an already prepared server. **Test Module** also prepares the server and loads the new pack. The server reads `debugserver/modules/Star Wars LOR v2.mod`. Neither that directory nor `SWLOR.Toolset/Workspace` (C# source) is an editing workspace.

If you saved elsewhere, leave that folder intact. **File → Workspaces → Open repository module** selects this checkout for the next launch. Reopen the toolset. Switching folders copies nothing.

- For a downloaded workspace containing `swlor-workspace.json`, use **File → Export Contribution** while it is open. Send the ZIP to a maintainer or [import it on a clean branch](SWLOR.Toolset/README.md#import-a-contribution).
- For another checkout, commit in that checkout and bring the changes over with Git.

## Troubleshooting

**"Install a stable .NET 10 SDK" or "compatible SDK not found":** `global.json` accepts only stable .NET 10 SDKs. Install one, reopen your terminal, and run `dotnet --version` in the checkout. It must print `10.x.x` without a `-rc` or `-preview` suffix.

**Missing source assets:** run `Setup.cmd` or `./Setup.sh`. On Linux, if a required library is installed outside the system search path, include its absolute directory in `LD_LIBRARY_PATH` for setup.

**"The native tool cache is incomplete":** close the toolset, delete the folder named in the message, and rerun setup.

**Docker unavailable:** start Docker, then rerun the server check above.

**My edit is missing in game.** Check both paths above the editor, confirm the change in Git, then use **Test Module**. Check Output for the deployed module path. Starting the runner alone reuses the last deployment. `StartServer.cmd` or `./StartServer.sh` repacks the checkout. On Windows, Visual Studio's **Rebuild** of the server project repacks before its normal deployment. Restart the server after a manual deployment.

Still stuck? Ask on [Discord](https://discord.gg/MyQAM6m) and include the setup error or the toolset's Output messages. Do not delete unrelated Docker containers, images, or game profiles.
