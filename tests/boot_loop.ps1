<#
.SYNOPSIS
  Starts the game of one test slot several times and checks that Chassis gets through its item patches every time.

.DESCRIPTION
  A start passes when the MelonLoader log shows "[Items] seat rules on N equippable Update method(s)." with the same N
  in every start. It fails when the process ends before that line, when the patching reports an error, or on a timeout.
  The game starts muted and behind the other windows, and only the processes started here are stopped. No save is
  loaded. The slot must be in this session's lease and hold the Chassis.dll under test.

  Exit code 0 when every start passed, 1 otherwise.

.EXAMPLE
  pwsh -File tests/boot_loop.ps1 -Slot mptest6 -Starts 20
#>
param(
    [Parameter(Mandatory = $true)][string]$Slot,
    [int]$Starts = 15,
    [int]$TimeoutSeconds = 120,
    # The workspace root; the default fits a checkout or worktree one level below it.
    [string]$Workspace = (Join-Path $PSScriptRoot '..\..\Workspace')
)

$ErrorActionPreference = 'Stop'
. (Join-Path $Workspace 'tools\session\quiet.lib.ps1')

$lease = python (Join-Path $Workspace 'tools\slots\slots.py') --json mine | ConvertFrom-Json
if (@($lease.lease.slots) -notcontains $Slot) { Write-Host "FAIL $Slot is not in this session's lease"; exit 1 }
$root = [string]$lease.lease.table.$Slot.root
$log = Join-Path $root 'MelonLoader\Latest.log'

if (Get-Process -Name 'Schedule I' -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$root\*" }) {
    Write-Host "FAIL a game is already running in $Slot"
    exit 1
}

$passed = 0
$counts = @()
for ($i = 1; $i -le $Starts; $i++) {
    $since = Get-Date
    $game = Start-TestGame -Root $root
    $result = $null
    while (-not $result -and ((Get-Date) - $since).TotalSeconds -lt $TimeoutSeconds) {
        Start-Sleep -Milliseconds 500
        $exited = $game.HasExited
        if ((Test-Path $log) -and (Get-Item $log).LastWriteTime -ge $since) {
            $text = Get-Content $log -Raw
            if ($text -match '\[Items\] seat rules on (\d+) equippable') { $result = 'ok'; $counts += [int]$Matches[1] }
            elseif ($text -match '\[Items\] patching the item input failed') { $result = 'patching the item input failed' }
        }
        if (-not $result -and $exited) { $result = "the game ended (pid $($game.Id), exit code $($game.ExitCode))" }
    }
    if (-not $result) { $result = "no seat rules line within $TimeoutSeconds s" }

    if (-not $game.HasExited) { Stop-Process -Id $game.Id -Force }
    if (-not $game.WaitForExit(30000)) { Write-Host "FAIL pid $($game.Id) did not stop"; exit 1 }

    $seconds = [int]((Get-Date) - $since).TotalSeconds
    if ($result -eq 'ok') { $passed++; Write-Host "PASS start $i/$Starts, $($counts[-1]) Update methods, $seconds s" }
    else { Write-Host "FAIL start $i/$Starts, $result, $seconds s" }
}

$same = @($counts | Sort-Object -Unique)
if ($same.Count -gt 1) { Write-Host "FAIL the number of patched methods differs between starts: $($same -join ', ')" }
Write-Host "$passed/$Starts starts passed, patched methods: $($same -join ', ')"
if ($passed -eq $Starts -and $same.Count -eq 1) { exit 0 }
exit 1
