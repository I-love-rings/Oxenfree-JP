# Oxenfree 日本語化パッチ（Epic Games 版）のインストール／アンインストール
#   インストール.bat / アンインストール.bat から呼ばれます。
#   ゲームフォルダは Epic Games Launcher の情報から探します。見つからなければ入力してもらいます。
param([switch]$Uninstall, [string]$Game = "")

$ErrorActionPreference = "Stop"
$Here = Split-Path -Parent $MyInvocation.MyCommand.Path
$Files = Join-Path $Here "files"
$Backup = "OxenfreeJP_backup"
$Marker = "BepInEx_installed_by_patch.txt"

function Find-Game {
    $dat = "C:\ProgramData\Epic\UnrealEngineLauncher\LauncherInstalled.dat"
    if (Test-Path $dat) {
        try {
            foreach ($e in (Get-Content $dat -Raw -Encoding UTF8 | ConvertFrom-Json).InstallationList) {
                if ($e.InstallLocation -and (Test-Path (Join-Path $e.InstallLocation "OXENFREE.exe"))) { return $e.InstallLocation }
            }
        } catch { }
    }
    $man = "C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests"
    if (Test-Path $man) {
        foreach ($f in Get-ChildItem $man -Filter *.item) {
            try {
                $loc = (Get-Content $f.FullName -Raw -Encoding UTF8 | ConvertFrom-Json).InstallLocation
                if ($loc -and (Test-Path (Join-Path $loc "OXENFREE.exe"))) { return $loc }
            } catch { }
        }
    }
    foreach ($d in @("C:\Program Files\Epic Games\Oxenfree", "D:\Epic Games\Oxenfree", "E:\Epic Games\Oxenfree")) {
        if (Test-Path (Join-Path $d "OXENFREE.exe")) { return $d }
    }
    return ""
}

function Test-Game($d) {
    return ($d -and (Test-Path (Join-Path $d "OXENFREE.exe")) -and (Test-Path (Join-Path $d "UnityPlayer.dll")))
}

if (-not $Game) { $Game = Find-Game }
if ($Game) { Write-Host "ゲームフォルダ: $Game" }
while (-not (Test-Game $Game)) {
    if ($Game) { Write-Host "Epic Games 版の Oxenfree のフォルダではありません（OXENFREE.exe と UnityPlayer.dll がありません）: $Game" }
    $Game = (Read-Host "OXENFREE.exe があるフォルダを入力してください（空欄で中止）").Trim('"', ' ')
    if (-not $Game) { Write-Host "中止しました。"; exit 1 }
}

while (Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($Game, [StringComparison]::OrdinalIgnoreCase) }) {
    Read-Host "ゲームが起動しています。ゲームを終了してから Enter を押してください"
}

$bak = Join-Path $Game $Backup

if ($Uninstall) {
    $bep = Join-Path $Game "BepInEx"
    $ours = Test-Path (Join-Path $bak $Marker)
    foreach ($f in @("winhttp.dll", "doorstop_config.ini")) {
        $p = Join-Path $Game $f
        if (Test-Path $p) { Remove-Item $p -Force }
    }
    if ($ours) {
        if (Test-Path $bep) { Remove-Item $bep -Recurse -Force }
    } else {
        foreach ($p in @("BepInEx\plugins\OxenfreeJP", "BepInEx\config\jp.ilovering.oxenfreejp.cfg")) {
            $q = Join-Path $Game $p
            if (Test-Path $q) { Remove-Item $q -Recurse -Force }
        }
    }
    if (Test-Path $bak) {
        Get-ChildItem $bak -Recurse -File | Where-Object { $_.Name -ne $Marker } | ForEach-Object {
            $dst = Join-Path $Game $_.FullName.Substring($bak.Length + 1)
            New-Item -ItemType Directory -Force (Split-Path -Parent $dst) | Out-Null
            Copy-Item $_.FullName $dst -Force
        }
        Remove-Item $bak -Recurse -Force
    }
    $readme = Join-Path $Game "Oxenfree日本語化パッチ_README.txt"
    if (Test-Path $readme) { Remove-Item $readme -Force }
    Write-Host "日本語化パッチを取り除きました。"
    exit 0
}

# インストール: 上書きするファイルは、初回だけ OxenfreeJP_backup に退避する
$installed = Test-Path (Join-Path $Game "BepInEx\plugins\OxenfreeJP")
if (-not $installed) {
    New-Item -ItemType Directory -Force $bak | Out-Null
    if (-not (Test-Path (Join-Path $Game "BepInEx"))) {
        Set-Content (Join-Path $bak $Marker) "このフォルダの BepInEx は日本語化パッチが入れたものです（アンインストールで消します）" -Encoding UTF8
    }
}
$n = 0
Get-ChildItem $Files -Recurse -File | ForEach-Object {
    $rel = $_.FullName.Substring($Files.Length + 1)
    $dst = Join-Path $Game $rel
    $b = Join-Path $bak $rel
    if (-not $installed -and (Test-Path $dst) -and -not (Test-Path $b)) {
        New-Item -ItemType Directory -Force (Split-Path -Parent $b) | Out-Null
        Copy-Item $dst $b -Force
        $n++
    }
    New-Item -ItemType Directory -Force (Split-Path -Parent $dst) | Out-Null
    Copy-Item $_.FullName $dst -Force
}
Copy-Item (Join-Path $Here "README.txt") (Join-Path $Game "Oxenfree日本語化パッチ_README.txt") -Force
Write-Host "日本語化パッチを入れました（元のファイルの退避: $n 件）。"
Write-Host "ゲームの「オプション」→「言語」で「日本語」を選んでください。"
exit 0
