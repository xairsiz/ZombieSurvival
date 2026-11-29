# Backup and restore (CORE001)

## What is kept where
| What | Where | How long |
|---|---|---|
| Code, scenes, prefabs, sounds, models, settings: every commit | `C:\Users\basla\ZombieSurvival\.git` (this repository) | for ever |
| Same, copied every night | `D:\Backups\DeadValley\DeadValley.git` (second SSD) | for ever |
| Same, off-site, every night | private GitHub repository `https://github.com/xairsiz/ZombieSurvival` (remote `origin`) | for ever |
| Uncommitted work at the time of the nightly backup | `refs/backup/snapshots/<date-time>` in the D: and GitHub repositories | 30 days (the newest 7 always) |
| Generated map data (`Assets/_Project/Generated`, 350 MB, left out of git) | `D:\Backups\DeadValley\Generated\Generated-<date>.zip` | newest 3 |
| Obsidian vault (design notes, tickets, QA notes) | `D:\Backups\DeadValley\Vault\Vault-<date>.zip` (with its history) | newest 14 |
| Same, off-site: the vault is its own git repository; each night's changes are committed and pushed | private GitHub repository `https://github.com/xairsiz/DeadValley-Vault` | for ever |
| Result of the last run | `D:\Backups\DeadValley\last-backup.txt` and `backup.log` | |

The Windows task **DeadValley Nightly Backup** runs `nightly-backup.ps1` at 04:00, or at the next start-up if the
PC was off.
- It waits while League of Legends, Left 4 Dead 2, the built game or a Unity batch job is running (up to 4 hours).
- It runs at low priority with no window, and never asks for a GitHub sign-in.
- `last-backup.txt` starts with `OK` when both copies worked, `WARNING` when D: worked but GitHub did not, and
  `FAILED` when the local copy failed.
- On a warning or a failure it also writes `BACKUP-FAILED.txt` in the project folder.

The vault step refuses to commit or push when a key or password appears in a note or a plugin's settings
(status `WARNING`, naming only the file and field). The map-data zips are only on D:; the map can be rebuilt from
the code.

## Run it by hand
```powershell
Start-ScheduledTask -TaskName 'DeadValley Nightly Backup'
```
or, to watch it: `powershell -ExecutionPolicy Bypass -File Tools\Backup\nightly-backup.ps1 -NoWait`

If GitHub asks for a sign-in again (status `WARNING`), run `git credential-manager github login --browser`.

## Restore
1. Clone the backup into an empty folder (the LFS files come with it), from D:
   ```powershell
   git clone D:\Backups\DeadValley\DeadValley.git C:\Users\basla\ZombieSurvival-restored
   ```
   or, if D: is gone too, from GitHub:
   ```powershell
   git clone https://github.com/xairsiz/ZombieSurvival.git C:\Users\basla\ZombieSurvival-restored
   ```
2. To get the uncommitted work of a given night instead of the last commit:
   ```powershell
   cd C:\Users\basla\ZombieSurvival-restored
   git fetch origin "refs/backup/*:refs/backup/*"
   git for-each-ref refs/backup/snapshots
   git switch -c restored refs/backup/snapshots/2026-11-29-0400
   git lfs pull
   ```
3. Unzip the newest `D:\Backups\DeadValley\Generated\Generated-<date>.zip` into `Assets\_Project\`
   (it holds `Generated\` and `Generated.meta`). Without it, rebuild the map:
   `ZS.EditorTools.PrototypeBuilder.BatchBuild`.
4. Open the folder in Unity 6000.5.7f1. The first open rebuilds `Library\` (takes a while).
5. Vault: `git clone https://github.com/xairsiz/DeadValley-Vault.git C:\Users\basla\Desktop\Obsidian-Workflow-main`,
   or unzip the newest `Vault-<date>.zip` onto the Desktop.

Use Windows `tar.exe` or Explorer for the zips: Git Bash's `tar` reads `D:` as a network host.

## Restore tests (2026-11-29)
1. **From D:**
   - Cloned into an empty folder and switched to the newest snapshot. All 1,686 LFS files came with it.
   - Unzipped the map data. All 4,655 files had the same content as the original; 118 text files came back with
     Windows line endings.
   - Opened the copy in Unity (6.5 min import, no compile errors) and ran the PlayMode suite on it: 30 of 30 passed.
2. **From GitHub:**
   - Cloned into an empty folder and switched to the newest snapshot. All 1,686 LFS files downloaded, and
     `git lfs fsck` was OK.
   - Every file matched the original. (The only gap in both tests was two empty placeholder folders under
     `SourceAssets/Mixamo`: git does not store empty folders.)
