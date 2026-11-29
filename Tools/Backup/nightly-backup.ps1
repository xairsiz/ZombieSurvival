<#
  Dead Valley nightly backup (CORE001). Run by the Windows task "DeadValley Nightly Backup".

  What it does:
    1. Waits (up to 4 hours) while a game or a Unity batch job is running.
    2. Takes a snapshot of the whole project as it is now, uncommitted work included, as a git
       commit that touches nothing in the working copy (temporary index, no branch moved).
    3. Pushes every branch, tag and that snapshot, with their LFS files, to a backup repository
       on another disk (D:\Backups\DeadValley\DeadValley.git).
    4. Zips the generated map data (git leaves it out) and the Obsidian vault when they changed.
    5. Drops old snapshots and zips, checks the backup, and writes the result to backup.log.

  Restore steps: Tools/Backup/README.md. Run it by hand with:
    powershell -ExecutionPolicy Bypass -File Tools\Backup\nightly-backup.ps1 [-NoWait]
#>
param(
    [string]$Project   = 'C:\Users\basla\ZombieSurvival',
    [string]$Vault     = 'C:\Users\basla\Desktop\Obsidian-Workflow-main',
    [string]$Dest      = 'D:\Backups\DeadValley',
    [int]$KeepSnapshotDays = 30,
    [int]$KeepGeneratedZips = 3,
    [int]$KeepVaultZips = 14,
    [int]$MaxWaitMinutes = 240,
    [switch]$NoWait
)

$ErrorActionPreference = 'Stop'
$inv = [System.Globalization.CultureInfo]::InvariantCulture
try { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' } catch {}

$mirror   = Join-Path $Dest 'DeadValley.git'
$genDir   = Join-Path $Dest 'Generated'
$vaultDir = Join-Path $Dest 'Vault'
$logFile  = Join-Path $Dest 'backup.log'
$status   = Join-Path $Dest 'last-backup.txt'
$failFlag = Join-Path $Project 'BACKUP-FAILED.txt'
New-Item -ItemType Directory -Force -Path $Dest, $genDir, $vaultDir | Out-Null

function Write-Log([string]$msg) {
    $line = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss', $inv) + '  ' + $msg
    Add-Content -Path $logFile -Value $line -Encoding UTF8
    Write-Output $line
}

# Run git, log its output, throw on a non-zero exit. (PowerShell 5.1 turns native stderr into
# error records; keep them as text and judge success by the exit code only.)
function Invoke-Git {
    param([string[]]$GitArgs, [switch]$Quiet)
    $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    $out = & git @GitArgs 2>&1 | ForEach-Object { "$_" }
    $code = $LASTEXITCODE
    $ErrorActionPreference = $old
    if (-not $Quiet) { foreach ($l in $out) { if ($l.Trim()) { Write-Log ('    git: ' + $l) } } }
    if ($code -ne 0) { throw ('git ' + ($GitArgs -join ' ') + ' failed with exit code ' + $code + ': ' + ($out -join ' | ')) }
    return $out
}

function Get-Busy {
    $games = 'League of Legends', 'left4dead2', 'ZombieSurvival'
    foreach ($g in $games) { if (Get-Process -Name $g -ErrorAction SilentlyContinue) { return "game running: $g" } }
    $unity = Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -and $_.CommandLine -match '-batchmode' }
    if ($unity) { return 'Unity batch job running' }
    return $null
}

# Newest write time of any file in a folder (to skip zips when nothing changed)
function Get-NewestWrite([string]$path, [string[]]$skip) {
    $newest = [datetime]::MinValue
    Get-ChildItem -LiteralPath $path -Recurse -File -Force -ErrorAction SilentlyContinue | ForEach-Object {
        $f = $_
        foreach ($s in $skip) { if ($f.FullName -like $s) { return } }
        if ($f.LastWriteTime -gt $newest) { $newest = $f.LastWriteTime }
    }
    return $newest
}

