#!/usr/bin/env pwsh
#Requires -Version 7.0
<#
Проверяет согласованность версии CreditInfo.AgentKit, CHANGELOG и релизных тегов.
Ничего не меняет в файлах и git.

Использование: build/validate.ps1

Версия явно задаётся в <Version> проекта CreditInfo.AgentKit.csproj. Релизный
тег имеет тот же вид X.Y.Z, без префикса v. Тег текущей версии допустим только
на текущем HEAD. Все остальные релизные теги должны содержать меньшую версию.

При успехе stdout содержит ровно две строки:
  Version=<версия>
  Tag=<версия>
Их используют build/tag.ps1 и build/publish.ps1.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

function Fail([string]$Message) {
    [Console]::Error.WriteLine($Message)
    exit 1
}

$scriptDir = Split-Path -Parent $PSCommandPath
$repoRootCandidate = Split-Path -Parent $scriptDir
$repoRootOutput = git -C $repoRootCandidate rev-parse --show-toplevel 2>$null
if ($LASTEXITCODE -ne 0 -or -not $repoRootOutput) {
    Fail 'Не удалось определить корень git-репозитория.'
}
$repoRoot = $repoRootOutput.Trim()

$csprojPath = Join-Path $repoRoot 'src/CreditInfo.AgentKit/CreditInfo.AgentKit.csproj'
$changelogPath = Join-Path $repoRoot 'CHANGELOG.md'
$releaseTagPattern = '^\d+\.\d+\.\d+$'

# 1. В проекте должна быть ровно одна явная стабильная версия X.Y.Z.
if (-not (Test-Path -LiteralPath $csprojPath -PathType Leaf)) {
    Fail "${csprojPath}: файл проекта не найден."
}
$csproj = Get-Content -LiteralPath $csprojPath -Raw -Encoding utf8
$versionMatches = [regex]::Matches($csproj, '<Version>(?<version>[^<]+)</Version>')
if ($versionMatches.Count -ne 1) {
    Fail "${csprojPath}: ожидался ровно один элемент <Version>, найдено $($versionMatches.Count)."
}

$version = $versionMatches[0].Groups['version'].Value.Trim()
if ($version -notmatch $releaseTagPattern) {
    Fail "${csprojPath}: версия '$version' не имеет формат X.Y.Z."
}

# 2. У выпускаемой версии должна быть одна заполненная секция CHANGELOG.
if (-not (Test-Path -LiteralPath $changelogPath -PathType Leaf)) {
    Fail "${changelogPath}: файл не найден."
}
$changelogLines = @(Get-Content -LiteralPath $changelogPath -Encoding utf8)
$headerPattern = "^## $([regex]::Escape($version))\s*$"
$headerIndex = -1
$headerCount = 0
for ($i = 0; $i -lt $changelogLines.Count; $i++) {
    if ($changelogLines[$i] -match $headerPattern) {
        $headerIndex = $i
        $headerCount++
    }
}
if ($headerCount -ne 1) {
    Fail "${changelogPath}: ожидалась ровно одна секция '## $version', найдено $headerCount."
}

$bodyLines = @()
for ($i = $headerIndex + 1; $i -lt $changelogLines.Count; $i++) {
    if ($changelogLines[$i] -match '^## ') {
        break
    }
    $bodyLines += $changelogLines[$i]
}
$notes = ($bodyLines -join "`n").Trim()
$listItems = @($bodyLines | Where-Object { $_ -match '^\s*-\s+\S' })
if (-not $notes -or $listItems.Count -eq 0) {
    Fail "${changelogPath}: секция версии $version должна содержать хотя бы один непустой пункт списка."
}
if ($notes -match '(?i)TODO') {
    Fail "${changelogPath}: в секции версии $version остался TODO, опишите изменения."
}

# 3. HEAD и существующие теги не должны противоречить версии из проекта.
$headCommitOutput = git -C $repoRoot rev-parse HEAD 2>$null
if ($LASTEXITCODE -ne 0 -or -not $headCommitOutput) {
    Fail 'Не удалось определить коммит HEAD.'
}
$headCommit = $headCommitOutput.Trim()

$releaseTags = @(git -C $repoRoot tag --list | Where-Object { $_ -match $releaseTagPattern })
$tagsOnHead = @(git -C $repoRoot tag --points-at HEAD | Where-Object { $_ -match $releaseTagPattern })
if ($tagsOnHead.Count -gt 1) {
    Fail "На HEAD несколько релизных тегов: $($tagsOnHead -join ', ')."
}
if ($tagsOnHead.Count -eq 1 -and $tagsOnHead[0] -ne $version) {
    Fail "На HEAD установлен релизный тег '$($tagsOnHead[0])', а версия проекта - '$version'."
}

if ($releaseTags -contains $version) {
    $currentTagCommitOutput = git -C $repoRoot rev-parse -q --verify "$version^{commit}" 2>$null
    if ($LASTEXITCODE -ne 0 -or -not $currentTagCommitOutput) {
        Fail "Не удалось определить коммит существующего тега '$version'."
    }
    $currentTagCommit = $currentTagCommitOutput.Trim()
    if ($currentTagCommit -ne $headCommit) {
        Fail "Тег '$version' уже существует и указывает на $currentTagCommit, а не на текущий HEAD $headCommit."
    }
}

# Тег текущей версии на HEAD проверен выше и не считается предыдущим релизом.
$previousTags = @($releaseTags | Where-Object { $_ -ne $version })
foreach ($previousTag in $previousTags) {
    if ([version]$previousTag -ge [version]$version) {
        Fail "Версия '$version' не больше уже существующего релизного тега '$previousTag'."
    }
}

Write-Output "Version=$version"
Write-Output "Tag=$version"
exit 0
