<#
  Сборка релиза Folder Popup: тесты, публикация x64 и x86, портативный архив и установщик.
  Запуск из папки решения:   powershell -ExecutionPolicy Bypass -File .\build-release.ps1
  Параметры:  -Version 1.3.0     (по умолчанию берётся из Directory.Build.props)
              -Iscc "C:\...\ISCC.exe"   (по умолчанию ищется в обычных местах и в PATH)
              -NoR2R             (без ReadyToRun: быстрее собирается, но чуть медленнее первый запуск)
              -SkipTests, -SkipInstaller
  Результат:  publish\x64\FolderPopup_x64.exe, publish\x86\FolderPopup_x86.exe,
              publish\FolderPopup-Portable-x64.zip, publish\FolderPopup-Portable-x86.zip, installer\Output\FolderPopup-Setup-<версия>.exe
#>
param(
    [string]$Version = "",
    [string]$Iscc = "",
    [switch]$NoR2R,
    [switch]$SkipTests,
    [switch]$SkipInstaller
)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

if (-not $Version) {
    $m = Select-String -Path "Directory.Build.props" -Pattern "<Version>([^<]+)</Version>" | Select-Object -First 1
    if (-not $m) { throw "Не удалось прочитать версию из Directory.Build.props" }
    $Version = $m.Matches[0].Groups[1].Value
}
Write-Host "Версия: $Version" -ForegroundColor Cyan

if (-not $SkipTests) {
    Write-Host "Тесты..." -ForegroundColor Cyan
    dotnet run --project tests\FolderPopup.Tests -c Release
    if ($LASTEXITCODE -ne 0) { throw "Тесты не прошли, сборка остановлена" }
}

$r2r = if ($NoR2R) { "false" } else { "true" }
foreach ($arch in "x64", "x86") {
    Write-Host "Публикация $arch..." -ForegroundColor Cyan
    $tmp = "publish\$arch\tmp"
    if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
    dotnet publish src\FolderPopup.App -c Release -r "win-$arch" --self-contained false `
        -p:PublishSingleFile=true -p:PublishReadyToRun=$r2r -p:DebugType=none -p:DebugSymbols=false `
        -p:Version=$Version -o $tmp
    if ($LASTEXITCODE -ne 0) { throw "Публикация $arch не удалась" }

    Copy-Item "$tmp\FolderPopup.exe" "publish\$arch\FolderPopup_$arch.exe" -Force

    # Портативный архив: программа + portable.flag (данные хранятся в папке Data рядом, файлы попапов в папке Files)
    $pt = "publish\$arch\portable"
    if (Test-Path $pt) { Remove-Item $pt -Recurse -Force }
    New-Item -ItemType Directory $pt | Out-Null
    Copy-Item "$tmp\FolderPopup.exe" "$pt\FolderPopup.exe"
    New-Item -ItemType File "$pt\portable.flag" | Out-Null
    Copy-Item "installer\README-portable.txt" "$pt\README.txt"
    $zip = "publish\FolderPopup-Portable-$arch.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Compress-Archive -Path "$pt\*" -DestinationPath $zip
    Remove-Item $tmp, $pt -Recurse -Force
}

if (-not $SkipInstaller) {
    if (-not $Iscc) {
        $candidates = @(
            "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
            "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
            "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
        )
        $Iscc = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
        if (-not $Iscc) { $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue; if ($cmd) { $Iscc = $cmd.Source } }
    }
    if (-not $Iscc) { throw "ISCC.exe (Inno Setup 6) не найден. Укажите путь параметром -Iscc." }
    Write-Host "Установщик..." -ForegroundColor Cyan
    & $Iscc "/DAppVer=$Version" "installer\FolderPopup.iss"
    if ($LASTEXITCODE -ne 0) { throw "Компиляция установщика не удалась" }
}
Write-Host "Готово." -ForegroundColor Green
