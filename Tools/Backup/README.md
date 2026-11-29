# Backup and restore (CORE001)

## What is kept where
| What | Where | How long |
|---|---|---|
| Code, scenes, prefabs, sounds, models, settings: every commit | `C:\Users\basla\ZombieSurvival\.git` (this repository) | for ever |
| Same, copied every night | `D:\Backups\DeadValley\DeadValley.git` (second SSD) | for ever |
| Uncommitted work at the time of the nightly backup | `refs/backup/snapshots/<date>` in the D: repository | 30 days (the newest 7 always) |
| Generated map data (`Assets/_Project/Generated`, 350 MB, left out of git) | `D:\Backups\DeadValley\Generated\Generated-<date>.zip` | newest 3 |
| Obsidian vault (design notes, tickets, QA notes) | `D:\Backups\DeadValley\Vault\Vault-<date>.zip` | newest 14 |
| Result of the last run | `D:\Backups\DeadValley\last-backup.txt` and `backup.log` | |

The Windows task **DeadValley Nightly Backup** runs `nightly-backup.ps1` at 04:00, or at the next start-up if the
PC was off. It waits while League of Legends, Left 4 Dead 2, the built game or a Unity batch job is running
(up to 4 hours), runs at low priority with no window, and writes `BACKUP-FAILED.txt` in the project folder if
it fails.

Not off-site yet: a fire or theft takes both disks. That needs a remote (GitHub, GitLab or Azure DevOps) and
the owner's account; see CORE001.

## Run it by hand
```powershell
Start-ScheduledTask -TaskName 'DeadValley Nightly Backup'
```
or, to watch it: `powershell -ExecutionPolicy Bypass -File Tools\Backup\nightly-backup.ps1 -NoWait`

## Restore
1. Clone the backup into an empty folder (the LFS files come with it):
   ```powershell
   git clone D:\Backups\DeadValley\DeadValley.git C:\Users\basla\ZombieSurvival-restored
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
5. Vault: unzip the newest `Vault-<date>.zip` onto the Desktop.

Use Windows `tar.exe` or Explorer for the zips: Git Bash's `tar` reads `D:` as a network host.

## Restore test (2026-11-29)
1. Cloned from D: into an empty folder and switched to the newest snapshot. All 1,686 LFS files came with it.
2. Unzipped the map data. All 4,655 files had the same content as the original; 118 text files came back with Windows line endings.
3. Opened the copy in Unity (6.5 min import, no compile errors) and ran the PlayMode suite on it: 30 of 30 passed.
