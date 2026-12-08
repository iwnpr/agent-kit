#!/usr/bin/env pwsh
#Requires -Version 7.0
<#
Поднимает версию инструмента: правит <Version> в CreditInfo.AgentKit.csproj и
добавляет в CHANGELOG.md заготовку записи для новой версии.

Использование:
  build/bump-version.ps1 -Part patch|minor|major [-DryRun]
  build/bump-version.ps1 -Version X.Y.Z [-DryRun]

Заготовка записи содержит строку TODO: build/publish.ps1 не опубликует
версию, пока TODO не заменён описанием изменений.

Скрипт ничего не коммитит и не ставит тегов.
#>
[CmdletBinding(DefaultParameterSetName = 'Part')]
param(
    [Parameter(ParameterSetName = 'Part', Mandatory)]
    [ValidateSet('major', 'minor', 'patch')]
    [string]$Part,

    [Parameter(ParameterSetName = 'Exact', Mandatory)]
    [string]$Version,

    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSCommandPath)
$csprojPath = Join-Path $repoRoot 'src/CreditInfo.AgentKit/CreditInfo.AgentKit.csproj'
$changelogPath = Join-Path $repoRoot 'CHANGELOG.md'
$semVerPattern = '^\d+\.\d+\.\d+$'

$csproj = Get-Content -LiteralPath $csprojPath -Raw
$versionMatch = [regex]::Match($csproj, '<Version>(\d+\.\d+\.\d+)</Version>')
if (-not $versionMatch.Success) {
    [Console]::Error.WriteLine("${csprojPath}: не найден <Version> формата X.Y.Z.")
    exit 1
}
$currentVersion = $versionMatch.Groups[1].Value

if ($PSCmdlet.ParameterSetName -eq 'Exact') {
    if ($Version -notmatch $semVerPattern) {
        [Console]::Error.WriteLine("Версия '$Version' не в формате X.Y.Z (без префикса и без v).")
        exit 1
    }
    $newVersion = $Version
}
else {
    $numbers = $currentVersion.Split('.') | ForEach-Object { [int]$_ }
    switch ($Part) {
        'major' { $newVersion = "$($numbers[0] + 1).0.0" }
        'minor' { $newVersion = "$($numbers[0]).$($numbers[1] + 1).0" }
        'patch' { $newVersion = "$($numbers[0]).$($numbers[1]).$($numbers[2] + 1)" }
    }
}

if ([version]$newVersion -le [version]$currentVersion) {
    [Console]::Error.WriteLine("Новая версия $newVersion не больше текущей $currentVersion.")
    exit 1
}

$changelog = Get-Content -LiteralPath $changelogPath -Raw
if ($changelog -match "(?m)^## $([regex]::Escape($newVersion))\s*$") {
    [Console]::Error.WriteLine("В CHANGELOG.md уже есть запись для версии $newVersion.")
    exit 1
}

Write-Output "Версия: $currentVersion -> $newVersion"
if ($DryRun) {
    Write-Output '[DryRun] CreditInfo.AgentKit.csproj и CHANGELOG.md не изменены.'
    exit 0
}

$newCsproj = $csproj.Replace("<Version>$currentVersion</Version>", "<Version>$newVersion</Version>")
Set-Content -LiteralPath $csprojPath -Value $newCsproj -NoNewline

# Новая запись ставится перед самой свежей: после заголовка "# Changelog".
$entry = "## $newVersion`n`n- TODO: описать изменения`n`n"
$newChangelog = [regex]::Replace($changelog, '(?m)^(## )', "$entry`$1", 1)
if ($newChangelog -eq $changelog) {
    $newChangelog = $changelog.TrimEnd() + "`n`n$entry"
}
Set-Content -LiteralPath $changelogPath -Value $newChangelog -NoNewline

Write-Output 'Обновлены CreditInfo.AgentKit.csproj и CHANGELOG.md.'
Write-Output 'Дальше: замените TODO в CHANGELOG.md, закоммитьте изменения и отправьте main.'
Write-Output 'Релиз: build/validate.ps1, build/tag.ps1, затем build/publish.ps1. Перед необратимыми шагами используйте -DryRun.'