# Zip $items (names inside $parent) to $zipDir\$prefix-<stamp>.zip, keep the newest $keep
function New-Zip([string]$parent, [string[]]$items, [string]$zipDir, [string]$prefix, [int]$keep, [string]$stamp) {
    $final = Join-Path $zipDir ($prefix + '-' + $stamp + '.zip')
    $temp  = $final + '.partial'
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Force }
    $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    # --format zip explicitly: -a would pick the format from the ".partial" suffix and write a plain tar
    $out = & tar.exe --format zip -c -f $temp -C $parent @items 2>&1 | ForEach-Object { "$_" }
    $code = $LASTEXITCODE
    $ErrorActionPreference = $old
    if ($code -ne 0) { throw ('tar failed (' + $code + '): ' + ($out -join ' | ')) }
    $fs = [System.IO.File]::OpenRead($temp); $magic = New-Object byte[] 2; [void]$fs.Read($magic, 0, 2); $fs.Close()
    if ($magic[0] -ne 0x50 -or $magic[1] -ne 0x4B) { throw "$temp is not a zip file" }
    $count = (& tar.exe -t -f $temp | Measure-Object).Count
    if ($count -lt 1) { throw "zip $temp is empty" }
    Move-Item -LiteralPath $temp -Destination $final -Force
    $mb = [math]::Round((Get-Item -LiteralPath $final).Length / 1MB, 1)
    Write-Log ("  zipped $prefix-$stamp.zip ($count entries, $mb MB)")
    Get-ChildItem -LiteralPath $zipDir -Filter ($prefix + '-*.zip') | Sort-Object Name -Descending |
        Select-Object -Skip $keep | ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force; Write-Log ('  removed old ' + $_.Name) }
}

$started = Get-Date
# Seconds included: two runs in the same minute once produced the same snapshot name and the second push was refused
$stamp = $started.ToString('yyyy-MM-dd-HHmmss', $inv)
Write-Log "=== backup $stamp started"

try {
    # 1. Wait while the user plays or Unity is building
    if (-not $NoWait) {
        $waited = 0
        while (($busy = Get-Busy) -and $waited -lt $MaxWaitMinutes) {
            if ($waited -eq 0) { Write-Log "  waiting: $busy" }
            Start-Sleep -Seconds 600; $waited += 10
        }
        if ($busy) { Write-Log "  still busy after $MaxWaitMinutes min ($busy); backing up anyway at low priority" }
        elseif ($waited -gt 0) { Write-Log "  waited $waited min" }
    }

    Set-Location -LiteralPath $Project
    $env:GIT_AUTHOR_NAME = 'Dead Valley nightly backup'; $env:GIT_AUTHOR_EMAIL = 'backup@deadvalley.local'
    $env:GIT_COMMITTER_NAME = $env:GIT_AUTHOR_NAME;      $env:GIT_COMMITTER_EMAIL = $env:GIT_AUTHOR_EMAIL
    $env:GIT_TERMINAL_PROMPT = '0'

    # 2. Snapshot through a temporary index: the real index, branch and files stay untouched
    $gitDir = (Invoke-Git @('rev-parse', '--absolute-git-dir') -Quiet | Select-Object -Last 1).Trim()
    $tmpIndex = Join-Path $gitDir 'backup-index'
    $realIndex = Join-Path $gitDir 'index'
    if (Test-Path -LiteralPath $realIndex) { Copy-Item -LiteralPath $realIndex -Destination $tmpIndex -Force }
    $env:GIT_INDEX_FILE = $tmpIndex
    try {
        Invoke-Git @('add', '-A') -Quiet | Out-Null
        $tree = (Invoke-Git @('write-tree') -Quiet | Select-Object -Last 1).Trim()
    } finally {
        Remove-Item Env:\GIT_INDEX_FILE -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $tmpIndex -Force -ErrorAction SilentlyContinue
    }
    $head = (Invoke-Git @('rev-parse', 'HEAD') -Quiet | Select-Object -Last 1).Trim()
    $headTree = (Invoke-Git @('rev-parse', 'HEAD^{tree}') -Quiet | Select-Object -Last 1).Trim()
    $branch = (Invoke-Git @('rev-parse', '--abbrev-ref', 'HEAD') -Quiet | Select-Object -Last 1).Trim()
    $snapRef = $null
    # Same uncommitted work as the newest snapshot already in the backup: nothing new to keep
    $lastSnapTree = $null
    if (Test-Path -LiteralPath (Join-Path $mirror 'HEAD')) {
        $lastSnap = Invoke-Git @('--git-dir', $mirror, 'for-each-ref', '--sort=-refname', '--count=1', '--format=%(refname)', 'refs/backup/snapshots/') -Quiet |
            Where-Object { $_ -match 'refs/backup/snapshots/' } | Select-Object -First 1
        if ($lastSnap) { $lastSnapTree = (Invoke-Git @('--git-dir', $mirror, 'rev-parse', ($lastSnap.Trim() + '^{tree}')) -Quiet | Select-Object -Last 1).Trim() }
    }
    if ($tree -ne $headTree -and $tree -eq $lastSnapTree) {
        Write-Log "  uncommitted work on $branch is the same as in $($lastSnap.Trim()); no new snapshot"
    } elseif ($tree -ne $headTree) {
        $msg = "Nightly snapshot $stamp (uncommitted work on $branch)"
        $snap = (Invoke-Git @('commit-tree', $tree, '-p', $head, '-m', $msg) -Quiet | Select-Object -Last 1).Trim()
        $snapRef = 'refs/backup/snapshots/' + $stamp
        Write-Log "  snapshot $($snap.Substring(0,10)) of uncommitted work on $branch"
    } else {
        Write-Log "  no uncommitted changes; $branch is at $($head.Substring(0,10))"
    }

    # 3. Push to the backup repository on the other disk
    if (-not (Test-Path -LiteralPath (Join-Path $mirror 'HEAD'))) {
        Invoke-Git @('init', '--bare', '-b', 'main', $mirror) | Out-Null
        Write-Log "  created backup repository $mirror"
    }
    $mirrorUrl = 'file:///' + ($mirror -replace '\\', '/')
    $refspecs = @('+refs/heads/*:refs/heads/*', '+refs/tags/*:refs/tags/*')
    if ($snapRef) { $refspecs += ($snap + ':' + $snapRef) }
    Invoke-Git (@('push', '--quiet', $mirrorUrl) + $refspecs) | Out-Null
    # The pre-push hook already sends LFS files; push them again explicitly so nothing depends on the hook
    Invoke-Git @('lfs', 'push', '--all', $mirrorUrl) -Quiet | Out-Null
    if ($snapRef) { Invoke-Git @('lfs', 'push', $mirrorUrl, $snap) -Quiet | Out-Null }
    Write-Log "  pushed branches, tags$(if ($snapRef) { ' and snapshot' }) with LFS files to $mirror"

    # Every LFS file of the branch tip and the snapshot must be in the backup repository
    $check = @($head); if ($snapRef) { $check += $snap }
    $missing = 0; $lfsCount = 0
    foreach ($c in $check) {
        foreach ($line in (Invoke-Git @('lfs', 'ls-files', '--long', $c) -Quiet)) {
            if ($line -match '^([0-9a-f]{64}) [\*\-] ') {
                $oid = $Matches[1]; $lfsCount++
                $p = Join-Path $mirror ('lfs\objects\' + $oid.Substring(0, 2) + '\' + $oid.Substring(2, 2) + '\' + $oid)
                if (-not (Test-Path -LiteralPath $p)) { $missing++; if ($missing -le 5) { Write-Log "  missing LFS file $oid" } }
            }
        }
    }
    if ($missing -gt 0) { throw "$missing of $lfsCount LFS files are missing from the backup repository" }
    Write-Log "  all $lfsCount LFS files are in the backup repository"

    # Old snapshots: keep $KeepSnapshotDays days, and always the newest 7
    $snaps = Invoke-Git @('--git-dir', $mirror, 'for-each-ref', '--format=%(refname)', 'refs/backup/snapshots/') -Quiet |
        Where-Object { $_ -match 'refs/backup/snapshots/' } | Sort-Object -Descending
    $cutoff = $started.AddDays(-$KeepSnapshotDays).ToString('yyyy-MM-dd', $inv)
    $i = 0
    foreach ($r in $snaps) {
        $i++
        $day = ($r -replace '^refs/backup/snapshots/', '').Substring(0, 10)
        if ($i -gt 7 -and $day -lt $cutoff) { Invoke-Git @('--git-dir', $mirror, 'update-ref', '-d', $r) -Quiet | Out-Null; Write-Log "  dropped old snapshot $r" }
    }

    # Check the backup repository
    Invoke-Git @('--git-dir', $mirror, 'fsck', '--connectivity-only', '--no-progress') -Quiet | Out-Null
    $mirrorHead = (Invoke-Git @('--git-dir', $mirror, 'rev-parse', "refs/heads/$branch") -Quiet | Select-Object -Last 1).Trim()
    if ($mirrorHead -ne $head) { throw "backup repository has $branch at $mirrorHead, expected $head" }
    if ($snapRef) {
        $m = (Invoke-Git @('--git-dir', $mirror, 'rev-parse', $snapRef) -Quiet | Select-Object -Last 1).Trim()
        if ($m -ne $snap) { throw "snapshot $snapRef missing from the backup repository" }
    }
    Invoke-Git @('--git-dir', $mirror, 'gc', '--auto', '--quiet') -Quiet | Out-Null
    Write-Log '  backup repository checked'

    # 4. Generated map data (not in git): zip it when it changed since the newest zip
    $genSrc = Join-Path $Project 'Assets\_Project\Generated'
    if (Test-Path -LiteralPath $genSrc) {
        $lastZip = Get-ChildItem -LiteralPath $genDir -Filter 'Generated-*.zip' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        $newest = Get-NewestWrite $genSrc @()
        if (-not $lastZip -or $newest -gt $lastZip.LastWriteTime) {
            New-Zip (Join-Path $Project 'Assets\_Project') @('Generated', 'Generated.meta') $genDir 'Generated' $KeepGeneratedZips $stamp
        } else { Write-Log '  generated map data unchanged since the last zip' }
    }

    # Obsidian vault (all the design notes, tickets and QA notes)
    if (Test-Path -LiteralPath $Vault) {
        $lastZip = Get-ChildItem -LiteralPath $vaultDir -Filter 'Vault-*.zip' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        $newest = Get-NewestWrite $Vault @('*\.obsidian\workspace*')
        if (-not $lastZip -or $newest -gt $lastZip.LastWriteTime) {
            New-Zip (Split-Path $Vault -Parent) @(Split-Path $Vault -Leaf) $vaultDir 'Vault' $KeepVaultZips $stamp
        } else { Write-Log '  vault unchanged since the last zip' }
    }

    # 5. Off-site: the private GitHub repository (remote "origin"). Last, so a slow network never holds
    # up the local copy. Never asks for a sign-in (no window at night); a stalled upload gives up after
    # a minute. Branches are pushed without force: if GitHub is ahead, the push fails and says so.
    $offsite = 'no off-site remote'
    if ((Invoke-Git @('remote') -Quiet) -contains 'origin') {
        $env:GCM_INTERACTIVE = 'never'
        try {
            $net = @('-c', 'http.lowSpeedLimit=1000', '-c', 'http.lowSpeedTime=60')
            $spec = @('refs/heads/*:refs/heads/*', 'refs/tags/*:refs/tags/*')
            if ($snapRef) { $spec += ($snap + ':' + $snapRef) }
            Invoke-Git ($net + @('push', '--quiet', 'origin') + $spec) | Out-Null
            if ($snapRef) { Invoke-Git ($net + @('lfs', 'push', 'origin', $snap)) -Quiet | Out-Null }
            $remote = Invoke-Git ($net + @('ls-remote', 'origin', 'refs/heads/*', 'refs/backup/snapshots/*')) -Quiet |
                Where-Object { $_ -match '^[0-9a-f]{40}\s' }
            $remoteHead = ($remote | Where-Object { $_ -match "\srefs/heads/$([regex]::Escape($branch))$" } | Select-Object -First 1) -replace '\s.*$', ''
            if ($remoteHead -ne $head) { throw "GitHub has $branch at '$remoteHead', expected $head" }
            if ($snapRef -and -not ($remote | Where-Object { $_ -match "^$snap\s+$([regex]::Escape($snapRef))$" })) { throw "snapshot $snapRef is not on GitHub" }
            # Same snapshot rule as on D:
            $remoteSnaps = $remote | ForEach-Object { ($_ -split '\s+')[1] } | Where-Object { $_ -like 'refs/backup/snapshots/*' } | Sort-Object -Descending
            $i = 0
            foreach ($r in $remoteSnaps) {
                $i++
                $day = ($r -replace '^refs/backup/snapshots/', '').Substring(0, 10)
                if ($i -gt 7 -and $day -lt $cutoff) { Invoke-Git ($net + @('push', '--quiet', 'origin', '--delete', $r)) -Quiet | Out-Null; Write-Log "  dropped old snapshot $r on GitHub" }
            }
            $offsite = 'GitHub OK'
            Write-Log "  pushed to GitHub (origin) and checked: $branch at $($head.Substring(0,10))$(if ($snapRef) { ' and the snapshot' })"
        } catch {
            $offsite = 'GitHub push FAILED: ' + $_.Exception.Message
            Write-Log "  $offsite"
        }
    }

    # 6. The Obsidian vault's own private GitHub repository: commit tonight's note changes and push them.
    # Refuses to commit or push when something that looks like a key or password is in the changes.
    $vaultState = 'vault not under git'
    if (Test-Path -LiteralPath (Join-Path $Vault '.git')) {
        $env:GCM_INTERACTIVE = 'never'
        Push-Location -LiteralPath $Vault
        try {
            # git keeps no empty folders, and the vault's empty Kanban phase folders must survive a restore
            $kept = 0
            Get-ChildItem -LiteralPath $Vault -Recurse -Directory -Force -ErrorAction SilentlyContinue |
                Where-Object { $_.FullName -notmatch '\\\.git(\\|$)' -and -not (Get-ChildItem -LiteralPath $_.FullName -Force | Select-Object -First 1) } |
                ForEach-Object { New-Item -ItemType File -Path (Join-Path $_.FullName '.gitkeep') | Out-Null; $kept++ }
            if ($kept -gt 0) { Write-Log "  kept $kept new empty vault folder(s) with a .gitkeep" }
            Invoke-Git @('add', '-A') -Quiet | Out-Null
            # Secret guard 1: key patterns in the lines being added. Only file names are reported, never the
            # text, so a real key can't end up in the log, the status file or the session brief.
            $pattern = 'ghp_[A-Za-z0-9]{20}|github_pat_[A-Za-z0-9_]{20}|sk-[A-Za-z0-9_-]{20}|AKIA[0-9A-Z]{16}|AIza[0-9A-Za-z_-]{35}|xox[bpas]-[A-Za-z0-9-]{10}|-----BEGIN [A-Z ]*PRIVATE KEY-----'
            $hits = @(); $file = ''
            foreach ($l in (Invoke-Git @('diff', '--cached', '-U0', '--no-color') -Quiet)) {
                if ($l -like '+++ *') { $file = $l -replace '^\+\+\+ (b/)?', '' }
                elseif ($l -like '+*' -and $l -cmatch $pattern -and $hits -notcontains $file) { $hits += $file }
            }
            # Secret guard 2: filled-in key fields in plugin settings (field names only)
            Get-ChildItem -LiteralPath $Vault -Recurse -File -Filter 'data.json' -ErrorAction SilentlyContinue |
                Where-Object { $_.FullName -like '*\plugins\*' } | ForEach-Object {
                    $text = Get-Content -LiteralPath $_.FullName -Raw
                    $m = [regex]::Matches($text, '"([^"]*)"\s*:\s*"([^"]{8,})"')
                    foreach ($x in $m) {
                        # CultureInvariant: on Turkish Windows a plain -match lowercases "I" to dotless "ı",
                        # so "API" never matched "api" and a filled-in openAIAPIToken slipped through
                        if ([regex]::IsMatch($x.Groups[1].Value, '(api[_-]?key|api[_-]?token|access[_-]?token|auth[_-]?token|secret|password)$', 'IgnoreCase, CultureInvariant')) {
                            $hits += ($_.FullName.Substring($Vault.Length + 1) + ' (field ' + $x.Groups[1].Value + ')')
                        }
                    }
                }
            if ($hits.Count -gt 0) {
                Invoke-Git @('reset', '-q') -Quiet | Out-Null
                throw ("possible key or password in " + ($hits -join ', ') + "; vault not committed or pushed. Remove it, or move it out of the vault")
            }
            $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
            & git diff --cached --quiet 2>$null; $changed = ($LASTEXITCODE -ne 0)
            $ErrorActionPreference = $old
            if ($changed) {
                Invoke-Git @('commit', '-q', '-m', "Nightly vault snapshot $stamp") -Quiet | Out-Null
                Write-Log '  committed the vault''s changes'
            } else { Write-Log '  no vault changes to commit' }
            $vhead = (Invoke-Git @('rev-parse', 'HEAD') -Quiet | Select-Object -Last 1).Trim()
            $vbranch = (Invoke-Git @('rev-parse', '--abbrev-ref', 'HEAD') -Quiet | Select-Object -Last 1).Trim()
            $net = @('-c', 'http.lowSpeedLimit=1000', '-c', 'http.lowSpeedTime=60')
            Invoke-Git ($net + @('push', '--quiet', 'origin', "refs/heads/$($vbranch):refs/heads/$($vbranch)")) | Out-Null
            $vremote = (Invoke-Git ($net + @('ls-remote', 'origin', "refs/heads/$vbranch")) -Quiet | Where-Object { $_ -match '^[0-9a-f]{40}\s' } | Select-Object -First 1) -replace '\s.*$', ''
            if ($vremote -ne $vhead) { throw "vault repository on GitHub has $vbranch at '$vremote', expected $vhead" }
            $vaultState = 'vault GitHub OK'
            Write-Log "  pushed the vault to GitHub and checked: $vbranch at $($vhead.Substring(0,10))"
        } catch {
            $vaultState = 'vault push FAILED: ' + $_.Exception.Message
            Write-Log "  $vaultState"
        } finally { Pop-Location }
    }

    $mins = [math]::Round(((Get-Date) - $started).TotalMinutes, 1)
    $free = [math]::Round((Get-PSDrive ($Dest.Substring(0, 1))).Free / 1GB, 1)
    $summary = "$stamp  branch $branch at $($head.Substring(0,10))$(if ($snapRef) { ', snapshot ' + $snapRef }); D: copy OK; $offsite; $vaultState  ($mins min, $free GB free on $($Dest.Substring(0,2)))"
    if ($offsite -like 'GitHub push FAILED*' -or $vaultState -like 'vault push FAILED*') {
        $warn = "WARNING $summary"
        Set-Content -Path $status -Value $warn -Encoding UTF8
        Set-Content -Path $failFlag -Value ("The nightly backup reached D:, but a GitHub push failed. See $logFile`r`n$warn") -Encoding UTF8
        Write-Log "=== done with a warning: $warn"
        exit 2
    }
    $ok = "OK $summary"
    Set-Content -Path $status -Value $ok -Encoding UTF8
    if (Test-Path -LiteralPath $failFlag) { Remove-Item -LiteralPath $failFlag -Force }
    Write-Log "=== done: $ok"
    exit 0
}
catch {
    $err = "FAILED $stamp  $($_.Exception.Message)"
    Write-Log "=== $err"
    Set-Content -Path $status -Value $err -Encoding UTF8
    Set-Content -Path $failFlag -Value ("The nightly backup failed. See $logFile`r`n$err") -Encoding UTF8
    exit 1
}
